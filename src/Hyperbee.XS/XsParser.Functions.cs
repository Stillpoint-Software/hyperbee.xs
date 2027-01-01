using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Hyperbee.Collections;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.ImplicitConversion;

namespace Hyperbee.XS;

// Functions inside a script: int Twice( int x ) => x * 2;

public partial class XsParser
{
    // Words that are neither the type nor the name of a function, as in "catch when ( a ) { ... }"

    private static readonly string[] NoNames =
    [
        "new", "return", "throw", "else", "await", "yield", "goto", "case", "const", "in", "is", "as", "not", "and", "or", "when", "do", "using",
        "if", "loop", "switch", "try", "catch", "finally", "break", "continue", "typeof", "default", "nameof"
    ];

    private static readonly ConditionalWeakTable<ParameterExpression, LocalFunction> Functions = new();

    // Remembers where a function is used, for a message about a use that comes too early

    internal static void AddUse( ParseScope scope, ParameterExpression variable, int offset )
    {
        if ( !Functions.TryGetValue( variable, out var function ) || function.FirstUse <= offset )
            return;

        for ( var frame = scope.Frame; frame != null; frame = frame.Parent )
        {
            if ( frame.DeclaredFunctions.ContainsKey( function.Offset ) )
            {
                function.FirstUse = offset;
                return;
            }

            if ( frame.Function != null && frame.Parent?.DeclaredFunctions.ContainsKey( function.Offset ) == true )
                return; // in a function of the same block
        }
    }

    // Reads a function, or any other statement. The first statement of a block declares all the
    // functions of the block, so that it can call them.

    private sealed class FunctionOrStatementParser( Parser<Expression> statement, Parser<Expression> expression, Parser<Expression> block, XsConfig config ) : Parser<Expression>
    {
        private static readonly Parser<NamedType> TypeName = XsParsers.NamedType( TypeSuffix.Declared );

        private readonly HashSet<string> _keywords = [.. NoNames, .. config.Extensions.Select( extension => extension.Key ).Where( key => key != null )];

        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            if ( context is not XsContext xsContext || xsContext.GetFunctions( _keywords ) is not { IsEmpty: false } table )
                return statement.Parse( context, ref result );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            context.SkipWhiteSpace();

            var offset = cursor.Offset;

            if ( table.IsMisplaced( offset ) )
                throw new SyntaxException( "A function has to stand directly in a block.", cursor );

            if ( cursor.Eof || table.FindGroup( offset ) is not { } group )
            {
                cursor.ResetPosition( start );
                return statement.Parse( context, ref result );
            }

            DeclareAll( xsContext, group );

            if ( !group.Offsets.Contains( offset ) )
            {
                cursor.ResetPosition( start );
                return statement.Parse( context, ref result );
            }

            if ( !context.Scope().Frame.DeclaredFunctions.TryGetValue( offset, out var function ) )
                throw new SyntaxException( "A function has to stand directly in a block.", cursor );

            context.EnterParser( this );
            context.Scope().Frame.LastStatement = offset;
            result.Set( start.Offset, cursor.Offset, ReadFunction( xsContext, function ) );
            context.ExitParser( this );
            return true;
        }

        private void DeclareAll( XsContext context, FunctionGroup group )
        {
            for ( var frame = context.Scope.Frame; frame != null; frame = frame.Parent )
            {
                if ( frame.Functions == group )
                    return;
            }

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;
            var scope = context.Scope;

            scope.Frame.Functions = group;
            scope.Frame.VariablesAtStart = [.. scope.Variables.EnumerateValues( LinkedNode.Current )];

            foreach ( var offset in group.Offsets )
            {
                cursor.Advance( offset - cursor.Offset );

                var function = ReadHeader( context );
                scope.Variables.Add( function.Name, function.Variable );
                context.Names?.Declare( function.NameOffset, function.Name, function.Variable );
                scope.Frame.DeclaredFunctions[offset] = function;
            }

            cursor.ResetPosition( start );
        }

