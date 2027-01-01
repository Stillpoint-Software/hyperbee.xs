using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

// Tuples: ( 1, "a" ), and taking them apart, as in ( a, b ) = t.

public partial class XsParser
{
    // ( 1, "a" ), or the left side of ( a, var b ) = t. What stands around the commas tells them from
    // a group and from the parameters of a lambda.

    private sealed class TupleParser( Parser<Expression> expression ) : Parser<Expression>, ISeekable
    {
        public bool CanSeek => true;
        public char[] ExpectedChars { get; } = ['('];
        public bool SkipWhitespace => true;

        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            context.SkipWhiteSpace();

            var offset = cursor.Offset;

            if ( !SourceText.TrySkipTuple( cursor.Span, out var end ) )
                return Fail( ref result );

            var rest = cursor.Span[end..];
            var isArmArrow = context is XsContext xsContext && offset + end == xsContext.ArmArrow;

            if ( rest.StartsWith( "=>" ) && !isArmArrow )
                return Fail( ref result );

            Expression value;

            if ( rest.StartsWith( "=" ) && !rest.StartsWith( "==" ) && !rest.StartsWith( "=>" ) )
            {
                value = new TupleTargetReader( expression ).Read( context );
            }
            else
            {
                value = ReadValues( context, offset );
            }

            result.Set( start.Offset, cursor.Offset, value );
            context.ExitParser( this );
            return true;

            bool Fail( ref ParseResult<Expression> _ )
            {
                cursor.ResetPosition( start );
                context.ExitParser( this );
                return false;
            }
        }

        private Expression ReadValues( ParseContext context, int offset )
        {
            var cursor = context.Scanner.Cursor;
            var values = new List<Expression>();
            var names = new List<string>();
            var offsets = new List<int>();
            var inferred = new List<string>();

            cursor.Advance();

            while ( true )
            {
                context.SkipWhiteSpace();
                offsets.Add( cursor.Offset );
                names.Add( ReadName( cursor, names ) );
                context.SkipWhiteSpace();

                var start = cursor.Offset;
                var value = new ParseResult<Expression>();

                if ( !expression.Parse( context, ref value ) )
                    throw context.FindMistake( InvalidExpressionMessage );

                values.Add( XsParsers.RequireValue( context, value.Value, start ) );
                inferred.Add( InferName( value.Value, cursor.Buffer.AsSpan( start, cursor.Offset - start ) ) );
                context.SkipWhiteSpace();

                if ( context.Scanner.ReadChar( ')' ) )
                    break;

                if ( !context.Scanner.ReadChar( ',' ) )
                    throw context.FindMistake( "Invalid syntax: expected ',' or ')' in a tuple." );
            }

            // The ',' can belong to a type: ( Dictionary<string, int> as Type )
            if ( values.Count == 1 )
                return names[0] == null ? values[0] : throw new SyntaxException( "A tuple needs at least two values.", cursor, offset );

            // ( order.Id, total ) has the names Id and total, unless two values would have the same one

            var all = names.Select( ( name, i ) => name ?? (IsFree( inferred[i], i ) ? inferred[i] : null) ).ToArray();

            for ( var i = 0; i < all.Length && context is XsContext { Names: { } places }; i++ )
            {
                if ( names[i] == null && all[i] != null && values[i] is ParameterExpression )
                    places.NameValue( offsets[i], ScriptNameKind.TupleValue );
            }

            try
            {
                return TupleValue.Literal( values, all, new( context as XsContext, [.. names], [.. offsets] ) );
            }
            catch ( SyntaxException exception )
            {
                throw ScriptError.At( context, offset, exception );
            }

            bool IsFree( string name, int place ) =>
                name != null && !names.Contains( name ) && inferred.Count( other => other == name ) == 1 &&
                TupleNames.FindMistake( [.. new string[place]], name ) == null;
        }

        // x: 1

