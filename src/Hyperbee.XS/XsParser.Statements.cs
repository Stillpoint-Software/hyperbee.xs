using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS;

public partial class XsParser
{
    // Terminated Statement Parsers

    private static KeywordParserPair<Expression> BreakParser()
    {
        return new( "break",
            Always()
            .Then<Expression>( static ( ctx, _ ) =>
            {
                var (_, _, frame) = ctx;
                var breakLabel = frame.ResolveBreakLabel();

                if ( breakLabel == null )
                    throw new Exception( "Invalid use of 'break' outside of a loop or switch." );

                return Break( breakLabel );
            } )
            .AndSkip( Terminator )
        );
    }

    private static KeywordParserPair<Expression> ContinueParser()
    {
        return new( "continue",
            Always().Then<Expression>( static ( ctx, _ ) =>
            {
                var (_, _, frame) = ctx;
                var continueLabel = frame.ResolveContinueLabel();

                if ( continueLabel == null )
                    throw new Exception( "Invalid use of 'continue' outside of a loop." );

                return Continue( continueLabel );
            } )
            .AndSkip( Terminator )
        );
    }

    private static KeywordParserPair<Expression> GotoParser()
    {
        return new( "goto",
            Terms.Identifier()
            .Then<Expression>( static ( ctx, labelName ) =>
            {
                var (_, _, frame) = ctx;
                var label = frame.GetOrCreateLabel( labelName.ToString() );
                return ctx.WithInterruptCheck( Goto( label ) );
            } )
            .AndSkip( Terminator )
        );
    }

    private static Parser<Expression> LabelParser()
    {
        return Terms.Identifier()
            .AndSkip( Colon )
            .AndSkip( Literals.WhiteSpace( includeNewLines: true ) )
            .Then<Expression>( static ( ctx, labelName ) =>
            {
                var (_, _, frame) = ctx;

                var label = frame.GetOrCreateLabel( labelName.ToString() );
                return Label( label );
            }
        );
    }

    private static KeywordParserPair<Expression> ReturnParser( Parser<Expression> expression )
    {
        return new( "return",
            OneOrDefault( expression )
            .Then<Expression>( static ( ctx, returnValue ) =>
            {
                var (_, _, frame) = ctx;

                var returnType = returnValue?.Type ?? typeof( void );
                var returnLabel = frame.GetOrCreateReturnLabel( returnType );

                return returnType == typeof( void )
                    ? Return( returnLabel )
                    : Return( returnLabel, returnValue, returnType );
            } )
            .AndSkip( Terminator )
        );
    }

    private static KeywordParserPair<Expression> ThrowParser( Parser<Expression> expression )
    {
        return new( "throw",
            OneOrDefault( expression )
            .Then<Expression>( static exceptionExpression =>
            {
                if ( exceptionExpression != null && !typeof( Exception ).IsAssignableFrom( exceptionExpression.Type ) )
                {
                    throw new InvalidOperationException(
                        $"Invalid throw argument: Expected an exception type, but found {exceptionExpression.Type}." );
                }

                return Throw( exceptionExpression );
            } )
            .AndSkip( Terminator )
        );
    }

    // Compound Statement Parsers

    private static Parser<Expression> BlockParser( Deferred<Expression> statement )
    {
        return BoundedIfStartsWith(
            "{",
            static ctx =>
            {
                ctx.EnterScope( FrameType.Block );
            },
            Between(
                OpenBrace,
                ZeroOrMany( statement ),
                CloseBrace
            )
            .Then( ConvertToSingleExpression )
            .RequireTermination( false ),
            static ctx =>
            {
                ctx.ExitScope();
            }
        ).Named( "block" );
    }

