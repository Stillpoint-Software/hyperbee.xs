using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS;

// The expressions that name a type, or that C# has a short form for.

public partial class XsParser
{
    private const string InvalidConstant = "Invalid constant: expected a type, a name and a value.";

    // int x = 5, y = 6

    private static Parser<Expression> TypedDeclarationParser( Parser<Expression> expression, bool constant = false )
    {
        var value = EqualSign.SkipAnd( expression.ElseInvalidExpression() );
        var elements = Terms.Char( '=' ).SkipAnd( ArrayElementsParser( expression ) );

        return Located( NamedTypeAndName( constant ? ["="] : ["=", ";", ","] ) )
            .Then( ( ctx, declared ) =>
            {
                var (((type, shape), name), start) = declared;

                ctx.ThrowIfAfterOperator( constant ? XsContextExtensions.FindWord( ctx.Scanner.Cursor, "const", start ) : start );

                if ( type == typeof( void ) )
                    throw new SyntaxException( $"The variable '{name}' cannot be void.", ctx.Scanner.Cursor );

                var assignments = new List<Expression>();

                do
                {
                    // Declared before its value, so that a lambda can call itself
                    var variable = TupleNames.Set( Variable( type, name ), shape );
                    ctx.ThrowIfDeclared( name );
                    ctx.Scope().AddFromExpression( name, variable );
                    ctx.AddDeclaration( name, variable );

                    var initial = ParseValue( ctx, type, shape );
                    ScriptLambda.SetName( initial, name );
                    assignments.Add( ScriptError.Build( () => Assign( variable, initial ), () => ScriptError.OfOperator( "=", variable, initial ) ) );

                    if ( constant )
                        Constants.Add( variable, initial );

                } while ( TryReadNext( ctx, constant, out name ) );

                if ( assignments.Count == 1 )
                    return assignments[0];

                var declarations = Block( assignments );
                Declarations.Add( declarations, declarations );
                return declarations;
            } )
            .RequireTermination( require: true )
            .Named( "typed declaration" );

        Expression ParseValue( ParseContext ctx, Type type, TupleShape shape )
        {
            var list = new ParseResult<IReadOnlyList<Expression>>();

            if ( type.IsArray && elements.Parse( ctx, ref list ) )
                return NewArray( type.GetElementType(), list.Value, shape?.Parts[0] );

            var result = new ParseResult<Expression>();

            if ( !value.Parse( ctx, ref result ) )
                return Default( type );

            TupleNames.Expect( result.Value, type, shape );
            return ImplicitConversion.ConvertInStepsOrKeep( result.Value, type );
        }

        static bool TryReadNext( ParseContext ctx, bool constant, out string name )
        {
            var cursor = ctx.Scanner.Cursor;
            var start = cursor.Position;

            ctx.SkipWhiteSpace();

            if ( ctx.Scanner.ReadChar( ',' ) )
            {
                ctx.SkipWhiteSpace();

                if ( IdentifierReader.TryRead( cursor, out var identifier ) )
                {
                    name = identifier.ToString();
                    ctx.SkipWhiteSpace();

                    if ( constant && cursor.Current != '=' )
                        throw new SyntaxException( InvalidConstant, cursor );

                    if ( cursor.Current is '=' or ',' or ';' )
                        return true;
                }
            }

            cursor.ResetPosition( start );
            name = null;
            return false;
        }
    }

    private static KeywordParserPair<Expression> ConstantDeclarationParser( Parser<Expression> expression )
    {
        return new( "const", TypedDeclarationParser( expression, constant: true ).ElseError( InvalidConstant ) );
    }

    // typeof( int ). A type constant is the type itself, whose static members a script can use, so
    // the converted form is what marks a value of type Type.

    private static KeywordParserPair<Expression> TypeOfParser()
    {
        return new( "typeof",
            Between( Terms.Char( '(' ), TypeRuntime( TypeSuffix.Declared ).ElseError( InvalidTypeMessage ), Terms.Char( ')' ) )
                .Then<Expression>( static type => Convert( Constant( type ), typeof( Type ) ) )
                .Named( "typeof" )
        );
    }