        private LocalFunction ReadHeader( XsContext context )
        {
            var cursor = context.Scanner.Cursor;
            var offset = cursor.Offset;
            var (returnType, returnShape) = TryReadWord( context, "void" ) ? new NamedType( typeof( void ), null ) : ReadType( context );

            context.SkipWhiteSpace();
            IdentifierReader.TryRead( cursor, out var word );

            var name = word.ToString();
            var nameOffset = cursor.Offset - name.Length;

            context.ThrowIfDeclared( name );

            if ( TryPeekChar( context, '<' ) )
                throw new SyntaxException( "A function in a script can't have type parameters.", cursor );

            TryReadChar( context, '(' );

            var parameters = new List<(string Name, Type Type, TupleShape Shape, string Modifier)>();
            var defaults = new List<Expression>();
            var places = new List<int>();

            while ( !TryReadChar( context, ')' ) )
            {
                context.SkipWhiteSpace();

                var modifier = ReadModifier( context );

                if ( modifier == null && TryPeekWord( context, out var before ) && before is "params" or "this" )
                    throw new SyntaxException( $"A parameter of a function in a script can't have '{before}'.", cursor );

                var (type, shape) = ReadType( context );

                context.SkipWhiteSpace();

                if ( !IdentifierReader.TryRead( cursor, out var parameter ) )
                    throw new SyntaxException( "Invalid syntax: expected the name of a parameter.", cursor );

                parameters.Add( (parameter.ToString(), type, shape, modifier) );
                places.Add( cursor.Offset - parameter.Length );

                context.SkipWhiteSpace();

                if ( TryPeekChar( context, '=' ) )
                {
                    if ( modifier != null )
                        throw new SyntaxException( $"The '{modifier}' parameter '{parameter.ToString()}' can't have a default value.", cursor );

                    TryReadChar( context, '=' );
                    defaults.Add( ReadDefault( context, parameter.ToString(), type ) );
                }
                else
                {
                    if ( defaults.Count > 0 && defaults[^1] != null )
                        throw new SyntaxException( $"The parameter '{parameter.ToString()}' needs a default value too, because the one before it has one.", cursor );

                    defaults.Add( null );
                }

                if ( TryReadChar( context, ',' ) )
                    continue;

                if ( TryReadChar( context, ')' ) )
                    break;

                throw context.FindMistake( "Invalid syntax: expected ',' or ')' after a parameter." );
            }

            Type[] types = [.. parameters.Select( parameter => parameter.Type ), returnType];

            if ( Array.Exists( types, type => type.IsByRefLike ) )
                throw new SyntaxException( $"A function in a script can't take or return a '{Array.Find( types, type => type.IsByRefLike )}'.", cursor, offset );

            var delegateType = FunctionType( context, [.. parameters.Select( parameter => (parameter.Type, parameter.Modifier) )], returnType );
            var variable = Variable( delegateType, name );

            // An Action has no place for "void" among its types

            var shapes = parameters.Select( parameter => parameter.Shape );

            if ( returnType != typeof( void ) )
                shapes = shapes.Append( returnShape );

            if ( delegateType.IsGenericType && shapes.ToArray() is { Length: > 0 } all && all.Length == delegateType.GetGenericArguments().Length )
                TupleNames.Set( variable, TupleShape.Create( null, all ) );

            var function = new LocalFunction( name, variable, [.. parameters], returnType, returnShape, offset ) { Defaults = [.. defaults], NameOffset = nameOffset, ParameterOffsets = [.. places] };

            Functions.Add( variable, function );
            TargetTypedExpression.WithChoice( variable, type => ConvertFunction( variable, type ) );

            return function;
        }

        // The header is read before the statements of its block, so only a constant is known here

