using System.Linq.Expressions;
using System.Reflection;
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

                test = ImplicitConversion.ConvertOrKeep( test, typeof( bool ) );

                if ( falseExprs == null )
                    return Condition( test, trueExprs, Default( trueExprs.Type ), trueExprs.Type );

                // Branches with no common type are statements, and give no value
                return ImplicitConversion.TryUnify( ref trueExprs, ref falseExprs )
                    ? Condition( test, trueExprs, falseExprs, trueExprs.Type )
                    : Condition( test, trueExprs, falseExprs, typeof( void ) );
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

    // do { ... } while ( test ). It is a loop that tests at the end.

    private static KeywordParserPair<Expression> DoParser( Parser<Expression> expression, Deferred<Expression> statement )
    {
        var body = Bounded(
            static ctx => ctx.EnterScope( FrameType.Statement, Label( typeof( void ), "Break" ), Label( typeof( void ), "Continue" ) ),
            statement.ElseInvalidStatement().Then( static ( ctx, body ) =>
            {
                var frame = ctx.Scope().Frame;
                return (Body: ctx.WithInterruptCheck( body ), frame.BreakLabel, frame.ContinueLabel);
            } ),
            static ctx => ctx.ExitScope()
        );

        return new( "do",
            body
            .AndSkip( Terms.Text( "while" ).ElseError( "Invalid do: expected 'while'." ) )
            .And(
                Between( OpenParen, expression, CloseParen )
                    .ElseError( "Invalid do: expected a condition in parentheses." )
            )
            .Then<Expression>( static parts =>
            {
                var ((body, breakLabel, continueLabel), test) = parts;
                return DoWhile( body, test, breakLabel, continueLabel );
            } )
            .Named( "do" )
        );
    }

    // continue goes to the test, not past it. ToXS() looks for this shape.
    private static LoopExpression DoWhile( Expression body, Expression test, LabelTarget breakLabel, LabelTarget continueLabel ) =>
        Loop(
            Block(
                body,
                Label( continueLabel ),
                IfThen( Not( test ), Break( breakLabel ) )
            ),
            breakLabel
        );

    /// <summary>
    /// The name of the label that a break in a switch goes to. ToXS() writes the break, not the label.
    /// </summary>
    internal const string SwitchBreakName = "SwitchBreak";

    private static KeywordParserPair<Expression> SwitchParser( Parser<Expression> expression, Deferred<Expression> statement )
    {
        return new( "switch",
            Bounded(
                static ctx =>
                {
                    // break leaves the switch, and continue goes on with the loop around it
                    var continueLabel = ctx.Scope().Frame.ResolveContinueLabel();
                    ctx.EnterScope( FrameType.Statement, Label( typeof( void ), SwitchBreakName ), continueLabel );
                },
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
                .Then( static ( ctx, parts ) =>
                {
                    var (switchValue, (cases, defaultBody)) = parts;
                    return CreateSwitch( ctx, switchValue, cases, defaultBody );
                } ),
                static ctx => ctx.ExitScope()
            )
            .Named( "switch" )
        );

        static Parser<(Expression Test, Expression Body)> Case( Parser<Expression> expression, Deferred<Expression> statement )
        {
            return Terms.Text( "case" )
                .SkipAnd( expression.ElseInvalidExpression() )
                .AndSkip( Colon )
                .And(
                    ZeroOrMany( BreakOn( EndCase(), statement ) )
                )
                .Then( static ( ctx, parts ) =>
                {
                    var (test, statements) = parts;
                    return (test, statements.Count == 0 ? null : CaseBody( ctx, statements ));
                } )
                .Named( "case" );
        }

        static Parser<Expression> Default( Deferred<Expression> statement )
        {
            return Terms.Text( "default" )
                .SkipAnd( Colon )
                .SkipAnd( ZeroOrMany( statement ) )
                .Then( CaseBody )
                .Named( "default case" );
        }

        static Parser<string> EndCase()
        {
            return Terms.Text( "case" ).Or( Terms.Text( "default" ) ).Or( Terms.Text( "}" ) );
        }

        static Expression CaseBody( ParseContext ctx, IReadOnlyList<Expression> statements )
        {
            // A case ends at its last statement, so a break there has nothing left to do

            var frame = ctx.Scope().Frame;

            if ( statements.Count == 0 || statements[^1] is not GotoExpression { Kind: GotoExpressionKind.Break } last || last.Target != frame.BreakLabel )
                return ConvertToSingleExpression( ctx, statements );

            frame.BreakCount--;

            var body = ConvertToSingleExpression( ctx, [.. statements.SkipLast( 1 )] );
            return body.Type == typeof( void ) ? body : Block( typeof( void ), body );
        }

        static Expression CreateSwitch( ParseContext ctx, Expression value, IReadOnlyList<(Expression Test, Expression Body)> parts, Expression defaultBody )
        {
            var cases = new List<SwitchCase>();
            var tests = new List<Expression>();

            // "case 1: case 2: ..." is one case with two values

            foreach ( var (test, body) in parts )
            {
                tests.Add( ImplicitConversion.ConvertOrKeep( test, value.Type ) );

                if ( body == null )
                    continue;

                cases.Add( SwitchCase( body, tests ) );
                tests.Clear();
            }

            // The last values can share the default, which is where they go without a case

            if ( tests.Count > 0 && defaultBody == null )
                cases.Add( SwitchCase( Empty(), tests ) );

            if ( cases.Count == 0 )
                return Switch( value, defaultBody, [.. cases] );

            // The switch has a value when every way through it gives one of the same type

            var type = cases[0].Body.Type;
            var hasValue = defaultBody?.Type == type && cases.TrueForAll( item => item.Body.Type == type );
            var result = Switch( hasValue ? type : typeof( void ), value, defaultBody, null, cases );

            var frame = ctx.Scope().Frame;

            return frame.BreakCount == 0
                ? result
                : Block( typeof( void ), result, Label( frame.BreakLabel ) );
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
                                TypeRuntime().ElseError( "Unknown type." ).And( OneOrDefault( Terms.Identifier() ) ),
                                CloseParen
                            )
                            .Then( static ( ctx, parts ) =>
                            {
                                var (scope, _) = ctx;
                                var (type, variableName) = parts;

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
        var closeBraceWithError = Terms.Char( '}' ).ElseError( "Expected closing brace '}' for initializer." );

        var single = expression.Then( static value => new Initializer( null, null, [value] ) );

        var initializers =
            Terms.Char( '{' )
                .SkipAnd(
                    Separated(
                        Terms.Char( ',' ),
                        OneOf(
                            // Name = value
                            Terms.Identifier()
                                .AndSkip( Terms.Char( '=' ).AndSkip( Not( Literals.Char( '=' ) ) ) )
                                .And( expression )
                                .Then( static parts => new Initializer( parts.Item1.ToString(), null, [parts.Item2] ) ),

                            // [key] = value
                            Between( Terms.Char( '[' ), Separated( Terms.Char( ',' ), expression ), Terms.Char( ']' ) )
                                .AndSkip( Terms.Char( '=' ) )
                                .And( expression )
                                .Then( static parts => new Initializer( null, parts.Item1, [parts.Item2] ) ),

                            // { key, value }
                            Between( Terms.Char( '{' ), Separated( Terms.Char( ',' ), expression ), Terms.Char( '}' ) )
                                .Then( static values => new Initializer( null, null, values ) ),

                            single
                        ),
                        0,
                        int.MaxValue
                    )
                )
                .AndSkip( OneOrDefault( Terms.Char( ',' ) ) )
                .AndSkip( closeBraceWithError );

        var objectConstructor =
            Terms.Char( '(' )
                .SkipAnd( ArgsParser( expression ) )
                .AndSkip( closeParenWithError )
                .And( OneOrDefault( initializers ) )
                .Then( static parts => (IsArray: false, Ranks: 0, Arguments: parts.Item1 ?? [], Initial: parts.Item2) );

        // new List<int> { 1, 2 }
        var initializedObject = initializers
            .Then( static initial => (IsArray: false, Ranks: 0, Arguments: (IReadOnlyList<Expression>) [], Initial: initial) );

        var rankSpecifier =
            Terms.Char( '[' ).SkipAnd( Terms.Char( ']' ) );

        var arrayConstructor =
            Terms.Char( '[' )
                .SkipAnd( Separated( Terms.Char( ',' ), expression, 0, int.MaxValue ) )
                .AndSkip( closeBracketWithError )
                .And( ZeroOrMany( rankSpecifier ) )
                .And( OneOrDefault( initializers ) )
                .Then( static parts => (IsArray: true, Ranks: parts.Item2.Count, Arguments: parts.Item1 ?? [], Initial: parts.Item3) );

        // new[] { 1, 2 }
        var inferredArray = rankSpecifier
            .SkipAnd( ArrayElementsParser( expression ).ElseError( "An array with no type needs its elements." ) )
            .Then( static elements => NewArray( elements ) );

        var typedObject = TypeRuntime( TypeSuffix.New )
            .And(
                OneOf(
                        objectConstructor,
                        arrayConstructor,
                        initializedObject
                    )
                    .ElseError( "Invalid new expression: expected '(' for object or '[' for array." )
            )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (type, (isArray, ranks, arguments, initial)) = parts;
                var (_, resolver) = ctx;

                if ( !isArray )
                    return NewObject( resolver, type, arguments, initial );

                // The first brackets are the array itself, and the rest are what it holds
                for ( var i = 0; i < ranks; i++ )
                    type = type.MakeArrayType();

                if ( initial != null )
                    return NewInitializedArray( type, initial );

                if ( arguments.Count == 0 )
                {
                    throw new InvalidOperationException(
                        "Array bounds initializer requires at least one argument." );
                }

                return NewArrayBounds( type, arguments.Select( bound => ImplicitConversion.ConvertOrKeep( bound, typeof( int ) ) ) );
            } );

        return new( "new", OneOf( inferredArray, typedObject ) );
    }

    // What an initializer gives a member, a key, or the Add method
    private sealed record Initializer( string Member, IReadOnlyList<Expression> Keys, IReadOnlyList<Expression> Values );

    private static Expression NewInitializedArray( Type elementType, IReadOnlyList<Initializer> initial )
    {
        if ( initial.Any( item => item.Member != null || item.Keys != null || item.Values.Count != 1 ) )
            throw new InvalidOperationException( "An array initializer takes only values." );

        var elements = initial.Select( item => item.Values[0] ).ToArray();

        if ( elements.All( element => ImplicitConversion.TryConvert( element, elementType, out _ ) ) )
            return NewArray( elementType, elements );

        return NewArrayInit( elements[0].Type, elements );
    }

    private static Expression NewObject( TypeResolver resolver, Type type, IReadOnlyList<Expression> arguments, IReadOnlyList<Initializer> initial )
    {
        var constructor = TypeResolver.ResolveConstructor( type, arguments );

        // A struct needs no constructor of its own to be created empty
        if ( constructor == null && !(type.IsValueType && arguments.Count == 0) )
            throw new InvalidOperationException( $"No matching constructor found for type {type.Name}." );

        var create = constructor == null
            ? New( type )
            : New( constructor, TypeResolver.ConvertArguments( constructor, arguments ) );

        if ( initial == null || initial.Count == 0 )
            return create;

        if ( initial.All( item => item.Member != null ) )
        {
            return MemberInit( create, initial.Select( item =>
            {
                var member = resolver.ResolveMember( type, item.Member )
                    ?? throw new InvalidOperationException( $"Member '{item.Member}' not found on type '{type}'." );

                var memberType = member is FieldInfo field ? field.FieldType : ((PropertyInfo) member).PropertyType;

                return Bind( member, ImplicitConversion.ConvertOrKeep( item.Values[0], memberType ) );
            } ) );
        }

        if ( initial.All( item => item.Member == null && item.Keys == null ) )
        {
            return ListInit( create, initial.Select( item =>
            {
                var add = resolver.ResolveMethod( type, "Add", null, item.Values );

                if ( add == null || add.IsStatic )
                    throw new InvalidOperationException( $"Type '{type}' has no Add method that takes the values of its initializer." );

                return ElementInit( add, TypeResolver.ConvertArguments( add, item.Values ) );
            } ) );
        }

        // An expression tree has no node for a key, so the assignments are written out

        var created = Variable( type );
        var body = new List<Expression> { Assign( created, create ) };

        foreach ( var item in initial )
        {
            var target = item switch
            {
                { Member: { } member } => resolver.RewriteMemberExpression( created, member, null, null ),
                { Keys: { } keys } => resolver.RewriteIndexerExpression( created, keys ),
                _ => throw new InvalidOperationException( "An initializer cannot mix keys and values." )
            };

            body.Add( AssignValue( target, item.Values[0] ) );
        }

        body.Add( created );

        return Block( [created], body );
    }
}