    private static KeywordParserPair<Expression> SizeOfParser()
    {
        return new( "sizeof",
            Between( Terms.Char( '(' ), TypeRuntime( TypeSuffix.Declared ).ElseError( InvalidTypeMessage ), Terms.Char( ')' ) )
                .Then( SizeOf )
                .Named( "sizeof" )
        );
    }

    private static Expression SizeOf( Type type )
    {
        var number = type.IsEnum ? Enum.GetUnderlyingType( type ) : type;

        var size = Type.GetTypeCode( number ) switch
        {
            TypeCode.Boolean or TypeCode.Byte or TypeCode.SByte => 1,
            TypeCode.Char or TypeCode.Int16 or TypeCode.UInt16 => 2,
            TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Single => 4,
            TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Double => 8,
            TypeCode.Decimal => 16,
            _ => 0
        };

        if ( size > 0 )
            return Constant( size );

        // The size of another struct can depend on the computer that runs the script

        var hasReferences = !type.IsValueType || type == typeof( void ) || type.IsByRefLike ||
            (bool) typeof( RuntimeHelpers ).GetMethod( nameof( RuntimeHelpers.IsReferenceOrContainsReferences ) )!.MakeGenericMethod( type ).Invoke( null, null )!;

        // .NET Standard doesn't say where this is

        var sizeOf = typeof( object ).Assembly.GetType( "System.Runtime.CompilerServices.Unsafe" )?.GetMethod( "SizeOf" );

        return hasReferences || sizeOf == null
            ? throw new SyntaxException( $"'sizeof' needs a type that holds only numbers and other plain values, and '{type}' does not." )
            : Call( sizeOf.MakeGenericMethod( type ) );
    }

    private static KeywordParserPair<Expression> NameOfParser( Parser<Expression> variable, Parser<Expression> typeConstant )
    {
        // The name of a variable or a type, or of a member of one

        var name = Terms.Identifier().And( ZeroOrMany( Terms.Char( '.' ).SkipAnd( Terms.Identifier() ) ) );

        // List<int>, or a member of it

        var generic = typeConstant.ElseError( UnknownTypeMessage )
            .And( ZeroOrMany( Terms.Char( '.' ).SkipAnd( Terms.Identifier() ) ) )
            .Then<Expression>( ( ctx, parts ) =>
            {
                var (constant, rest) = parts;
                var type = (Type) ((ConstantExpression) constant).Value!;
                var names = rest.Select( part => part.ToString() ).ToArray();

                if ( names.Length == 0 )
                    return Constant( type.Name.Split( '`' )[0] );

                var (_, resolver) = ctx;
                return HasMembers( type, names ) ? Constant( names[^1] ) : throw resolver.NoMember( type, names[^1] );
            } );

        return new( "nameof",
            Between(
                Terms.Char( '(' ),
                If( HasTypeArguments, generic ).Or( name.Then<Expression>( ( ctx, parts ) =>
                {
                    var (first, rest) = parts;
                    var names = rest.Select( part => part.ToString() ).Prepend( first.ToString() ).ToArray();

                    if ( !Exists( ctx, names ) )
                        throw new SyntaxException( ctx.DescribeName( string.Join( ".", names ), ctx.Scanner.Cursor.Offset ), ctx.Scanner.Cursor );

                    if ( ctx is XsContext { Names: { } places } && ctx.Scope().Variables.TryGetValue( names[0], out var variable ) )
                        places.Use( first.Offset, names[0], variable );

                    return Constant( names[^1] );
                } ) ),
                Terms.Char( ')' )
            ).ElseError( "Invalid nameof: expected the name of a variable, a type or a member." )
            .Named( "nameof" )
        );

        static bool HasTypeArguments( ParseContext ctx )
        {
            var text = ctx.Scanner.Cursor.Span;
            var end = text.IndexOfAny( '<', ')' );
            return end > 0 && text[end] == '<';
        }

        static bool Exists( ParseContext ctx, string[] names )
        {
            var (scope, resolver) = ctx;

            if ( scope.Variables.TryGetValue( names[0], out var variable ) )
            {
                Expression value = variable;
                var members = names.AsSpan( 1 );

                while ( members.Length > 0 && TupleNames.FindField( value, members[0] ) is { } field )
                {
                    value = field;
                    members = members[1..];
                }

                return HasMembers( value.Type, members );
            }

            for ( var count = names.Length; count > 0; count-- )
            {
                if ( TypeRuntimeParser.ResolveTypeName( ctx, resolver, string.Join( ".", names.Take( count ) ) ) is { } type )
                    return HasMembers( type, names.AsSpan( count ) );
            }

            return false;
        }

        static bool HasMembers( Type type, ReadOnlySpan<string> names )
        {
            for ( var i = 0; i < names.Length; i++ )
            {
                var member = type.GetMember( names[i] ).FirstOrDefault();

                if ( member == null )
                    return false;

                if ( i == names.Length - 1 )
                    break;

                type = member switch
                {
                    PropertyInfo property => property.PropertyType,
                    FieldInfo field => field.FieldType,
                    Type nested => nested,
                    _ => typeof( void )
                };
            }

            return true;
        }
    }