        private Expression ReadDefault( XsContext context, string name, Type type )
        {
            context.SkipWhiteSpace();

            var cursor = context.Scanner.Cursor;
            var offset = cursor.Offset;
            var parsed = new ParseResult<Expression>();

            try
            {
                if ( !expression.Parse( context, ref parsed ) )
                    throw NoConstant();
            }
            catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) || exception is SyntaxException )
            {
                throw NoConstant();
            }

            var value = parsed.Value;

            if ( value is TargetTypedExpression ? !TargetTypedExpression.TryBind( value, type, out var converted ) : !TryConvert( value, type, out converted ) )
                throw new SyntaxException( $"The default value of '{name}' has to be a '{type}', but this is {(IsNull( value ) ? "null" : value is TargetTypedExpression ? "a value without a type" : $"a '{value.Type}'")}.", cursor, offset );

            return converted is DefaultExpression ? converted
                : IsConstant( converted ) ? Constant( Evaluate( converted ), type )
                : throw NoConstant();

            SyntaxException NoConstant() => new( $"The default value of '{name}' has to be a constant, such as 5, \"text\" or null.", cursor, offset );
        }

        private static NamedType ReadType( XsContext context )
        {
            context.SkipWhiteSpace();

            if ( TryPeekWord( context, out var word ) && word == "var" )
                throw new SyntaxException( "A function needs its types written out, so 'var' can't be used here.", context.Scanner.Cursor );

            var type = new ParseResult<NamedType>();

            if ( !TypeName.Parse( context, ref type ) )
                throw context.FindUnknownType() ?? new SyntaxException( InvalidTypeMessage, context.Scanner.Cursor );

            return type.Value.Type == typeof( void )
                ? throw new SyntaxException( "A parameter can't be 'void'.", context.Scanner.Cursor )
                : type.Value;
        }

        private FunctionDeclaration ReadFunction( XsContext context, LocalFunction function )
        {
            var cursor = context.Scanner.Cursor;
            var scope = context.Scope;
            var depth = scope.Depth;
            var (arrow, statementStart) = (context.ArmArrow, context.StatementStart);

            // The header was read when the block started

            var header = cursor.Offset;
            SourceText.SkipType( cursor.Buffer, ref header );
            header = cursor.Buffer.IndexOf( '(', header );
            SourceText.TrySkipTuple( cursor.Buffer.AsSpan( header ), out var length );
            cursor.Advance( header + length - cursor.Offset );

            context.ArmArrow = -1;
            scope.EnterScope( FrameType.Method );
            scope.Frame.Function = function;

            try
            {
                var parameters = new List<ParameterExpression>();

                foreach ( var (name, type, shape, modifier) in function.Parameters )
                {
                    context.ThrowIfDeclared( name, header + length );

                    var parameter = TupleNames.Set( CreateParameter( scope, type, name, modifier ), shape );
                    scope.Variables.Add( name, parameter );
                    context.Names?.Declare( function.ParameterOffsets[parameters.Count], name, parameter );
                    parameters.Add( parameter );
                }

                var body = ReadBody( context, function );

                // A script can't write this type, so the names of the result have to stand in the body

                if ( AnonymousTypes.IsFunction( function.Variable.Type ) && function.ReturnType != typeof( void ) )
                    body = TupleNames.Named( body, function.ReturnShape );

                var lambda = CreateLambda( context, body, [.. parameters], function.Offset );

                if ( lambda.Type != function.Variable.Type )
                    lambda = ScriptLambda.Convert( lambda, function.Variable.Type, ScriptLambda.BodyOf( lambda ) );

                ScriptLambda.SetName( lambda, function.Name );
                return new FunctionDeclaration( function, lambda );
            }
            finally
            {
                while ( scope.Depth > depth )
                    scope.ExitScope();

                (context.ArmArrow, context.StatementStart) = (arrow, statementStart);
            }
        }

        private Expression ReadBody( XsContext context, LocalFunction function )
        {
            var cursor = context.Scanner.Cursor;
            var body = new ParseResult<Expression>();
            var type = function.ReturnType;

            if ( cursor.Match( "=>" ) )
            {
                cursor.Advance( 2 );
                context.SkipWhiteSpace();

                var offset = cursor.Offset;

                if ( !expression.Parse( context, ref body ) )
                    throw context.FindMistake( InvalidExpressionMessage );

                if ( BodyParser.LastChar( cursor.Buffer, offset, cursor.Offset ) != ';' && !TryReadChar( context, ';' ) )
                    throw context.FindMistake( InvalidTerminationMessage );

                if ( type != typeof( void ) && !context.AlwaysLeaves( body.Value ) && CanSkipReturn( body.Value, context ) )
                    throw EndsWithoutValue();

                return type == typeof( void )
                    ? WithoutValue( body.Value )
                    : IsThrow( body.Value ) ? GiveType( body.Value, type ) : ConvertResult( function, XsParsers.RequireValue( context, body.Value, offset ), context, offset );
            }

            var start = cursor.Offset;
            block.Parse( context, ref body );

            while ( TryReadChar( context, ';' ) )
            {
                // As after any block
            }

            if ( type == typeof( void ) )
                return WithoutValue( body.Value );

            if ( AlwaysThrows( body.Value ) )
                return GiveType( body.Value, type );

            // The last statement gives the value, as it does in a script, unless the function never gets there

            if ( context.AlwaysLeaves( body.Value ) )
            {
                return context.Scope.Frame.ReturnLabel == null
                    ? Block( type, body.Value, Default( type ) )
                    : WithoutValue( body.Value );
            }

            if ( body.Value.Type == typeof( void ) || CanSkipReturn( body.Value, context ) )
                throw EndsWithoutValue();

            return ConvertLast( body.Value );

            SyntaxException EndsWithoutValue() =>
                new( $"The function '{function.Name}' can end without a value. It has to give a '{type}'.", cursor, function.Offset );

            Expression ConvertLast( Expression value ) => value is BlockExpression inner
                ? Block( type, inner.Variables, [.. inner.Expressions.SkipLast( 1 ), ConvertLast( inner.Expressions[^1] )] )
                : ConvertResult( function, value, context, context.Scope.Frame.LastStatement is > 0 and var last ? last : start );

            static Expression WithoutValue( Expression value ) => value.Type == typeof( void ) ? value : Block( typeof( void ), value );
        }
    }

    // if ( a ) return 1; has a value when it is last, but only because "return" has the type of its value

    internal static bool CanSkipReturn( Expression value, ParseContext context )
    {
        if ( context is XsContext { SkippableReturns: var skippable } && skippable.Contains( value ) )
            return true;

        if ( XsParsersHelper.WithoutStop( value ) is var statement && statement != value )
            return CanSkipReturn( statement, context );

        switch ( value )
        {
            case BlockExpression block:
                return CanSkipReturn( block.Expressions[^1], context );

            case TryExpression region:
                return CanSkipReturn( region.Body, context ) || region.Handlers.Any( handler => CanSkipReturn( handler.Body, context ) );

            case SwitchExpression { DefaultBody: not null } cases:
                return CanSkipReturn( cases.DefaultBody, context ) || cases.Cases.Any( item => CanSkipReturn( item.Body, context ) );

            case not ConditionalExpression:
                return false;
        }

        var choice = (ConditionalExpression) value;

        // if ( true ) always runs its body

        if ( XsParsersHelper.WithoutStop( choice.Test ) is ConstantExpression { Value: true } )
            return CanSkipReturn( choice.IfTrue, context );

        return choice.IfFalse is DefaultExpression && context.AlwaysLeaves( choice.IfTrue ) ||
               CanSkipReturn( choice.IfTrue, context ) ||
               CanSkipReturn( choice.IfFalse, context );
    }

    // What a function gives has the type that it declares

    private static Expression ConvertResult( LocalFunction function, Expression value, ParseContext context, int offset )
    {
        TupleNames.Expect( value, function.ReturnType, function.ReturnShape );

        if ( TryConvertExactly( value, function.ReturnType, out var converted ) || TryConvertInSteps( value, function.ReturnType, out converted ) )
            return converted;

        throw value is TargetTypedExpression target
            ? ScriptError.At( context, offset, target.CannotBe( function.ReturnType ) )
            : new SyntaxException( $"The function '{function.Name}' gives a '{function.ReturnType}', but this is a '{value.Type}'.", context.Scanner.Cursor, offset );
    }

    // A function goes where any delegate with fitting types is asked for: Predicate<int> p = IsEven

    private static Expression ConvertFunction( ParameterExpression function, Type type )
    {
        if ( !typeof( Delegate ).IsAssignableFrom( type ) || type.ContainsGenericParameters || type.GetMethod( "Invoke" ) is not { } invoke )
            return null;

        var own = function.Type.GetMethod( "Invoke" )!;
        var parameters = invoke.GetParameters().Select( parameter => Parameter( parameter.ParameterType, parameter.Name ) ).ToArray();
        var expected = own.GetParameters();

        if ( expected.Length != parameters.Length )
            return null;

        var arguments = new Expression[parameters.Length];
        var given = invoke.GetParameters();

        for ( var i = 0; i < arguments.Length; i++ )
        {
            if ( parameters[i].IsByRef || expected[i].ParameterType.IsByRef )
            {
                if ( given[i].ParameterType != expected[i].ParameterType || ModifierOf( given[i] ) != ModifierOf( expected[i] ) )
                    return null;

                arguments[i] = parameters[i];
                continue;
            }

            if ( !IsReferenceOrSame( parameters[i].Type, expected[i].ParameterType ) )
                return null;

            arguments[i] = parameters[i].Type == expected[i].ParameterType ? parameters[i] : Convert( parameters[i], expected[i].ParameterType );
        }

        if ( invoke.ReturnType != typeof( void ) && !IsReferenceOrSame( own.ReturnType, invoke.ReturnType ) || invoke.ReturnType == typeof( void ) && own.ReturnType != typeof( void ) )
            return null;

        Expression call = Invoke( function, arguments );
        return Lambda( type, call.Type == invoke.ReturnType ? call : Convert( call, invoke.ReturnType ), parameters );

        static bool IsReferenceOrSame( Type from, Type to ) => from == to || !from.IsValueType && !to.IsValueType && to.IsAssignableFrom( from );
    }
}
