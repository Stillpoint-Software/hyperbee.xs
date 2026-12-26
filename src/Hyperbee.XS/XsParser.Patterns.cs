using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.ImplicitConversion;

namespace Hyperbee.XS;

// Patterns: x is string s, x is > 3 and < 5, x switch { ... }, case string s when s.Length > 3:

public partial class XsParser
{
    // What a pattern tests, and the value as it is known to be when the test succeeds

    private readonly record struct Match( Expression Test, Expression Value );

    private abstract record Pattern
    {
        public abstract Match Build( ParseContext context, Expression input );

        public virtual bool Declares => false;
    }

    private sealed record DiscardPattern : Pattern
    {
        public override Match Build( ParseContext context, Expression input ) => new( True, input );
    }

    private sealed record NullPattern : Pattern
    {
        public override Match Build( ParseContext context, Expression input )
        {
            if ( input.Type.IsValueType && !IsNullable( input.Type ) )
                throw new SyntaxException( $"A value of type '{input.Type}' can't be null.", context.Scanner.Cursor );

            return new( Not( IsNotNull( input ) ), input );
        }
    }

    private sealed record NotPattern( Pattern Inner ) : Pattern
    {
        public override bool Declares => Inner.Declares;
        public override Match Build( ParseContext context, Expression input ) => new( Negated( Inner.Build( context, input ).Test ), input );

        private static Expression Negated( Expression test ) =>
            test is UnaryExpression { NodeType: ExpressionType.Not } not ? not.Operand : Not( test );
    }

    private sealed record AndPattern( Pattern Left, Pattern Right ) : Pattern
    {
        public override bool Declares => Left.Declares || Right.Declares;

        public override Match Build( ParseContext context, Expression input )
        {
            var (test, value) = Left.Build( context, input );
            var right = Right.Build( context, value );
            return new( Both( test, right.Test ), right.Value );
        }
    }

    private sealed record OrPattern( Pattern Left, Pattern Right ) : Pattern
    {
        public override Match Build( ParseContext context, Expression input )
        {
            if ( Left.Declares || Right.Declares )
                throw new SyntaxException( "A pattern with 'or' can't declare a variable.", context.Scanner.Cursor );

            return new( Expression.OrElse( Left.Build( context, input ).Test, Right.Build( context, input ).Test ), input );
        }
    }

    private sealed record ConstantPattern( Expression Value ) : Pattern
    {
        public override Match Build( ParseContext context, Expression input )
        {
            if ( !IsConstant( Value ) )
                throw new SyntaxException( $"A pattern needs a constant, but found {Value}.", context.Scanner.Cursor );

            var (test, input2) = Narrow( context, input, Value, out var constant );

            // Nothing equals NaN, but the pattern matches it
            if ( Read( constant ) is double.NaN or float.NaN )
                return new( Both( test, Call( constant.Type.GetMethod( nameof( double.IsNaN ) )!, Convert( input2, constant.Type ) ) ), input2 );

            return new( Both( test, Operate( ExpressionType.Equal, input2, constant ) ), input2 );
        }
    }

    private static object Read( Expression constant ) => constant switch
    {
        ConstantExpression { Value: { } value } => value,
        MemberExpression { Expression: null, Member: FieldInfo field } => field.GetValue( null ),
        UnaryExpression { NodeType: ExpressionType.Convert } convert when convert.Type == typeof( double ) && Read( convert.Operand ) is float.NaN => double.NaN,
        _ => null
    };

    private sealed record RelationalPattern( ExpressionType Operator, Expression Value ) : Pattern
    {
        public override Match Build( ParseContext context, Expression input )
        {
            if ( !IsConstant( Value ) || IsNull( Value ) || Value.Type == typeof( string ) )
                throw new SyntaxException( $"A pattern compares with a constant number, but found {Value}.", context.Scanner.Cursor );

            var (test, narrowed) = Narrow( context, input, Value, out var constant );
            return new( Both( test, Operate( Operator, narrowed, constant ) ), narrowed );
        }
    }

    private sealed record VarPattern( string Name ) : Pattern
    {
        public override bool Declares => Name != "_";

        public override Match Build( ParseContext context, Expression input ) =>
            new( Name == "_" ? True : Declare( context, Name, input ), input );
    }

    // string s, { Length: > 3 } s, string { Length: > 3 } s