    // (long) x. "(x)" is a group when x is a variable, and so is "(String)" in "(String).Empty",
    // because nothing that a cast could apply to comes next.

    private static Parser<Expression> CastParser( Parser<Expression> unary )
    {
        return Terms.Char( '(' )
            .SkipAnd( If( static ctx => !IsVariable( ctx ), NamedType( TypeSuffix.Declared ) ) )
            .AndSkip( Terms.Char( ')' ) )
            .When( static ( ctx, _ ) =>
            {
                ctx.SetOperand( ")" );
                return StartsOperand( ctx );
            } )
            .And( unary.ElseInvalidExpression() )
            .Then<Expression>( static parts =>
            {
                var ((type, shape), value) = parts;
                TupleNames.Expect( value, type, shape );
                return TupleNames.Named( CastValue( type, value ), shape );
            } )
            .Named( "cast" );
    }

    private static bool IsVariable( ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        var isVariable = IdentifierReader.TryRead( cursor, out var name ) && context.Scope().Variables.TryGetValue( name.ToString(), out _ );

        cursor.ResetPosition( start );
        return isVariable;
    }

    private static bool StartsOperand( ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        var current = cursor.Eof ? '\0' : cursor.Current;
        bool starts;

        if ( IdentifierReader.TryRead( cursor, out var word ) )
            starts = !(word.SequenceEqual( "as" ) || word.SequenceEqual( "is" ));
        else
            starts = current is '(' or '[' or '"' or '\'' or '`' or '@' or '~' or '-' or '+' or '.' or (>= '0' and <= '9') ||
                current == '!' && cursor.PeekNext() != '=';

        // "(String).Empty", but "(float) .5"
        if ( current == '.' && !char.IsDigit( cursor.PeekNext() ) )
            starts = false;

        cursor.ResetPosition( start );
        return starts;
    }

    // a?.B.C and a?[ 0 ]. Everything that follows is skipped when a is null.

    private static Parser<Expression> NullConditionalParser( Expression target, Parser<Expression> expression ) =>
        new NullConditional( target, expression );

    private sealed class NullConditional( Expression target, Parser<Expression> expression ) : Parser<Expression>
    {
        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            context.SkipWhiteSpace();

            var text = cursor.Span;

            // "x ?.5 : 1" is a choice
            if ( text.Length < 3 || text[0] != '?' || !(text[1] == '[' || text[1] == '.' && !char.IsDigit( text[2] )) )
            {
                cursor.ResetPosition( start );
                context.ExitParser( this );
                return false;
            }

            var isNullable = Nullable.GetUnderlyingType( target.Type ) != null;

            if ( target.Type.IsValueType && !isNullable || target is ConstantExpression { Value: Type } )
                throw new SyntaxException( $"'?{text[1]}' needs a value that can be null, but found {(target is ConstantExpression { Value: Type type } ? $"the type '{type}'" : $"a '{target.Type}'")}.", cursor );

            cursor.Advance();

            var held = target as ParameterExpression ?? TupleNames.Variable( target );
            Expression value = isNullable ? Property( held, "Value" ) : held;