    private static KeywordParserPair<Expression> ConditionalParser( Parser<Expression> expression, Deferred<Expression> statement )
    {
        return new( "if",
            Between(
                OpenParen,
                expression.ElseInvalidExpression(),
                CloseParen
            )
            .And( statement )
            .And(
                OneOrDefault(
                    Terms.Text( "else" )
                    .SkipAnd( statement.ElseInvalidStatement() )
                )
            )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (test, trueExprs, falseExprs) = parts;

                var type = trueExprs.Type;
                return Condition( test, trueExprs, falseExprs ?? Default( type ), type );
            } )
            .Named( "if" )
        );
    }

    private static KeywordParserPair<Expression> DefaultParser( Parser<Expression> typeConstant )
    {
        return new( "default",
            Between(
                OpenParen,
                typeConstant.ElseInvalidType(),
                CloseParen
            )
            .Then<Expression>( static ( ctx, typeConstant ) =>
            {
                if ( typeConstant is not ConstantExpression constant || constant.Value is not Type type )
                    throw new SyntaxException( "Unable to create default type.", ctx.Scanner.Cursor );

                return Default( type );
            } )
            .Named( "default" )
        );
    }

    private static KeywordParserPair<Expression> DeclarationParser( Parser<Expression> expression )
    {
        return new( "var",
            Terms.Identifier()
            .AndSkip( Assignment )
            .And( expression.ElseInvalidExpression() )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (ident, right) = parts;

                var left = ident.ToString()!;

                var variable = Variable( right.Type, left );

                ctx.Scope().Variables.Add( left, variable );

                return Assign( variable, right );
            } )
            .Named( "declaration" )
        );
    }

    private static KeywordParserPair<Expression> LoopParser( Parser<Expression> blockExpression )
    {
        return new( "loop",
            Always().Then( ( ctx, _ ) =>
            {
                var breakLabel = Label( typeof( void ), "Break" );
                var continueLabel = Label( typeof( void ), "Continue" );

                ctx.EnterScope( FrameType.Statement, breakLabel, continueLabel );

                return (breakLabel, continueLabel);
            } )
            .And( blockExpression.ElseInvalidStatement() )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var ((breakLabel, continueLabel), body) = parts;

                try
                {
                    return Loop( ctx.WithInterruptCheck( body ), breakLabel, continueLabel );
                }
                finally
                {
                    ctx.ExitScope();
                }
            } )
            .Named( "loop" )
        );
    }

    private static KeywordParserPair<Expression> SwitchParser( Parser<Expression> expression, Deferred<Expression> statement )
    {
        return new( "switch",
            Bounded(
                ctx => ctx.EnterScope( FrameType.Statement ),
                Between(
                    OpenParen,
                    expression,
                    CloseParen
                )
                .And(
                    Between(
                        OpenBrace,
                        ZeroOrMany( Case( expression, statement ) )
                            .And( OneOrDefault( Default( statement ) ) ),
                        CloseBrace
                    )
                )
                .Then<Expression>( static ( ctx, parts ) =>
                {
                    var (switchValue, (cases, defaultBody)) = parts;

                    return Switch( switchValue, defaultBody, [.. cases] );
                } ),
                ctx => ctx.ExitScope()
            )
            .Named( "switch" )
        );

        static Parser<SwitchCase> Case( Parser<Expression> expression, Deferred<Expression> statement )
        {
            return Terms.Text( "case" )
                .SkipAnd( expression.ElseInvalidExpression() )
                .AndSkip( Colon )
                .And(
                    ZeroOrMany( BreakOn( EndCase(), statement ) )
                )
                .Then( static ( ctx, parts ) =>
                {
                    var (testExpression, statements) = parts;
                    var body = ConvertToSingleExpression( ctx, statements );
                    return SwitchCase( body, testExpression );
                } )
                .Named( "case" );
        }

        static Parser<Expression> Default( Deferred<Expression> statement )
        {
            return Terms.Text( "default" )
                .SkipAnd( Colon )
                .SkipAnd( ZeroOrMany( statement ) )
                .Then( static ( ctx, statements ) =>
                {
                    var body = ConvertToSingleExpression( ctx, statements );
                    return body;
                } )
                .Named( "default case" );
        }

        static Parser<string> EndCase()
        {
            return Terms.Text( "case" ).Or( Terms.Text( "default" ) ).Or( Terms.Text( "}" ) );
        }
    }

    private static KeywordParserPair<Expression> TryCatchParser( Deferred<Expression> statement )
    {
        return new( "try",
            statement
            .And(
                ZeroOrMany(
                    Terms.Text( "catch" )
                    .SkipAnd(
                        // The catch variable lives in a scope of its own, so the
                        // catch body can use it and nothing after the catch can.
                        Bounded(
                            static ctx =>
                            {
                                ctx.EnterScope( FrameType.Block );
                            },
                            Between(
                                OpenParen,
                                Terms.Identifier().And( OneOrDefault( Terms.Identifier() ) ),
                                CloseParen
                            )
                            .Then( static ( ctx, parts ) =>
                            {
                                var (scope, resolver) = ctx;
                                var (typeName, variableName) = parts;

                                var type = resolver.ResolveType( typeName.ToString()! );

                                if ( type == null )
                                    throw new InvalidOperationException( $"Unknown type: {typeName}." );

                                if ( variableName.Length == 0 )
                                    return Parameter( type );

                                var name = variableName.ToString()!;
                                var parameter = Parameter( type, name );

                                scope.Variables.Add( name, parameter );

                                return parameter;
                            } )
                            .And( statement.ElseInvalidStatement() ),
                            static ctx =>
                            {
                                ctx.ExitScope();
                            }
                        )
                    )
                )
            )
            .And(
                OneOrDefault(
                    Terms.Text( "finally" )
                    .SkipAnd( statement.ElseInvalidStatement() )
                )
            )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (tryParts, catchParts, finallyParts) = parts;

                var tryType = tryParts?.Type ?? typeof( void );

                var catchBlocks = catchParts.Select( part =>
                {
                    var (exceptionVariable, catchBody) = part;

                    return Catch(
                        exceptionVariable,
                        // Checked here so that a script cannot catch the interrupt and carry on.
                        Block( tryType, ctx.WithInterruptCheck( catchBody ) )
                    );
                } ).ToArray();

                return TryCatchFinally(
                    tryParts!,
                    finallyParts,
                    catchBlocks
                );

            } )
            .Named( "try" )
        );
    }

    private static KeywordParserPair<Expression> NewParser( Parser<Expression> expression )
    {
        var closeParenWithError =
            Terms.Char( ')' ).ElseError( "Invalid new expression: expected closing parenthesis ')'." );
        var closeBracketWithError =
            Terms.Char( ']' ).ElseError( "Invalid new array expression: expected closing bracket ']'." );
        var openBrace = Terms.Char( '{' );
        var closeBraceWithError = Terms.Char( '}' ).ElseError( "Expected closing brace '}' for initializer." );

        var initializerParser =
            OneOrDefault(
                openBrace.SkipAnd(
                    Separated( Terms.Char( ',' ), expression )
                ).AndSkip( closeBraceWithError )
            );

        var objectConstructor =
            Terms.Char( '(' )
                .SkipAnd(
                    ArgsParser( expression )
                )
                .AndSkip(
                    closeParenWithError
                )
                .And(
                    initializerParser
                )
                .Then( static parts =>
                {
                    var (bounds, initial) = parts;
                    return initial == null
                        ? (ConstructorType.Object, bounds, null)
                        : (ConstructorType.ListInit, bounds, initial);
                } );

        var arrayConstructor =
            Terms.Char( '[' )
                .SkipAnd(
                    Separated( Terms.Char( ',' ), expression, 0, int.MaxValue )
                )
                .AndSkip(
                    closeBracketWithError
                )
                .And(
                    initializerParser
                )
                .Then( static parts =>
                {
                    var (bounds, initial) = parts;
                    return initial == null
                        ? (ConstructorType.ArrayBounds, bounds, null)
                        : (ConstructorType.ArrayInit, bounds, initial);
                } );

        var rankSpecifier =
            Terms.Char( '[' ).SkipAnd( Terms.Char( ']' ) );

        var jaggedArrayTypeExt = rankSpecifier.When( ( ctx, _ ) =>
        {
            var start = ctx.Scanner.Cursor.Position;

            ctx.Scanner.SkipWhiteSpace();

            var hasNextBracket = ctx.Scanner.ReadChar( '[' );

            ctx.Scanner.Cursor.ResetPosition( start );

            return hasNextBracket;
        } );

        return new KeywordParserPair<Expression>( "new",
            TypeRuntime()
                .And( ZeroOrMany( jaggedArrayTypeExt ) )
                .Then( static parts =>
                {
                    var (type, ranks) = parts;
                    foreach ( var _ in ranks )
                    {
                        type = type.MakeArrayType();
                    }

                    return type;
                } )
                .And(
                    OneOf(
                            objectConstructor,
                            arrayConstructor
                        )
                        .ElseError( "Invalid new expression: expected '(' for object or '[' for array." )
                )
                .Then<Expression>( static parts =>
                {
                    var (type, (constructorType, arguments, initial)) = parts;

                    switch ( constructorType )
                    {
                        case ConstructorType.ArrayBounds:
                            if ( arguments == null || arguments.Count == 0 )
                            {
                                throw new InvalidOperationException(
                                    "Array bounds initializer requires at least one argument." );
                            }

                            return NewArrayBounds( type, arguments );

                        case ConstructorType.ArrayInit:

                            if ( initial.Count == 0 )
                            {
                                var emptyElemType = type.IsArray ? type.GetElementType()! : type;
                                return NewArrayInit( emptyElemType, initial );
                            }

                            var inferredType = initial[0].Type;
                            var explicitType = type.IsArray ? type.GetElementType()! : type;

                            if ( inferredType.IsArray && !explicitType.IsArray )
                            {
                                return NewArrayInit( inferredType, initial );
                            }

                            if ( explicitType.IsAssignableFrom( inferredType ) )
                            {
                                return NewArrayInit( explicitType, initial );
                            }

                            return NewArrayInit( inferredType, initial );

                        case ConstructorType.Object:
                            var constructor =
                                type.GetConstructor( arguments?.Select( arg => arg.Type ).ToArray() ?? [] );

                            // A struct needs no constructor of its own to be created empty
                            if ( constructor == null && type.IsValueType && (arguments == null || arguments.Count == 0) )
                                return New( type );

                            if ( constructor == null )
                            {
                                throw new InvalidOperationException(
                                    $"No matching constructor found for type {type.Name}." );
                            }

                            return New( constructor, arguments );

                        case ConstructorType.ListInit:
                            var listCtor = type.GetConstructor( arguments?.Select( arg => arg.Type ).ToArray() ?? [] );

                            if ( listCtor == null )
                            {
                                throw new InvalidOperationException(
                                    $"No matching constructor found for type {type.Name}." );
                            }

                            return ListInit( New( listCtor, arguments ), initial );

                        default:
                            throw new InvalidOperationException( $"Unsupported constructor type: {constructorType}." );
                    }
                } )
        );
    }

    private enum ConstructorType
    {
        Object,
        ListInit,
        ArrayBounds,
        ArrayInit,
    }
}
