using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

// The arguments of a call, and the lambdas that take their types from it.

public partial class XsParser
{
    private static Parser<IReadOnlyList<Expression>> ArgsParser( Parser<Expression> expression ) =>
        LocatedArgsParser( expression ).Then( static parts => parts.Args );

    // The arguments, and where each of them starts

    private static Parser<(IReadOnlyList<Expression> Args, int[] Offsets)> LocatedArgsParser( Parser<Expression> expression )
    {
        return Parsers.Separated( Parsers.Terms.Char( ',' ), XsParsers.Located( new ArgumentParser( expression ) ), 0, int.MaxValue )
            .Then( static args => args == null ? (null, []) : (NamedArguments.Create( [.. args.Select( arg => arg.Value )] ), args.Select( arg => arg.Offset ).ToArray()) );
    }

    // out var x, out int x, out _, out x, ref x, in x, or a value

    private sealed class ArgumentParser( Parser<Expression> expression ) : Parser<Expression>, ISeekable
    {
        // A keyword is an identifier, which is how an expression can start too.
        public bool CanSeek => SeekHints.Of( expression ).CanSeek;
        public char[] ExpectedChars => SeekHints.Of( expression ).ExpectedChars;
        public bool SkipWhitespace => SeekHints.Of( expression ).SkipWhitespace;

        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            context.SkipWhiteSpace();

            var nameOffset = cursor.Offset;

            if ( TryReadName( context, out var name ) )
                context.SkipWhiteSpace();

            var valueStart = cursor.Position;
            var offset = cursor.Offset;

            if ( TryReadKeyword( context, out var keyword ) )
            {
                context.SkipWhiteSpace();
                SetResult( ParseByRef( context, keyword ), ref result );
                context.ExitParser( this );
                return true;
            }

            cursor.ResetPosition( name == null ? start : valueStart );

            var parsed = expression.Parse( context, ref result );

            // An object parameter would take it, and .NET would refuse the call

            if ( parsed )
                XsParsers.RequireValue( context, result.Value, offset );

            if ( parsed && name != null )
                SetResult( result.Value, ref result );
            else if ( name != null )
                throw context.FindMistake( $"The argument '{name}' needs a value." );
            else if ( !parsed && context is XsContext xsContext && FindAfterKeyword( cursor.Buffer, offset ) is { } place )
                xsContext.InvalidArgument = place;

            context.ExitParser( this );
            return parsed;

            void SetResult( Expression value, ref ParseResult<Expression> result ) =>
                result.Set( start.Offset, cursor.Offset, name == null ? value : new NamedArgumentExpression( name, value, nameOffset ) );
        }

        // The 1 of "out 1", which has to be a variable

        private static int? FindAfterKeyword( string text, int offset )
        {
            var at = offset;

            if ( !SourceText.SkipIdentifier( text, ref at ) || text[offset..at] is not ("out" or "ref" or "in") )
                return null;

            return SourceText.SkipSpace( text, ref at ) && at < text.Length ? at : null;
        }

        // name: value

        private static bool TryReadName( ParseContext context, out string name )
        {
            var cursor = context.Scanner.Cursor;
            var text = cursor.Span;
            var at = 0;

            name = null;

            if ( !SourceText.SkipIdentifier( text, ref at ) )
                return false;

            var end = at;
            SourceText.SkipSpace( text, ref at );

            if ( !SourceText.IsColon( text, at ) )
                return false;

            name = text[..end].ToString();
            cursor.Advance( at + 1 );
            return true;
        }

        // A variable can be called "out" too, but then no name follows it
        private static bool TryReadKeyword( ParseContext context, out string keyword )
        {
            var cursor = context.Scanner.Cursor;
            keyword = null;

            if ( cursor.Eof || cursor.Current is not ('o' or 'r' or 'i') || !IdentifierReader.TryRead( cursor, out var word ) )
                return false;

            keyword = word.SequenceEqual( "out" ) ? "out" : word.SequenceEqual( "ref" ) ? "ref" : word.SequenceEqual( "in" ) ? "in" : null;

            if ( keyword == null )
                return false;

            var at = 0;
            var text = cursor.Span;

            if ( SourceText.SkipSpace( text, ref at ) && at < text.Length && Character.IsIdentifierStart( text[at] ) )
                return true;

            // out ( int, int ) t, and not a call of a function with that name

            return keyword == "out" && at < text.Length && text[at] == '(' && StartsDeclaration( context );
        }