        private static string ReadName( Cursor cursor, List<string> before )
        {
            var text = cursor.Span;
            var end = 0;

            if ( !SourceText.SkipIdentifier( text, ref end ) )
                return null;

            var at = end;
            SourceText.SkipSpace( text, ref at );

            if ( !SourceText.IsColon( text, at ) )
                return null;

            var name = text[..end].ToString();

            if ( TupleNames.FindMistake( before, name ) is { } mistake )
                throw new SyntaxException( mistake, cursor );

            cursor.Advance( at + 1 );
            return name;
        }
    }

    // The last name of a variable or a member that is written on its own: total, order.Id, order?.Id

    private static string InferName( Expression value, ReadOnlySpan<char> text )
    {
        var at = 0;
        string name;

        do
        {
            SourceText.SkipSpace( text, ref at );
            var start = at;

            if ( !SourceText.SkipIdentifier( text, ref at ) )
                return null;

            name = text[start..at].ToString();
            SourceText.SkipSpace( text, ref at );

            if ( at < text.Length && text[at] == '?' )
                at++;
        } while ( at < text.Length && text[at++] == '.' );

        // "true" is no name, and neither is a type
        return at < text.Length || value is ConstantExpression ? null : name;
    }

    // var ( a, b ) = t;

    private static Parser<Expression> TupleDeclarationParser( Parser<Expression> expression )
    {
        var value = EqualSign.SkipAnd( expression.ElseInvalidExpression() );

        return Parsers.Always()
            .Then( static ( ctx, _ ) => KeywordOffset( ctx, "var" ) )
            .And( new TupleNamesParser() )
            .When( static ( ctx, parts ) =>
            {
                ctx.ThrowIfAfterOperator( parts.Item1 );
                return true;
            } )
            .And( value )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var ((offset, target), right) = parts;

                try
                {
                    return target.Assign( right );
                }
                catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
                {
                    throw ScriptError.At( ctx, offset, exception );
                }
            } )
            .RequireTermination( require: true )
            .Named( "tuple declaration" );
    }

    private sealed class TupleNamesParser : Parser<TupleTarget>, ISeekable
    {
        public bool CanSeek => true;
        public char[] ExpectedChars { get; } = ['('];
        public bool SkipWhitespace => true;

        public override bool Parse( ParseContext context, ref ParseResult<TupleTarget> result )
        {
            context.EnterParser( this );

            var start = context.Scanner.Cursor.Position;
            var target = new TupleTargetReader( null ).TryReadNames( context );

            if ( target != null )
                result.Set( start.Offset, context.Scanner.Cursor.Offset, target );
            else
                context.Scanner.Cursor.ResetPosition( start );

            context.ExitParser( this );
            return target != null;
        }
    }

    // Reads the places that a tuple is taken apart into. Without an expression parser, only new
    // variables can be one.

    internal sealed class TupleTargetReader( Parser<Expression> expression )
    {
        public TupleTarget Read( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var parts = new List<TuplePart>();

            cursor.Advance();

            while ( true )
            {
                context.SkipWhiteSpace();
                parts.Add( ReadPart( context ) );
                context.SkipWhiteSpace();

                if ( parts.Count > 1 && context.Scanner.ReadChar( ')' ) )
                    return new TupleTarget( context, parts );

                if ( !context.Scanner.ReadChar( ',' ) )
                    throw context.FindMistake( "Invalid syntax: expected ',' or ')' in a tuple." );
            }
        }

        private TuplePart ReadPart( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            // var ( a, b )

            if ( IdentifierReader.TryRead( cursor, out var word ) && word.SequenceEqual( "var" ) && !context.Scope().Variables.TryGetValue( "var", out _ ) )
            {
                context.SkipWhiteSpace();

                if ( TryReadNames( context ) is { } names )
                    return new TuplePart { Nested = names };
            }

            cursor.ResetPosition( start );

            if ( TryReadNewVariable( context, out var type, out var name ) )
                return new TuplePart { DeclaredType = type.Type, Shape = type.Shape, Name = name == "_" ? null : name, End = cursor.Offset };

            if ( cursor.Current == '(' && SourceText.TrySkipTuple( cursor.Span, out _ ) )
                return new TuplePart { Nested = Read( context ) };

            var target = new ParseResult<Expression>();

            if ( expression == null )
                throw new SyntaxException( "Expected a new variable, such as 'var x' or 'int x'.", cursor );

            if ( !expression.Parse( context, ref target ) )
                throw context.FindMistake( InvalidExpressionMessage );

            if ( !IsTarget( target.Value ) )
                throw new SyntaxException( "This can't be assigned. Only a variable, a field, a property or an element can.", cursor, start.Offset );

            try
            {
                ThrowIfConstant( target.Value );
            }
            catch ( SyntaxException exception )
            {
                throw ScriptError.At( context, start.Offset, exception );
            }

            return new TuplePart { Target = target.Value };
        }

        /// <summary>
        /// Reads the "( a, ( b, _ ) )" of "var ( a, ( b, _ ) )", or returns null when it is something else.
        /// </summary>
        public TupleTarget TryReadNames( ParseContext context )
        {
            var scanner = context.Scanner;
            var parts = new List<TuplePart>();

            context.SkipWhiteSpace();

            if ( !scanner.ReadChar( '(' ) )
                return null;

            while ( true )
            {
                context.SkipWhiteSpace();

                if ( scanner.Cursor.Current == '(' )
                {
                    if ( TryReadNames( context ) is not { } nested )
                        return null;

                    parts.Add( new TuplePart { Nested = nested } );
                }
                else
                {
                    if ( !IdentifierReader.TryRead( scanner.Cursor, out var name ) )
                        return null;

                    parts.Add( new TuplePart { Name = name.SequenceEqual( "_" ) ? null : name.ToString(), End = scanner.Cursor.Offset } );
                }

                context.SkipWhiteSpace();

                if ( scanner.ReadChar( ')' ) )
                    return parts.Count > 1 ? new TupleTarget( context, parts ) : null;

                if ( !scanner.ReadChar( ',' ) )
                    return null;
            }
        }
    }

    // One place that a value goes to: another tuple, something that can be assigned, a new variable,
    // or "_" when there is no name.

    internal sealed class TuplePart
    {
        public TupleTarget Nested { get; init; }
        public Expression Target { get; init; }
        public Type DeclaredType { get; init; }
        public TupleShape Shape { get; init; }
        public string Name { get; init; }
        public int End { get; init; }
    }

    // ( a, b ) = t as the script wrote it, for the text of a finished expression

    internal sealed record TupleAssignment( TuplePlace[] Places, Expression Right )
    {
        public bool Declares( ParameterExpression variable ) => Declares( Places, variable );

        private static bool Declares( TuplePlace[] places, ParameterExpression variable ) =>
            Array.Exists( places, place => place.Nested == null ? place.Variable == variable : Declares( place.Nested, variable ) );
    }

    // One of: other places, something that exists, a new variable, or nothing for "_"

    internal sealed record TuplePlace( TuplePlace[] Nested, Expression Target, ParameterExpression Variable, Type DeclaredType, TupleShape Shape );

    // The left side of ( a, b ) = t. It is never part of a finished expression.

    internal sealed class TupleTarget( ParseContext context, IReadOnlyList<TuplePart> parts ) : Expression
    {
        public override ExpressionType NodeType => ExpressionType.Extension;
        public override Type Type => typeof( void );

        private bool IsNew => parts.All( part => part.Nested?.IsNew ?? part.Target == null );

        /// <summary>
        /// Takes a value apart. The result is a tuple of what was assigned.
        /// </summary>
        public Expression Assign( Expression right )
        {
            var work = new Work( IsNew, null );
            HoldTargets( work );

            var result = TakeApart( right, work );

            var block = Block( work.Variables, [.. work.Body, .. work.Assignments, result] );

            if ( work.IsNew )
                NewVariables.Add( block, null );

            if ( CanBeText( right ) && Array.TrueForAll( Targets(), target => !StandsInBlock( target ) ) )
                Written.Add( block, new TupleAssignment( ToText( work ), right ) );

            return block;
        }

        /// <summary>
        /// Takes a value apart into variables that the caller declares.
        /// </summary>
        public Expression Assign( Expression right, List<ParameterExpression> declared )
        {
            var work = new Work( true, declared );
            TakeApart( right, work );

            return Block( typeof( void ), work.Variables, work.Body );
        }

        private static readonly ConditionalWeakTable<Expression, TupleAssignment> Written = new();

        /// <summary>
        /// What a script wrote to take a value apart, or null when the steps say more than that would.
        /// </summary>
        public static TupleAssignment FindWritten( Expression block ) => Written.TryGetValue( block, out var written ) ? written : null;

        private TuplePlace[] ToText( Work work ) =>
            [.. parts.Select( part => new TuplePlace( part.Nested?.ToText( work ), part.Target, work.Named.GetValueOrDefault( part ), part.DeclaredType, part.Shape ) )];

        private Expression[] Targets() => [.. parts.SelectMany( part => part.Nested?.Targets() ?? (part.Target == null ? [] : [part.Target]) )];

        // An element such as x.List[^1], whose place takes a step of its own

        private static bool StandsInBlock( Expression target ) => target switch
        {
            BlockExpression => true,
            MemberExpression { Expression: { } owner } => StandsInBlock( owner ),
            IndexExpression { Object: { } owner } => StandsInBlock( owner ),
            _ => false
        };

        // A value that takes its type from the left side has another text on its own

        private static bool CanBeText( Expression value ) => TupleValue.ValuesOf( value ) is { } values
            ? values.All( CanBeText )
            : value is not (TargetTypedExpression or LambdaExpression or ConstantExpression { Value: null } or DefaultExpression) && !ListValue.IsList( value );

        private static readonly ConditionalWeakTable<Expression, object> NewVariables = new();

        /// <summary>
        /// Whether a block is var ( a, b ) = ( 1, 2 ), where no variable has its value before all of them have.
        /// </summary>
        public static bool IsDeclaration( Expression block ) => NewVariables.TryGetValue( block, out _ );

        private sealed record Work( bool IsNew, List<ParameterExpression> Declared )
        {
            public List<ParameterExpression> Variables { get; } = [];
            public List<Expression> Body { get; } = [];
            public List<Expression> Assignments { get; } = [];
            public Dictionary<TuplePart, Expression> Targets { get; } = [];
            public Dictionary<TuplePart, ParameterExpression> Named { get; } = [];

            public Expression Hold( Expression value )
            {
                if ( value is ConstantExpression )
                    return value;

                var held = TupleNames.Variable( value );
                Variables.Add( held );
                Body.Add( Expression.Assign( held, value ) );
                return held;
            }
        }

        // The i of x[i++] is worked out before the right side

        private void HoldTargets( Work work )
        {
            foreach ( var part in parts )
            {
                part.Nested?.HoldTargets( work );

                if ( part.Target != null )
                    work.Targets[part] = HoldTarget( part.Target, work.Variables, work.Body );
            }
        }

        // Every value is worked out and converted before the first one is assigned, because the right
        // side can use what the left side changes: ( a, b ) = ( b, a ). Nothing can use a new variable.

        private Expression TakeApart( Expression right, Work work )
        {
            var values = Split( right, work );
            var results = new Expression[values.Count];

            for ( var i = 0; i < results.Length; i++ )
            {
                var part = parts[i];

                if ( part.Nested != null )
                {
                    results[i] = part.Nested.TakeApart( values[i], work );
                    continue;
                }

                if ( part.Target != null || part.DeclaredType != null )
                    TupleNames.Expect( values[i], part.Target?.Type ?? part.DeclaredType, part.Target == null ? part.Shape : TupleNames.Of( part.Target ) );

                var value = Give( values[i], part.Target?.Type ?? part.DeclaredType );

                if ( part.Target != null )
                {
                    results[i] = work.Hold( value );
                    work.Assignments.Add( AssignValue( work.Targets[part], results[i] ) );
                }
                else if ( part.Name == null )
                {
                    results[i] = work.Hold( value );
                }
                else
                {
                    var variable = part.DeclaredType == null ? TupleNames.Variable( value, part.Name ) : TupleNames.Set( Variable( value.Type, part.Name ), part.Shape );
                    ScriptLambda.SetName( value, part.Name );

                    if ( work.IsNew )
                    {
                        work.Body.Add( Expression.Assign( variable, value ) );
                    }
                    else
                    {
                        work.Assignments.Add( Expression.Assign( variable, work.Hold( value ) ) );
                    }

                    Declare( variable, part, work );
                    work.Named[part] = variable;
                    results[i] = work.IsNew ? variable : ((BinaryExpression) work.Assignments[^1]).Right;
                }
            }

            return TupleValue.Create( results );
        }

        private void Declare( ParameterExpression variable, TuplePart part, Work work )
        {
            context.ThrowIfDeclared( part.Name, part.End );
            context.AddDeclaration( part.Name, variable, part.End );

            if ( work.Declared == null )
            {
                context.Scope().AddFromExpression( part.Name, variable );
                return;
            }

            context.Scope().Variables.Add( part.Name, variable );
            work.Declared.Add( variable );
        }

        private static Expression Give( Expression value, Type type )
        {
            if ( type == null )
                return XsParsers.RequireType( value );

            if ( type == typeof( void ) )
                throw new SyntaxException( "A variable cannot be void." );

            var converted = ImplicitConversion.ConvertInStepsOrKeep( value, type );

            if ( converted.Type == type )
                return converted;

            return ImplicitConversion.TryConvertExactly( value, type, out converted )
                ? converted
                : throw new SyntaxException( ScriptError.OfOperator( "=", Variable( type ), value ) );
        }

        private IReadOnlyList<Expression> Split( Expression right, Work work )
        {
            if ( TupleValue.ValuesOf( right ) is { } values )
                return Require( values );

            TargetTypedExpression.ThrowIfNoTarget( right );

            if ( right.Type == typeof( void ) )
                throw new SyntaxException( "A value is needed here, but this has none." );

            var held = right as ParameterExpression ?? work.Hold( right );

            if ( TupleValue.IsTuple( right.Type ) )
                return Require( TupleValue.Fields( held ) );

            if ( TupleValue.IsReferenceTuple( right.Type ) )
                return Require( TupleValue.Fields( held ) );

            return Deconstruct( held, work );
        }

        private IReadOnlyList<Expression> Require( IReadOnlyList<Expression> values ) =>
            values.Count == parts.Count
                ? values
                : throw new SyntaxException( $"The left side takes {parts.Count} values, but the right side gives {values.Count}." );

        private Expression[] Deconstruct( Expression value, Work work )
        {
            work.Body.Add( CallDeconstruct( context, value, parts.Count, out var given ) );
            work.Variables.AddRange( given );
            return given;
        }
    }

    // Any type can say how to take it apart, with a method that gives the values in "out" parameters

    private static Expression CallDeconstruct( ParseContext context, Expression value, int count, out ParameterExpression[] given )
    {
        var (_, resolver) = context;
        var variables = new ParameterExpression[count];

        var arguments = variables.Select( ( _, i ) => (Expression) new ByRefArgumentExpression( "out", null, ( type, shape ) => variables[i] = TupleNames.Set( Variable( type ), shape ) ) ).ToArray();
        TupleNames.Prepare( value, arguments );

        try
        {
            var call = resolver.RewriteMemberExpression( value, "Deconstruct", null, arguments );
            given = variables;
            return call;
        }
        catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
        {
            throw new SyntaxException( $"A value of type '{value.Type}' can't be taken apart into {count} values." );
        }
    }

    // ( a, b ) == ( c, d ) compares value by value, after all of them are worked out

    private static Expression CompareTuples( ExpressionType type, Expression left, Expression right )
    {
        var variables = new List<ParameterExpression>();
        var body = new List<Expression>();

        var comparison = Compare( Hold( left ), Hold( right ) );

        return variables.Count == 0 ? comparison : Block( variables, [.. body, comparison] );

        HeldTuple Hold( Expression value )
        {
            if ( TupleValue.ValuesOf( value ) is { } values )
                return new( value.Type, null, [.. values.Select( Hold )] );

            if ( value is ConstantExpression or DefaultExpression or TargetTypedExpression )
                return new( value.Type, value, null );

            var held = TupleNames.Variable( value );
            variables.Add( held );
            body.Add( Assign( held, value ) );
            return new( held.Type, held, null );
        }

        Expression Compare( HeldTuple a, HeldTuple b )
        {
            if ( !IsTupleValue( a ) && !IsTupleValue( b ) )
            {
                var result = Operate( type, a.Value, b.Value );
                return result.Type == typeof( bool ) ? result : throw NoOperator( type, a.Value, b.Value );
            }

            var isEqual = type == ExpressionType.Equal;

            // Beside null, only whether there is a tuple counts

            if ( a.IsNull || b.IsNull )
            {
                var other = a.IsNull ? b : a;
                Expression hasValue = other.HasValue ?? Constant( true );
                return isEqual ? Not( hasValue ) : hasValue;
            }

            if ( !IsTupleValue( a ) || !IsTupleValue( b ) )
                throw NoTupleOperator( a, b );

            var (first, second) = (a.GetValues(), b.GetValues());

            if ( first.Count != second.Count )
                throw new SyntaxException( $"A tuple with {first.Count} values can't be compared with one that has {second.Count}." );

            var parts = first.Zip( second, Compare ).Aggregate( isEqual ? AndAlso : OrElse );

            return (a.HasValue, b.HasValue) switch
            {
                (null, null ) => parts,
                ({ } one, null ) => Beside( one ),
                (null, { } one ) => Beside( one ),
                ({ } one, { } two ) => isEqual
                    ? AndAlso( Equal( one, two ), OrElse( Not( one ), parts ) )
                    : OrElse( NotEqual( one, two ), AndAlso( one, parts ) )
            };

            Expression Beside( Expression hasValue ) => isEqual ? AndAlso( hasValue, parts ) : OrElse( Not( hasValue ), parts );
        }

        SyntaxException NoTupleOperator( HeldTuple a, HeldTuple b ) =>
            new( ScriptError.OfOperator( type == ExpressionType.Equal ? "==" : "!=", Default( Shown( a ) ), Default( Shown( b ) ) ) );

        static Type Shown( HeldTuple held ) => held.Type;
        static bool IsTupleValue( HeldTuple held ) => held.Values != null || TupleValue.IsTuple( Underlying( held.Type ) );
    }

    private sealed record HeldTuple( Type Type, Expression Value, IReadOnlyList<HeldTuple> Values )
    {
        public bool IsNull => Value != null && ImplicitConversion.IsNull( Value );
        public Expression HasValue => IsNullable( Type ) ? Property( Value, "HasValue" ) : null;

        public IReadOnlyList<HeldTuple> GetValues() =>
            Values ?? [.. TupleValue.Fields( IsNullable( Type ) ? Property( Value, "Value" ) : Value ).Select( field => new HeldTuple( field.Type, field, null ) )];
    }

    private static bool IsTupleOperand( Expression value ) =>
        value is UntypedTupleExpression || TupleValue.IsTuple( Underlying( value.Type ) );
}