    private sealed record TypePattern( Type Type, TupleShape Shape, IReadOnlyList<(string[] Path, Pattern Pattern)> Members, string Name ) : Pattern
    {
        public override bool Declares => Name is not (null or "_") || Members?.Any( member => member.Pattern.Declares ) == true;

        public override Match Build( ParseContext context, Expression input )
        {
            var type = Type ?? Underlying( input.Type );

            if ( (Name != null || Members != null) && !CanBe( input.Type, type ) )
                throw new SyntaxException( $"A value of type '{input.Type}' can't be a '{type}'.", context.Scanner.Cursor );

            // A plain "x is int" is also the test for a type that x can never have

            var test = Type == null
                ? !input.Type.IsValueType || IsNullable( input.Type ) ? IsNotNull( input ) : True
                : TypeIs( input, type );

            var value = input.Type == type || !CanBe( input.Type, type ) ? TupleNames.Named( input, Shape ) : TupleNames.Set( Convert( input, type ), Shape );

            foreach ( var (path, pattern) in Members ?? [] )
                test = Both( test, BuildMember( context, value, path, pattern ) );

            if ( Name is not (null or "_") )
                test = Both( test, Declare( context, Name, value ) );

            return new( test, value );
        }

        // { A.B: 5 } is { A: { B: 5 } }
        private static Expression BuildMember( ParseContext context, Expression value, Span<string> path, Pattern pattern )
        {
            var (_, resolver) = context;
            // The names of a tuple are not known any more when the patterns are compared
            path[0] = TupleNames.FindField( TupleNames.Of( value ), path[0] ) ?? path[0];

            var member = resolver.RewriteMemberExpression( value, path[0], null, null );

            if ( path.Length == 1 )
                return Hold( member, held => pattern.Build( context, held ).Test );

            var held = TupleNames.Variable( member );
            var inner = IsNullable( held.Type ) ? Property( held, "Value" ) : (Expression) held;
            var test = BuildMember( context, inner, path[1..], pattern );

            if ( !held.Type.IsValueType || IsNullable( held.Type ) )
                test = Both( IsNotNull( held ), test );

            return Block( typeof( bool ), [held], Assign( held, member ), test );
        }
    }

    private static readonly Expression True = Constant( true );

    private static Expression Both( Expression left, Expression right ) =>
        left == True ? right : right == True ? left : Expression.AndAlso( left, right );

    private static Expression IsNotNull( Expression value ) => IsNullable( value.Type )
        ? Property( value, "HasValue" )
        : ReferenceNotEqual( value, Constant( null, value.Type ) );

    private static Expression Declare( ParseContext context, string name, Expression value )
    {
        context.ThrowIfDeclared( name );

        var variable = TupleNames.Variable( value, name );
        context.Scope().AddFromExpression( name, variable );
        return Block( Assign( variable, value ), True );
    }

    // Works a value out once, for tests that read it more than once
    private static Expression Hold( Expression value, Func<Expression, Expression> test )
    {
        if ( value is ParameterExpression )
            return test( value );

        var held = TupleNames.Variable( value );
        var result = test( held );

        return result == True ? result : Block( result.Type, [held], Assign( held, value ), result );
    }

    // Gives a value and a constant the same type. An object is tested for the type first.

    private static Match Narrow( ParseContext context, Expression input, Expression value, out Expression constant )
    {
        if ( TryConvert( value, input.Type, out constant ) && input.Type != typeof( object ) && !input.Type.IsInterface && input.Type != typeof( ValueType ) && input.Type != typeof( Enum ) )
            return new( True, input );

        if ( !CanBe( input.Type, value.Type ) || input.Type.IsValueType )
            throw new SyntaxException( $"A value of type '{input.Type}' can't be compared with a '{value.Type}'.", context.Scanner.Cursor );

        constant = value;
        return new( TypeIs( input, value.Type ), Convert( input, value.Type ) );
    }

    private static bool CanBe( Type from, Type to )
    {
        from = Underlying( from );
        to = Underlying( to );

        return to.IsAssignableFrom( from ) || from.IsAssignableFrom( to ) ||
            !from.IsValueType && !to.IsValueType && (from.IsInterface && !to.IsSealed || to.IsInterface && !from.IsSealed);
    }