            var chain = new ParseResult<Expression>();
            new LeftAssociativeParser<Expression>( Always( value ), Accessors( expression ) ).Parse( context, ref chain );

            result.Set( start.Offset, cursor.Offset, Build( held, chain.Value, isNullable ) );
            context.ExitParser( this );
            return true;
        }

        private Expression Build( ParameterExpression held, Expression body, bool isNullable )
        {
            Expression isNull = isNullable
                ? Not( Property( held, "HasValue" ) )
                : ReferenceEqual( held, Constant( null, held.Type ) );

            if ( body.Type.IsValueType && body.Type != typeof( void ) && Nullable.GetUnderlyingType( body.Type ) == null )
                body = Convert( body, typeof( Nullable<> ).MakeGenericType( body.Type ) );

            Expression choice = Condition( isNull, Default( body.Type ), body, body.Type );

            return held == target ? choice : Block( body.Type, [held], Assign( held, target ), choice );
        }
    }

    private static Func<Expression, int, Parser<Expression>>[] Accessors( Parser<Expression> expression ) =>
    [
        ( left, _ ) => MemberAccessParser( left, expression ),
        ( left, start ) => LambdaInvokeParser( left, start, expression ),
        ( left, _ ) => IndexerAccessParser( left, expression ),
        ( left, _ ) => NullConditionalParser( left, expression ),
        ( left, _ ) => NotNullParser( left )
    ];

    // x! says that x is not null, which XS doesn't ask for. "x != y" and "x ! = y" are something else.

    private static readonly Parser<Expression> NoNotNull = Terms.Char( '!' ).When( static ( _, _ ) => false ).Then<Expression>( static _ => null );

    private static Parser<Expression> NotNullParser( Expression value )
    {
        return value.Type == typeof( void ) || value is ConstantExpression { Value: Type }
            ? NoNotNull
            : If( static ctx => !ctx.IsAfterBody(), Terms.Char( '!' ) )
                .When( static ( ctx, _ ) => !StartsAssignment( ctx ) )
                .Then( _ => value );

        static bool StartsAssignment( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;
            var isNext = cursor.Current == '=';

            context.SkipWhiteSpace();

            var starts = isNext || cursor.Current == '=' && cursor.PeekNext() is not ('=' or '>');

            cursor.ResetPosition( start );
            return starts;
        }
    }

    // Arrays

    private static Parser<IReadOnlyList<Expression>> ArrayElementsParser( Parser<Expression> expression )
    {
        return Between(
            Terms.Char( '{' ),
            Separated( Terms.Char( ',' ), Value( expression ), 0, int.MaxValue ).AndSkip( OneOrDefault( Terms.Char( ',' ) ) ),
            Terms.Char( '}' )
        );
    }

    private static Expression NewArray( Type elementType, IReadOnlyList<Expression> elements, TupleShape shape )
    {
        foreach ( var element in elements )
            TupleNames.Expect( element, elementType, shape );

        return TupleNames.Set( NewArray( elementType, elements ), TupleShape.Create( null, [shape] ) );
    }

    private static Expression NewArray( Type elementType, IReadOnlyList<Expression> elements )
    {
        SpanItems.ThrowIfHeld( elementType, "An array" );

        return NewArrayInit( elementType, elements.Select( element => ImplicitConversion.TryConvertInSteps( element, elementType, out var converted )
            ? converted
            : throw new SyntaxException( $"An array of '{elementType}' can't hold a '{XsParsers.RequireType( element ).Type}'." ) ) );
    }

    // new[] { 1, 2.5 } has the one type that every element converts to

    private static Expression NewArray( IReadOnlyList<Expression> elements )
    {
        if ( elements.Count == 0 )
            throw new SyntaxException( "An array with no elements needs a type." );

        var best = elements[0];

        foreach ( var element in elements.Skip( 1 ) )
        {
            var other = element;

            if ( !ImplicitConversion.TryUnify( ref best, ref other ) )
                throw new SyntaxException( $"The elements of the array have no common type: {best.Type} and {element.Type}." );
        }

        return NewArray( best.Type, elements );
    }
}