        private static bool StartsDeclaration( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;
            var typed = new ParseResult<(NamedType, string)>();
            var isDeclaration = NewVariable.Parse( context, ref typed );

            cursor.ResetPosition( start );
            return isDeclaration;
        }

        private Expression ParseByRef( ParseContext context, string keyword )
        {
            var cursor = context.Scanner.Cursor;
            var scope = context.Scope();

            if ( keyword == "out" && TryReadNewVariable( context, out var declared, out var name ) )
            {
                var end = cursor.Offset;

                if ( name != "_" )
                    context.ThrowIfDeclared( name );

                return new ByRefArgumentExpression( keyword, declared.Type, ( argumentType, shape ) =>
                {
                    var variable = TupleNames.Set( Variable( argumentType, name ), declared.Type == null ? shape : declared.Shape );

                    if ( name == "_" )
                    {
                        scope.Frame.Undeclared.Add( variable );
                        return variable;
                    }

                    scope.AddFromExpression( name, variable );
                    context.AddDeclaration( name, variable, end );
                    return variable;
                } );
            }

            var parsed = new ParseResult<Expression>();

            if ( !expression.Parse( context, ref parsed ) || !IsTarget( parsed.Value ) && keyword != "in" )
                throw new SyntaxException( $"'{keyword}' needs a variable, a field or an element of an array.", cursor );

            var target = parsed.Value;

            if ( keyword != "in" && ElementPlace.Find( target ) != null )
                throw new SyntaxException( $"'{keyword}' can't take this element. Put what comes before the '[' in a variable first.", cursor );

            if ( keyword != "in" )
                ThrowIfConstant( target );

            if ( keyword != "in" && target is IndexExpression { Indexer.CanWrite: false } )
                throw new SyntaxException( $"'{keyword}' can't take this element, because it can't be written.", cursor );

            return new ByRefArgumentExpression( keyword, target.Type, ( _, _ ) => target );
        }
    }

    private static readonly Parser<(NamedType Type, string Name)> NewVariable = XsParsers.NamedTypeAndName( ",", ")" );

    // var x, int x, or "_" for a value that nothing uses

    private static bool TryReadNewVariable( ParseContext context, out NamedType type, out string name )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        type = default;

        if ( IdentifierReader.TryRead( cursor, out var first ) )
        {
            if ( first.SequenceEqual( "_" ) && !context.Scope().Variables.TryGetValue( "_", out _ ) )
            {
                name = "_";
                return true;
            }

            if ( first.SequenceEqual( "var" ) )
            {
                context.SkipWhiteSpace();

                if ( IdentifierReader.TryRead( cursor, out var variable ) )
                {
                    name = variable.ToString();
                    return true;
                }
            }
        }

        cursor.ResetPosition( start );

        var typed = new ParseResult<(NamedType Type, string Name)>();

        if ( NewVariable.Parse( context, ref typed ) )
        {
            (type, name) = typed.Value;
            return true;
        }

        name = null;
        return false;
    }

    // x => x + 1, and ( x, y ) => x + y
    //
    // The parameter types come from the method that the lambda is given to, which is known only
    // after all of its arguments are read. So this reads past the body, and parses it when the types
    // are there.

    private sealed class UntypedLambdaParser( Parser<Expression> expression ) : Parser<Expression>, ISeekable
    {
        // Parse skips white space, then reads a name, or names in parentheses.
        public bool CanSeek => true;
        public char[] ExpectedChars { get; } = [.. SeekHints.IdentifierStart, '('];
        public bool SkipWhitespace => true;

        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            context.SkipWhiteSpace();

            var text = cursor.Span;
            var at = 0;

            if ( context is not XsContext xsContext ||
                 !TryReadNames( text, ref at, out var names, out var ends ) ||
                 !text[at..].StartsWith( "=>" ) ||
                 cursor.Offset + at == xsContext.ArmArrow )
            {
                cursor.ResetPosition( start );
                context.ExitParser( this );
                return false;
            }

            var offset = cursor.Offset;
            cursor.Advance( at + 2 );
            context.SkipWhiteSpace();

            var body = cursor.Position;
            cursor.Advance( SourceText.SkipExpression( cursor.Span, 0 ) );

            if ( cursor.Offset == body.Offset )
                throw new SyntaxException( "The lambda has no body.", cursor );

            var visible = context.Scope().Variables.EnumerateItems().ToArray();
            var end = cursor.Offset;
            var isChecked = CheckedMath.IsOn;

            result.Set( start.Offset, end, new UntypedLambdaExpression( names, ( types, shapes ) => xsContext.Warnings == null ? Parse( types, shapes ) : xsContext.Warnings.CollectApart( () => Parse( types, shapes ) ) ) );
            context.ExitParser( this );
            return true;

            LambdaExpression Parse( Type[] types, TupleShape[] shapes )
            {
                using var _ = CheckedMath.Set( isChecked );
                return ParseBody( xsContext, offset, names, ends, types, shapes, body, end, visible );
            }
        }

        private static bool TryReadNames( ReadOnlySpan<char> text, ref int at, out List<string> names, out List<int> ends )
        {
            names = [];
            ends = [];

            var hasParentheses = text.Length > 0 && text[0] == '(';

            if ( hasParentheses )
            {
                at++;
                SourceText.SkipSpace( text, ref at );
            }

            while ( true )
            {
                var start = at;

                if ( !SourceText.SkipIdentifier( text, ref at ) )
                    return false;

                names.Add( text[start..at].ToString() );
                ends.Add( at );
                SourceText.SkipSpace( text, ref at );

                if ( !hasParentheses )
                    return true;

                if ( at == text.Length || text[at] is not (',' or ')') )
                    return false;

                var isLast = text[at] == ')';

                at++;
                SourceText.SkipSpace( text, ref at );

                if ( isLast )
                    return true;
            }
        }

        private LambdaExpression ParseBody( XsContext context, int offset, List<string> names, List<int> ends, Type[] types, TupleShape[] shapes, TextPosition start, int end, KeyValuePair<string, ParameterExpression>[] visible )
        {
            var cursor = context.Scanner.Cursor;
            var scope = context.Scope();

            var position = cursor.Position;
            var depth = scope.Depth;
            var (arrow, termination, statement) = (context.ArmArrow, context.RequireTermination, context.StatementStart);

            try
            {
                cursor.ResetPosition( start );

                // The scope that the lambda was written in can be gone by now, as with x => y => x + y

                scope.EnterScope( FrameType.Method );

                foreach ( var (name, variable) in visible )
                    scope.Variables.Add( name, variable );

                scope.EnterScope( FrameType.Method );

                var parameters = types.Select( ( type, i ) => TupleNames.Set( Parameter( type, names[i] ), shapes[i] ) ).ToArray();

                for ( var i = 0; i < parameters.Length; i++ )
                {
                    var parameter = parameters[i];

                    // ( _, _ ) => 1 ignores both
                    if ( parameter.Name != "_" || parameters.Length == 1 )
                    {
                        context.ThrowIfDeclared( parameter.Name!, start.Offset );
                        scope.Variables.Add( parameter.Name!, parameter );
                        context.AddDeclaration( parameter.Name!, parameter, offset + ends[i] );
                    }
                }

                var body = new ParseResult<Expression>();

                if ( !expression.Parse( context, ref body ) )
                    throw new SyntaxException( "Invalid lambda body.", cursor );

                var last = context.ExpressionEnd;
                context.SkipWhiteSpace();

                if ( cursor.Offset != end )
                {
                    // Up to the end of a statement, the lambda was the end of the one before
                    if ( end == cursor.Buffer.Length || cursor.Buffer[end] is ';' or '}' )
                    {
                        cursor.ResetPosition( last );
                        throw context.FindMistake( InvalidTerminationMessage );
                    }

                    throw new SyntaxException( "Unexpected text in the body of a lambda.", cursor );
                }

                return CreateLambda( context, body.Value, parameters, offset );
            }
            finally
            {
                // A body that does not parse can leave its scopes behind

                while ( scope.Depth > depth )
                    scope.ExitScope();

                (context.ArmArrow, context.RequireTermination, context.StatementStart) = (arrow, termination, statement);
                cursor.ResetPosition( position );
            }
        }
    }

    private static readonly MethodInfo EnterFunction = typeof( FunctionPoint ).GetMethod( nameof( FunctionPoint.Enter ) );
    private static readonly MethodInfo ExitFunction = typeof( FunctionPoint ).GetMethod( nameof( FunctionPoint.Exit ) );

    // Finishes a lambda in the scope of its parameters

    private static LambdaExpression CreateLambda( ParseContext context, Expression body, ParameterExpression[] parameters, int offset )
    {
        context.ThrowIfJumpFails();
        context.ThrowIfJumpEntersValue( body );

        // ( object o ) => o is string s ? s.Length : 0

        var variables = context.Scope().TakeVariables().Except( parameters ).ToArray();

        body = AddReturns( context, body, WithVariables );

        if ( context is not XsContext { HasChecks: true } xsContext )
            return CreateLambda( context, body, parameters );

        if ( xsContext.Debugger == null )
            return ScriptLambda.Create( CreateLambda( context, body, parameters ), xsContext.WithInterruptCheck, null );

        var (line, column) = SourceText.GetPosition( context.Scanner.Buffer, offset );
        var point = new FunctionPoint( xsContext.Debugger, xsContext.ScriptName, line, column );

        return ScriptLambda.Create( CreateLambda( context, body, parameters ), AddCall, point );

        Expression WithVariables( Expression value )
        {
            Expression[] first = [.. ClearOutParameters( parameters )];
            return variables.Length > 0 || first.Length > 0 ? Block( value.Type, variables, [.. first, value] ) : value;
        }

        // var depth = point.Enter(); try { body } finally { point.Exit( depth ); }

        Expression AddCall( Expression value )
        {
            var depth = Variable( typeof( int ), "depth" );

            return Block( value.Type, [depth],
                Assign( depth, Call( Constant( point ), EnterFunction ) ),
                TryFinally( xsContext.WithInterruptCheck( value ), Call( Constant( point ), ExitFunction, depth ) ) );
        }
    }

    // Gives the returns of a lambda somewhere to go, and one type

    private static Expression AddReturns( ParseContext context, Expression body, Func<Expression, Expression> finish )
    {
        if ( context.Scope().Frame.ReturnLabel is not { } returnLabel )
            return finish( body );

        var returns = ReturnValues.Find( context, body );
        var isMixed = returns is { AreMixed: true };
        var type = isMixed ? returns.FindType() : returnLabel.Type;

        if ( returnLabel.Type != typeof( void ) && !context.AlwaysLeaves( body ) && (body.Type == typeof( void ) || CanSkipReturn( body, context )) )
            throw isMixed && type == null ? returns.FindMistake() : new InvalidOperationException( EndsWithoutValue( type ) );

        if ( !isMixed )
        {
            var result = finish( returnLabel.Type == typeof( void ) || returnLabel.Type != body.Type || !HasFinalValue( body )
                ? Block( body, Label( returnLabel, Default( returnLabel.Type ) ) )
                : Block( Label( returnLabel, body ) ) );

            // Func<byte> f = () => { if ( a ) return 1; return 2; }

            return returns == null ? result : TargetTypedExpression.WithChoice( result, Convert );
        }

        return type != null
            ? TargetTypedExpression.WithPreferredChoice( Convert( type ), Convert )
            : new UntypedReturnsExpression( returns.FindMistake(), returns.Values, Convert );

        Expression Convert( Type target ) => returns.Convert( [body], target ) is { } code ? finish( Block( target, code ) ) : null;
    }
}