    private static bool IsConstant( Expression value ) => value switch
    {
        ConstantExpression constant => constant.Value is not Type,
        DefaultExpression => value.Type != typeof( void ),
        ParameterExpression => Constants.TryGetValue( value, out _ ),
        MemberExpression { Member: FieldInfo field } => field.IsLiteral || field.IsInitOnly && field.IsStatic && field.FieldType == typeof( decimal ),
        UnaryExpression unary => unary.Operand != null && IsConstant( unary.Operand ),
        BinaryExpression binary => IsConstant( binary.Left ) && IsConstant( binary.Right ),
        _ => false
    };

    // Reads patterns by hand, because what a word means depends on the words around it

    private sealed class PatternReader( Parser<Expression> variable, Parser<Expression> operand )
    {
        private static readonly Parser<NamedType> TypeName = XsParsers.NamedType( TypeSuffix.Pattern );

        public Pattern Read( ParseContext context )
        {
            var left = ReadAnd( context );

            while ( TryReadWord( context, "or" ) )
                left = new OrPattern( left, ReadAnd( context ) );

            return left;
        }

        private Pattern ReadAnd( ParseContext context )
        {
            var left = ReadNot( context );

            while ( TryReadWord( context, "and" ) )
                left = new AndPattern( left, ReadNot( context ) );

            return left;
        }

        private Pattern ReadNot( ParseContext context ) =>
            TryReadWord( context, "not" ) ? new NotPattern( ReadNot( context ) ) : ReadPrimary( context );

        private Pattern ReadPrimary( ParseContext context )
        {
            context.SkipWhiteSpace();

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            if ( TryReadChar( context, '(' ) )
            {
                // "( 1 + 2 ) * 3" and "(int) x" are constants, not patterns in parentheses

                if ( !IsCast( context, start ) )
                {
                    var inner = Read( context );

                    if ( !TryReadChar( context, ')' ) )
                        throw new SyntaxException( "Invalid pattern: expected ')'.", cursor );

                    context.SkipWhiteSpace();

                    if ( cursor.Eof || cursor.Current is not ('+' or '-' or '*' or '/' or '%') )
                        return inner;
                }

                cursor.ResetPosition( start );
                return ReadConstant( context );
            }

            if ( !cursor.Eof && cursor.Current is '<' or '>' )
            {
                var isLess = cursor.Current == '<';
                cursor.Advance();

                var orEqual = context.Scanner.ReadChar( '=' );
                var limit = ((ConstantPattern) ReadConstant( context )).Value;

                return new RelationalPattern( (isLess, orEqual) switch
                {
                    (true, true ) => ExpressionType.LessThanOrEqual,
                    (true, false ) => ExpressionType.LessThan,
                    (false, true ) => ExpressionType.GreaterThanOrEqual,
                    (false, false ) => ExpressionType.GreaterThan
                }, limit );
            }

            if ( !cursor.Eof && cursor.Current == '{' )
                return new TypePattern( null, null, ReadMembers( context ), ReadName( context ) );

            if ( TryReadWord( context, "null" ) )
                return new NullPattern();

            var known = new ParseResult<Expression>();

            if ( variable.Parse( context, ref known ) )
            {
                cursor.ResetPosition( start );
                return ReadConstant( context );
            }

            if ( TryReadWord( context, "_" ) )
                return new DiscardPattern();

            if ( TryReadWord( context, "var" ) )
                return new VarPattern( ReadName( context ) ?? throw new SyntaxException( "Invalid pattern: expected a name after 'var'.", cursor ) );

            // "int.MaxValue" starts like a type

            var type = new ParseResult<NamedType>();

            if ( TypeName.Parse( context, ref type ) && (cursor.Eof || cursor.Current is not ('.' or '(')) )
            {
                context.SkipWhiteSpace();
                var members = !cursor.Eof && cursor.Current == '{' ? ReadMembers( context ) : null;
                return new TypePattern( type.Value.Type, type.Value.Shape, members, ReadName( context ) );
            }

            cursor.ResetPosition( start );
            return ReadConstant( context );
        }

        private static bool IsCast( ParseContext context, TextPosition start )
        {
            var cursor = context.Scanner.Cursor;
            var inner = cursor.Position;
            var type = new ParseResult<NamedType>();

            var isCast = TypeName.Parse( context, ref type ) && TryReadChar( context, ')' ) && StartsOperand( context ) && !StartsWithWord( context );

            cursor.ResetPosition( isCast ? start : inner );
            return isCast;
        }

        // "(int) and > 5"
        private static bool StartsWithWord( ParseContext context ) =>
            TryPeekWord( context, out var word ) && word is "and" or "or" or "when";

        private ConstantPattern ReadConstant( ParseContext context )
        {
            var value = new ParseResult<Expression>();

            return operand.Parse( context, ref value )
                ? new ConstantPattern( value.Value )
                : throw context.FindMistake( "Invalid pattern." );
        }

        private List<(string[], Pattern)> ReadMembers( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var members = new List<(string[], Pattern)>();

            TryReadChar( context, '{' );

            while ( !TryReadChar( context, '}' ) )
            {
                var path = new List<string>();

                do
                {
                    context.SkipWhiteSpace();

                    if ( !IdentifierReader.TryRead( cursor, out var name ) )
                        throw new SyntaxException( "Invalid pattern: expected the name of a member.", cursor );

                    path.Add( name.ToString() );
                } while ( TryReadChar( context, '.' ) );

                if ( !TryReadChar( context, ':' ) )
                    throw new SyntaxException( "Invalid pattern: expected ':' after the name of a member.", cursor );

                members.Add( ([.. path], Read( context )) );

                if ( TryReadChar( context, ',' ) )
                    continue;

                if ( TryReadChar( context, '}' ) )
                    break;

                throw new SyntaxException( "Invalid pattern: expected '}'.", cursor );
            }

            return members;
        }

        private static string ReadName( ParseContext context )
        {
            if ( !TryPeekWord( context, out var word ) || word is "and" or "or" or "when" or "is" or "as" or "switch" )
                return null;

            TryReadWord( context, word );
            return word;
        }
    }

    private static bool TryReadChar( ParseContext context, char expected )
    {
        var start = context.Scanner.Cursor.Position;

        context.SkipWhiteSpace();

        if ( context.Scanner.ReadChar( expected ) )
            return true;

        context.Scanner.Cursor.ResetPosition( start );
        return false;
    }

    private static bool TryPeekWord( ParseContext context, out string word )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        word = IdentifierReader.TryRead( cursor, out var identifier ) ? identifier.ToString() : null;

        cursor.ResetPosition( start );
        return word != null;
    }

    private static bool TryReadWord( ParseContext context, string expected )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        if ( IdentifierReader.TryRead( cursor, out var word ) && word.SequenceEqual( expected ) )
            return true;

        cursor.ResetPosition( start );
        return false;
    }

    // value is pattern

    private sealed class IsPatternParser( Expression left, PatternReader patterns ) : Parser<Expression>
    {
        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var start = context.Scanner.Cursor.Offset;
            var isMatch = TryReadWord( context, "is" );
            var offset = context.Scanner.Cursor.Offset - 2;

            if ( isMatch )
            {
                ThrowIfNoValue( left, "is", context );

                var pattern = patterns.Read( context );
                var end = context.Scanner.Cursor.Offset;

                var test = pattern is TypePattern { Name: null, Members: null } type
                    ? TypeIs( left, type.Type )
                    : Hold( left, held => pattern.Build( context, held ).Test );

                WarnAboutPattern( context, left.Type, pattern, offset );
                result.Set( start, end, test );
            }

            context.ExitParser( this );
            return isMatch;
        }
    }

    // value switch { pattern when guard => result, ... }

    private sealed class SwitchExpressionParser( Expression left, PatternReader patterns, Parser<Expression> expression ) : Parser<Expression>
    {
        private readonly Parser<Expression> _choice = Choice( expression );

        private sealed record Arm( Expression Test, IReadOnlyList<ParameterExpression> Variables, Expression Value, Reach Reach );

        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            if ( !TryReadWord( context, "switch" ) || !TryReadChar( context, '{' ) )
            {
                cursor.ResetPosition( start );
                context.ExitParser( this );
                return false;
            }

            ThrowIfNoValue( left, "switch", context );

            var held = left as ParameterExpression ?? TupleNames.Variable( left );
            var arms = new List<Arm>();

            while ( !TryReadChar( context, '}' ) )
            {
                arms.Add( ReadArm( context, held ) );

                if ( TryReadChar( context, ',' ) )
                    continue;

                if ( TryReadChar( context, '}' ) )
                    break;

                throw new SyntaxException( "Invalid switch: expected ',' or '}' after an arm.", cursor );
            }

            if ( arms.Count == 0 )
                throw new SyntaxException( "A switch needs at least one arm.", cursor );

            ThrowIfNeverRuns( context, left.Type, [.. arms.Select( arm => arm.Reach )] );

            var values = arms.Select( arm => arm.Value ).ToArray();
            var type = FindCommonType( values );

            var value = type == null
                ? new UntypedChoiceExpression( "The arms of the switch have no common type.", values, Build )
                : Build( type );

            if ( type != null && !values.Contains( value ) )
                TargetTypedExpression.WithChoice( value, Build );

            result.Set( start.Offset, cursor.Offset, value );
            context.ExitParser( this );
            return true;

            Expression Build( Type target )
            {
                if ( ConvertAll( values, target ) is not { } converted )
                    return null;

                Expression body = arms[^1].Test == True ? null : Throw( New( NoMatch ), target );

                for ( var i = arms.Count - 1; i >= 0; i-- )
                {
                    var (test, variables, _, _) = arms[i];

                    body = test == True ? converted[i] : Condition( test, converted[i], body!, target );

                    if ( variables.Count > 0 )
                        body = Block( target, variables, body );
                }

                return held == left ? body : Block( target, [held], Assign( held, left ), body );
            }
        }

        private Arm ReadArm( ParseContext context, ParameterExpression held )
        {
            var cursor = context.Scanner.Cursor;
            var xsContext = (XsContext) context;
            var outerArrow = xsContext.ArmArrow;

            context.SkipWhiteSpace();

            if ( TryPeekWord( context, out var word ) && word is "case" or "default" && !context.Scope().Variables.TryGetValue( word, out _ ) && !IsDefaultValue( context, word ) )
                throw new SyntaxException( "An arm of a switch that gives a value is 'pattern => value', and '_ => value' takes the rest.", cursor );

            xsContext.ArmArrow = cursor.Offset + SourceText.SkipExpression( cursor.Span, 0, toArrow: true );

            context.EnterScope( FrameType.Block );

            var offset = cursor.Offset;
            var pattern = patterns.Read( context );
            var test = pattern.Build( context, held ).Test;
            var hasGuard = TryReadWord( context, "when" );

            if ( hasGuard )
                test = Both( test, ReadGuard( context, expression ) );

            context.SkipWhiteSpace();

            if ( cursor.Offset != xsContext.ArmArrow || !cursor.Match( "=>" ) )
                throw new SyntaxException( "Invalid switch: expected '=>' after a pattern.", cursor );

            cursor.Advance( 2 );
            xsContext.ArmArrow = outerArrow;

            var value = new ParseResult<Expression>();

            if ( !_choice.Parse( context, ref value ) )
                throw new SyntaxException( "Invalid switch: expected a value after '=>'.", cursor );

            var variables = context.Scope().TakeVariables();
            context.ExitScope();

            return new Arm( test, variables, value.Value, new Reach( pattern, hasGuard, offset ) );
        }

        // default( int ) => ...

        private static bool IsDefaultValue( ParseContext context, string word )
        {
            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            var isValue = word == "default" && TryReadWord( context, word ) && TryReadChar( context, '(' );

            cursor.ResetPosition( start );
            return isValue;
        }

        // What C# throws, where the library has it
        private static readonly ConstructorInfo NoMatch =
            (Type.GetType( "System.Runtime.CompilerServices.SwitchExpressionException, System.Runtime.Extensions" ) ?? typeof( InvalidOperationException ))
            .GetConstructor( Type.EmptyTypes )!;
    }

    private static Expression ReadGuard( ParseContext context, Parser<Expression> expression )
    {
        var guard = new ParseResult<Expression>();

        if ( !expression.Parse( context, ref guard ) || !TryConvert( guard.Value, typeof( bool ), out var condition ) )
            throw new SyntaxException( "'when' needs a condition.", context.Scanner.Cursor );

        return condition;
    }

    private static void ThrowIfNoValue( Expression value, string before, ParseContext context )
    {
        TargetTypedExpression.ThrowIfNoTarget( value );

        if ( value.Type == typeof( void ) )
            throw new SyntaxException( $"The expression before '{before}' has no value.", context.Scanner.Cursor );
    }
}
