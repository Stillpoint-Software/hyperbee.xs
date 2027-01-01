using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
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
                    throw ErrorAt( ctx, "break", "Invalid use of 'break' outside of a loop or switch." );

                frame.AddBreak( KeywordOffset( ctx, "break" ) );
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
                    throw ErrorAt( ctx, "continue", "Invalid use of 'continue' outside of a loop." );

                frame.AddBreak( KeywordOffset( ctx, "continue" ) );
                return Continue( continueLabel );
            } )
            .AndSkip( Terminator )
        );
    }

    // An error at a keyword that was just read
    private static SyntaxException ErrorAt( ParseContext context, string keyword, string message ) =>
        new( message, context.Scanner.Cursor, KeywordOffset( context, keyword ) );

    private static int KeywordOffset( ParseContext context, string keyword ) =>
        XsContextExtensions.FindWord( context.Scanner.Cursor, keyword, context.Scanner.Cursor.Offset );

    private static KeywordParserPair<Expression> GotoParser()
    {
        return new( "goto",
            Terms.Identifier()
            .Then<Expression>( static ( ctx, labelName ) =>
            {
                var (_, _, frame) = ctx;
                var name = labelName.ToString();

                var jump = Goto( frame.GetOrCreateLabel( name ) );
                frame.AddGoto( name, labelName.Offset, jump );
                (ctx as XsContext)?.Names?.Use( labelName.Offset, name, jump.Target, ScriptNameKind.Label );

                return ctx.WithInterruptCheck( jump );
            } )
            .AndSkip( Terminator )
        );
    }

    private static Parser<Expression> LabelParser()
    {
        return Terms.Identifier()
            .When( static ( _, name ) => MissingNameParser.CanBeLabel( name.ToString() ) )
            .AndSkip( Terms.Char( ':' ) )
            .AndSkip( Literals.WhiteSpace( includeNewLines: true ) )
            .Then<Expression>( static ( ctx, labelName ) =>
            {
                var (_, _, frame) = ctx;

                var name = labelName.ToString();

                if ( !frame.TryAddLabel( name, labelName.Offset ) )
                    throw new SyntaxException( $"The label '{name}' is already declared.", ctx.Scanner.Cursor, labelName.Offset );

                var label = frame.GetOrCreateLabel( name );

                if ( ctx is XsContext xsContext )
                {
                    xsContext.Labels.Add( label );
                    xsContext.Names?.Declare( labelName.Offset, name, label, ScriptNameKind.Label );
                }

                return Label( label );
            }
        );
    }

    // Nothing else reads a statement that starts with a name, so it is a mistake

    private static Parser<Expression> MistakeParser( XsConfig config ) =>
        Terms.Identifier().Then<Expression>( ( ctx, _ ) => throw FindStatementMistake( ctx, config ) );

    private static SyntaxException FindStatementMistake( ParseContext context, XsConfig config )
    {
        if ( context.FindMissing() is { } missing )
            return missing;

        var cursor = context.Scanner.Cursor;
        var text = cursor.Buffer;
        var end = cursor.Offset;

        var start = end;

        while ( start > 0 && Character.IsIdentifierPart( text[start - 1] ) )
            start--;

        var word = text[start..end];

        if ( !MissingNameParser.IsKeyword( config, word ) )
            return new SyntaxException( "Invalid syntax: expected ':'.", cursor );

        var form = word switch
        {
            "for" => "for ( start; condition; step ) ...",
            "foreach" => "foreach ( var item in items ) ...",
            "while" => "while ( condition ) ...",
            "using" => "using ( var name = value ) ...",
            "switch" => "switch ( value ) { case ...: ... }",
            "loop" => "loop { ... }",
            "async" => "async { ... }",
            "enumerable" => "enumerable { ... }",
            "goto" => "goto label;",
            "var" => "var name = value;",
            "typeof" => "typeof( Type )",
            "nameof" => "nameof( name )",
            "sizeof" => "sizeof( Type )",
            "lock" => "lock ( value ) ...",
            "checked" => "checked( value ) or checked { ... }",
            "unchecked" => "unchecked( value ) or unchecked { ... }",
            _ => null
        };

        return new SyntaxException( form == null ? $"Invalid syntax after '{word}'." : $"Invalid syntax: expected '{form}'.", cursor );
    }

    private static KeywordParserPair<Expression> ReturnParser( Parser<Expression> expression )
    {
        return new( "return",
            Always().Then( static ( ctx, _ ) => KeywordOffset( ctx, "return" ) )
            .And( OneOrDefault( Located( expression ) ) )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (offset, (returnValue, valueOffset)) = parts;
                var (_, _, frame) = ctx;

                if ( frame.InMethod().Any( outer => outer.IsEnumerable ) )
                    throw new SyntaxException( "An enumerable block gives its items with 'yield' and ends with 'break', so it can't have a 'return'." );

                if ( frame.Method.Function is { } function )
                    returnValue = ReturnFrom( function, returnValue, ctx, offset, valueOffset );

                var jump = (GotoExpression) frame.AddReturn( offset, returnValue );
                TupleNames.AddReturn( jump.Target, returnValue );

                return jump;
            } )
            .Then( static ( ctx, jump ) =>
            {
                // In "return if ( a ) 1; else 2;" the last branch has read the ';' already

                var cursor = ctx.Scanner.Cursor;

                if ( BodyParser.LastChar( cursor.Buffer, 0, cursor.Offset ) != ';' && !TryReadChar( ctx, ';' ) )
                    throw ctx.FindMistake( InvalidTerminationMessage );

                return jump;
            } )
        );
    }

    private static Expression ReturnFrom( LocalFunction function, Expression value, ParseContext context, int offset, int valueOffset )
    {
        if ( function.ReturnType != typeof( void ) )
        {
            return value == null
                ? throw context.FindMissing() ?? new SyntaxException( $"This 'return' needs a value, because the function '{function.Name}' gives a '{function.ReturnType}'.", context.Scanner.Cursor, offset )
                : ConvertResult( function, value, context, valueOffset );
        }

        return value == null
            ? null
            : throw new SyntaxException( $"This 'return' can't have a value, because the function '{function.Name}' is 'void'.", context.Scanner.Cursor, offset );
    }

    private static KeywordParserPair<Expression> ThrowParser( Parser<Expression> expression )
    {
        return new( "throw",
            OneOrDefault( Located( Value( expression ) ) )
            .Then<Expression>( static ( ctx, located ) =>
            {
                var (exception, offset) = located;

                if ( exception != null )
                    return Throw( ThrowIfNoException( ctx, exception, offset ) );

                if ( !ctx.StartsWith( ";" ) )
                    throw ctx.FindMistake( InvalidExpressionMessage );

                if ( !ctx.Scope().Frame.InMethod().Any( frame => frame.IsCatch ) )
                    throw ErrorAt( ctx, "throw", "'throw;' needs a catch around it." );

                return Rethrow();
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
                Statements( statement ),
                CloseBrace
            )
            .Then( ConvertToSingleExpression ),
            static ctx =>
            {
                ctx.ExitScope();
            }
        ).Named( "block" ).WithBody();
    }

    // A keyword that goes on with a statement, and is not the start of a name such as "elsewhere"
    private static Parser<string> Word( string word ) =>
        Terms.Text( word ).When( static ( ctx, _ ) => !Character.IsIdentifierPart( ctx.Scanner.Cursor.Current ) );

    private static KeywordParserPair<Expression> ConditionalParser( Parser<Expression> expression, Deferred<Expression> statement )
    {
        return new( "if",
            Between(
                OpenParen,
                Condition( expression.ElseInvalidExpression() ),
                CloseParen
            )
            .And( statement )
            .And(
                OneOrDefault(
                    Word( "else" )
                    .SkipAnd( statement.ElseInvalidStatement() )
                )
            )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (test, trueExprs, falseExprs) = parts;

                if ( falseExprs == null )
                    return Condition( test, trueExprs, Default( trueExprs.Type ), trueExprs.Type );

                Expression[] branches = [trueExprs, falseExprs];
                ImplicitConversion.GiveReturnsAType( branches );
                ImplicitConversion.GiveThrowsAType( branches );
                (trueExprs, falseExprs) = (branches[0], branches[1]);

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
                Terms.Char( '(' ),
                typeConstant.ElseInvalidType(),
                CloseParen
            )
            .Then<Expression>( static ( ctx, typeConstant ) =>
            {
                if ( typeConstant is not ConstantExpression constant || constant.Value is not Type type )
                    throw new SyntaxException( "Unable to create default type.", ctx.Scanner.Cursor );

                return TupleNames.Set( Default( type ), TupleNames.Of( constant ) );
            } )
            .Or( Always().When( static ( ctx, _ ) => !TryPeekChar( ctx, '(' ) ).Then<Expression>( static _ => new UntypedDefaultExpression() ) )
            .Named( "default" )
        );
    }

    private static KeywordParserPair<Expression> DeclarationParser( Parser<Expression> expression )
    {
        return new( "var",
            TupleDeclarationParser( expression ).Or(
            Terms.Identifier()
            .When( static ( ctx, name ) =>
            {
                ctx.ThrowIfAfterOperator( XsContextExtensions.FindWord( ctx.Scanner.Cursor, "var", name.Offset ) );
                return true;
            } )
            .AndSkip( Assignment )
            .When( static ( ctx, _ ) => StartsItems( ctx )
                ? throw new SyntaxException( "'var' needs a list in brackets, as in 'var a = [1, 2];'.", ctx.Scanner.Cursor )
                : true )
            .And( expression.ElseInvalidExpression() )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (ident, right) = parts;

                TargetTypedExpression.ThrowIfNoTarget( right );

                var left = ident.ToString()!;

                if ( right.Type == typeof( void ) )
                    throw new SyntaxException( $"The value for '{left}' has no value.", ctx.Scanner.Cursor );

                var variable = TupleNames.Variable( right, left );

                ctx.ThrowIfDeclared( left, ident.Offset + left.Length );
                ctx.Scope().AddFromExpression( left, variable );
                ctx.AddDeclaration( left, variable, ident.Offset + left.Length );

                ScriptLambda.SetName( right, left );
                return Assign( variable, right );
            } )
            .RequireTermination( require: true )
            .Named( "declaration" ) )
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

        // Each pass has new variables for those of the condition

        var condition = Bounded(
            static ctx => ctx.EnterScope( FrameType.Block ),
            Condition( expression ).Then( static ( ctx, test ) => (Test: test, Variables: ctx.Scope().TakeVariables()) ),
            static ctx => ctx.ExitScope()
        );

        return new( "do",
            body
            .AndSkip( Word( "while" ).ElseError( "Invalid do: expected 'while'." ) )
            .And(
                Between( OpenParen, condition, CloseParen )
                    .ElseError( "Invalid do: expected a condition in parentheses." )
            )
            .Then<Expression>( static parts =>
            {
                var ((body, breakLabel, continueLabel), (test, variables)) = parts;
                return DoWhile( body, variables, test, breakLabel, continueLabel );
            } )
            .Named( "do" )
        );
    }

    // continue goes to the test, not past it. ToXS() looks for this shape.
    private static LoopExpression DoWhile( Expression body, IReadOnlyList<ParameterExpression> variables, Expression test, LabelTarget breakLabel, LabelTarget continueLabel )
    {
        Expression exit = IfThen( Not( test ), Break( breakLabel ) );

        return Loop(
            Block(
                body,
                Label( continueLabel ),
                variables.Count == 0 ? exit : Block( variables, exit )
            ),
            breakLabel
        );
    }

    /// <summary>
    /// Finds the parts of a loop that <see cref="DoWhile"/> made.
    /// </summary>
    internal static bool IsDoWhile( LoopExpression node, out Expression body, out Expression test )
    {
        (body, test) = (null, null);

        if ( node.ContinueLabel != null || node.Body is not BlockExpression { Variables.Count: 0, Expressions: [var statement, LabelExpression, var last] } )
            return false;

        if ( last is BlockExpression { Variables.Count: > 0, Expressions: [var only] } )
            last = only;

        if ( last is not ConditionalExpression { Test: UnaryExpression { NodeType: ExpressionType.Not } not, IfTrue: GotoExpression { Kind: GotoExpressionKind.Break } exit } || exit.Target != node.BreakLabel )
            return false;

        (body, test) = (statement, not.Operand);
        return true;
    }

    internal static IReadOnlyCollection<ParameterExpression> VariablesOfTest( LoopExpression node ) =>
        node.Body is BlockExpression { Expressions: [_, _, BlockExpression last] } ? last.Variables : [];

    /// <summary>
    /// The name of the label that a break in a switch goes to. ToXS() writes the break, not the label.
    /// </summary>
    internal const string SwitchBreakName = "SwitchBreak";

    private static KeywordParserPair<Expression> SwitchParser( Parser<Expression> expression, Deferred<Expression> statement, PatternReader patterns )
    {
        // The parentheses of a tuple can be those of the switch: switch ( a, b ) { ... }

        return new( "switch",
            new TupleParser( expression ).Or(
                Between(
                    OpenParen,
                    expression,
                    CloseParen
                )
            )
            .Then( static ( ctx, value ) =>
            {
                ThrowIfNoValue( value, "switch", ctx );

                // break leaves the switch, and continue goes on with the loop around it
                var continueLabel = ctx.Scope().Frame.ResolveContinueLabel();
                ctx.EnterScope( FrameType.Statement, Label( typeof( void ), SwitchBreakName ), continueLabel );
                ctx.Scope().Frame.SwitchValue = value as ParameterExpression ?? TupleNames.Variable( value );

                return value;
            } )
            .And(
                Between(
                    OpenBrace,
                    ZeroOrMany( Case( expression, statement, patterns ) )
                        .And( OneOrDefault( Default( statement ) ) ),
                    Always().Then( static ( ctx, _ ) =>
                    {
                        ctx.SkipWhiteSpace();

                        if ( IsWord( ctx, "case" ) || IsWord( ctx, "default" ) )
                            throw new SyntaxException( "A switch can have one 'default', and it has to be the last part.", ctx.Scanner.Cursor );

                        return true;
                    } ).SkipAnd( CloseBrace )
                )
            )
            .Then( static ( ctx, parts ) =>
            {
                var (switchValue, (cases, defaultBody)) = parts;

                try
                {
                    return CreateSwitch( ctx, switchValue, cases, defaultBody );
                }
                finally
                {
                    ctx.ExitScope();
                }
            } )
            .Named( "switch" )
        );

        static Parser<Section> Case( Parser<Expression> expression, Deferred<Expression> statement, PatternReader patterns )
        {
            return Located( Word( "case" ) )
                .And( new CaseLabelParser( expression, patterns ) )
                .AndSkip( Colon )
                .And(
                    Statements( BreakOn( EndCase(), statement ) )
                )
                .Then( static ( ctx, parts ) =>
                {
                    var ((_, offset), read, statements) = parts;
                    var label = read with { KeywordOffset = offset };
                    var body = statements.Count == 0 ? null : CaseBody( ctx, statements );

                    if ( label.Variables == null )
                        return new Section( label, body );

                    ctx.ExitScope();
                    ctx.ExitScope();

                    return new Section( label, body );
                } )
                .Named( "case" );
        }

        static Parser<Expression> Default( Deferred<Expression> statement )
        {
            return Located( Word( "default" ) )
                .Then( static ( ctx, located ) =>
                {
                    SwitchFrame( ctx ).DefaultOffset = located.Offset;
                    return true;
                } )
                .SkipAnd( Colon )
                .SkipAnd( Statements( BreakOn( EndCase(), statement ) ) )
                .Then( CaseBody )
                .Named( "default case" );
        }

        // "default( int )" is a value, and not the end

        static Parser<bool> EndCase() =>
            Always().When( static ( ctx, _ ) => IsWord( ctx, "case" ) || IsWord( ctx, "default" ) && !StartsWithCall( ctx ) ).Then( true );

        static bool IsWord( ParseContext ctx, string expected ) => TryPeekWord( ctx, out var word ) && word == expected;

        static bool StartsWithCall( ParseContext ctx )
        {
            var cursor = ctx.Scanner.Cursor;
            var start = cursor.Position;

            var isCall = TryReadWord( ctx, "default" ) && TryReadChar( ctx, '(' );

            cursor.ResetPosition( start );
            return isCall;
        }

        static Frame SwitchFrame( ParseContext ctx )
        {
            var frame = ctx.Scope().Frame;

            while ( frame.SwitchValue == null )
                frame = frame.Parent;

            return frame;
        }

        static Expression CaseBody( ParseContext ctx, IReadOnlyList<Expression> statements )
        {
            // A case ends at its last statement, so a break there has nothing left to do

            var frame = SwitchFrame( ctx );

            // The functions of a case belong to it, and can also stand below its "break"

            FunctionDeclaration[] functions = [.. statements.OfType<FunctionDeclaration>()];

            if ( functions.Length > 0 )
                statements = [.. functions, .. statements.Where( statement => statement is not FunctionDeclaration )];

            var body = Create();

            foreach ( var function in functions )
                ctx.Scope().Variables.Remove( function.Name );

            return body;

            Expression Create()
            {
                if ( statements.Count == 0 || XsParsersHelper.WithoutStop( statements[^1] ) is not GotoExpression { Kind: GotoExpressionKind.Break } last || last.Target != frame.BreakLabel )
                    return ConvertToSingleExpression( ctx, statements );

                frame.BreakCount--;

                var result = ConvertToSingleExpression( ctx, [.. statements.SkipLast( 1 )], skipped: 1, XsParsersHelper.StopOf( statements[^1] ) );
                return result.Type == typeof( void ) ? result : Block( typeof( void ), result );
            }
        }

        static Expression CreateSwitch( ParseContext ctx, Expression value, IReadOnlyList<Section> parts, Expression defaultBody )
        {
            var takesAll = ThrowIfNeverRuns( ctx, value.Type, [.. parts.Select( part => part.Label.Reach )] );

            if ( takesAll && defaultBody != null && ctx is XsContext { Warnings: { } warnings } )
                warnings.Add( ctx.Scope().Frame.DefaultOffset, "This default never runs, because the cases before it take every value." );

            if ( defaultBody != null )
            {
                Expression[] bodies = [defaultBody, .. parts.Select( part => part.Body ).OfType<Expression>()];
                ImplicitConversion.GiveReturnsAType( bodies );
                ImplicitConversion.GiveThrowsAType( bodies );

                var next = 1;
                defaultBody = bodies[0];
                parts = [.. parts.Select( part => part.Body == null ? part : part with { Body = bodies[next++] } )];
            }

            if ( parts.Any( part => part.Label.IsPattern ) )
                return CreatePatternSwitch( ctx, value, parts, defaultBody );

            var cases = new List<SwitchCase>();
            var tests = new List<Expression>();

            // "case 1: case 2: ..." is one case with two values

            foreach ( var (label, body) in parts )
            {
                var test = ImplicitConversion.ConvertOrKeep( label.Test, value.Type );

                try
                {
                    Equal( value, test );
                }
                catch ( InvalidOperationException ) when ( CanCompareWithEquals( ExpressionType.Equal, value, test ) )
                {
                    return CreatePatternSwitch( ctx, value, parts, defaultBody );
                }
                catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
                {
                    throw new SyntaxException( $"A '{value.Type}' can't be compared with a '{test.Type}'.", ctx.Scanner.Cursor, label.Offset, exception );
                }

                tests.Add( test );

                if ( body == null )
                    continue;

                cases.Add( SwitchCase( body, tests ) );
                tests.Clear();
            }

            // The last values can share the default, which is where they go without a case

            if ( tests.Count > 0 && defaultBody == null )
                cases.Add( SwitchCase( Empty(), tests ) );

            if ( cases.Count == 0 )
                return WithBreakLabel( ctx, Switch( value, defaultBody, [.. cases] ) );

            // The switch has a value when every way through it gives one of the same type

            var type = cases[0].Body.Type;
            var hasValue = defaultBody?.Type == type && cases.TrueForAll( item => item.Body.Type == type );
            var result = Switch( hasValue ? type : typeof( void ), value, defaultBody, null, cases );

            return WithBreakLabel( ctx, result );
        }

        static Expression WithBreakLabel( ParseContext ctx, Expression result )
        {
            var frame = ctx.Scope().Frame;

            return frame.BreakCount == 0
                ? result
                : Block( typeof( void ), result, Label( frame.BreakLabel ) );
        }

        // A switch with a pattern tests its cases one after the other

        static Expression CreatePatternSwitch( ParseContext ctx, Expression value, IReadOnlyList<Section> parts, Expression defaultBody )
        {
            var held = (ParameterExpression) ctx.Scope().Frame.SwitchValue;
            var bodies = parts.Where( part => part.Body != null ).Select( part => part.Body ).ToArray();
            var type = defaultBody?.Type;

            if ( type == null || !Array.TrueForAll( bodies, body => body.Type == type ) )
                type = typeof( void );

            var result = defaultBody ?? Empty();
            var next = result; // what the empty cases before share

            for ( var i = parts.Count - 1; i >= 0; i-- )
            {
                var (label, body) = parts[i];

                next = body ?? next;

                var test = Test( label );

                while ( body != null && i > 0 && parts[i - 1].Body == null )
                {
                    if ( label.Variables is { Count: > 0 } || parts[i - 1].Label.Variables is { Count: > 0 } )
                        throw new SyntaxException( "A case that shares its body can't declare a variable.", ctx.Scanner.Cursor );

                    test = Expression.OrElse( Test( parts[--i].Label ), test );
                }

                result = Condition( test, next, result, type );

                if ( label.Variables is { Count: > 0 } )
                    result = Block( type, label.Variables, result );
            }

            if ( held != value )
                result = Block( type, [held], Assign( held, value ), result );

            return WithBreakLabel( ctx, result );

            Expression Test( CaseLabel label ) => label.IsPattern ? label.Test
                : ImplicitConversion.IsNull( label.Test ) ? new NullPattern { Offset = label.Offset }.Build( ctx, held ).Test
                : Operate( ExpressionType.Equal, held, ImplicitConversion.ConvertOrKeep( label.Test, held.Type ) );
        }
    }

    // The test of a case. A constant is the value to compare with, and a pattern is a condition.

    private sealed record CaseLabel( Expression Test, bool IsPattern, IReadOnlyList<ParameterExpression> Variables, Pattern Pattern, bool HasGuard )
    {
        public int Offset { get; init; }
        public int KeywordOffset { get; init; }
        public Reach Reach => new( Pattern, HasGuard, KeywordOffset );
    }

    private sealed record Section( CaseLabel Label, Expression Body );

    private sealed class CaseLabelParser( Parser<Expression> expression, PatternReader patterns ) : Parser<CaseLabel>
    {
        public override bool Parse( ParseContext context, ref ParseResult<CaseLabel> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            var offset = start.Offset;
            SourceText.SkipSpace( cursor.Buffer, ref offset );

            result.Set( start.Offset, cursor.Offset, Read( context ) with { Offset = offset } );

            context.ExitParser( this );
            return true;
        }

        private CaseLabel Read( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;
            var input = context.Scope().Frame.SwitchValue;

            var pattern = patterns.Read( context );
            var hasGuard = TryPeekWord( context, out var word ) && word == "when";

            // A case also takes any other value, which C# does not

            var isConstant = pattern is NullPattern || pattern is ConstantPattern { Value: var constant } && IsConstant( constant );
            var isBoxed = input.Type == typeof( object ) || input.Type.IsInterface;

            // Nothing equals NaN, so only a pattern can match it

            var isNaN = pattern is ConstantPattern { Value: var number } && IsNaNConstant( number );

            if ( !hasGuard && !isNaN && !(isConstant && isBoxed) && pattern is ConstantPattern or NullPattern or TypePattern { IsPlain: true } && (pattern is not TypePattern || input.Type == typeof( Type )) )
            {
                // "case string:" is the type itself when the switch is on a type

                if ( pattern is TypePattern { Type: { } type } )
                {
                    var constantType = Constant( type, typeof( Type ) );
                    return new CaseLabel( constantType, IsPattern: false, Variables: null, new ConstantPattern( constantType ), HasGuard: false );
                }

                cursor.ResetPosition( start );

                var value = new ParseResult<Expression>();

                if ( !expression.Parse( context, ref value ) )
                    throw new SyntaxException( "Invalid expression.", cursor );

                return new CaseLabel( value.Value, IsPattern: false, Variables: null, pattern, HasGuard: false );
            }

            // The body has a scope inside the one of the pattern, so that it does not declare the
            // variables of the pattern again

            context.EnterScope( FrameType.Block );

            var test = pattern.Build( context, input ).Test;

            if ( TryReadWord( context, "when" ) )
                test = Both( test, ReadGuard( context, expression ) );

            var variables = context.Scope().TakeVariables();
            context.EnterScope( FrameType.Block );

            return new CaseLabel( test, IsPattern: true, variables, pattern, hasGuard );
        }
    }

    private static KeywordParserPair<Expression> TryCatchParser( Parser<Expression> expression, Deferred<Expression> statement )
    {
        // The catch variable lives in a scope of its own, so the condition and the
        // body can use it and nothing after the catch can.
        var catchClause = Bounded(
            static ctx =>
            {
                ctx.EnterScope( FrameType.Block );
                ctx.Scope().Frame.IsCatch = true;
                ctx.Scope().Frame.EnterRegion( JumpRegionKind.Catch );
            },
            OneOrDefault(
                Terms.Char( '(' )
                    .SkipAnd( Located( TypeRuntime().ElseError( UnknownTypeMessage ) ).Then( ExceptionType ) )
                    .And( OneOrDefault( Terms.Identifier() ) )
                    .AndSkip( CloseParen )
            )
            .Then( static ( ctx, parts ) =>
            {
                var (type, variableName) = parts;

                // Without a type it takes every exception
                if ( variableName.Length == 0 )
                    return (Type: type ?? typeof( Exception ), Variable: null);

                var name = variableName.ToString()!;
                var parameter = Parameter( type, name );

                ctx.Scope().Variables.Add( name, parameter );
                ctx.AddDeclaration( name, parameter, variableName.Offset + name.Length );

                return (Type: type, Variable: parameter);
            } )
            .And(
                OneOrDefault(
                    Word( "when" ).Then( ( ctx, _ ) => ReadCatchCondition( ctx, expression ) )
                )
            )
            .And( statement.ElseInvalidStatement() )
            .Then( static ( ctx, parts ) =>
            {
                var (exception, condition, body) = parts;
                return new CatchClause( exception.Type, exception.Variable, condition, body, [.. ctx.Scope().TakeVariables().Where( variable => variable != exception.Variable )] );
            } ),
            static ctx =>
            {
                ctx.ExitScope();
            }
        );

        return new( "try",
            Located( InRegion( JumpRegionKind.Try, statement ) )
            .And( ZeroOrMany( Located( Word( "catch" ) ).And( catchClause ).Then( static parts => parts.Item2 with { Offset = parts.Item1.Offset } ) ) )
            .And(
                OneOrDefault(
                    Word( "finally" )
                    .SkipAnd( InRegion( JumpRegionKind.Finally, statement.ElseInvalidStatement() ) )
                )
            )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var ((tryParts, start), catchParts, finallyParts) = parts;

                if ( catchParts.Count == 0 && finallyParts == null )
                    throw new SyntaxException( "A try needs a catch or a finally.", ctx.Scanner.Cursor, start );

                ThrowIfCatchNeverRuns( ctx, catchParts );

                if ( tryParts != null )
                {
                    Expression[] bodies = [tryParts, .. catchParts.Select( part => part.Body )];
                    ImplicitConversion.GiveReturnsAType( bodies );

                    tryParts = bodies[0];
                    catchParts = [.. catchParts.Select( ( part, i ) => part with { Body = bodies[i + 1] } )];
                }

                var tryType = tryParts?.Type ?? typeof( void );

                // A try that throws takes the type of what its catches give
                if ( tryParts != null && ImplicitConversion.AlwaysThrows( tryParts ) && catchParts.FirstOrDefault( part => !ImplicitConversion.AlwaysThrows( part.Body ) ) is { } other )
                    tryType = other.Body.Type;

                // Parts that give different types, or no value, make it a statement
                if ( catchParts.Any( part => !HasTryType( part.Body, tryType ) ) )
                    tryType = typeof( void );

                var catchBlocks = catchParts.Select( part => CapturedExceptions.MakeCatch(
                    part.Type,
                    part.Variable,
                    // Checked here so that a script cannot catch the interrupt and carry on.
                    Block( tryType, ctx.WithInterruptCheck( ImplicitConversion.AlwaysThrows( part.Body ) && tryType != typeof( void ) ? ImplicitConversion.GiveType( part.Body, tryType ) : part.Body ) ),
                    part.Condition
                ) ).ToArray();

                if ( tryParts != null && tryType != typeof( void ) && ImplicitConversion.AlwaysThrows( tryParts ) )
                    tryParts = ImplicitConversion.GiveType( tryParts, tryType );

                var tryCatch = MakeTry( tryType, tryParts!, finallyParts, fault: null, catchBlocks );

                // A condition and its body share the variables that the condition declares
                var variables = catchParts.SelectMany( part => part.Variables ).ToArray();

                return variables.Length == 0 ? tryCatch : Block( tryType, variables, tryCatch );
            } )
            .Named( "try" )
        );

        static Parser<Expression> InRegion( JumpRegionKind kind, Parser<Expression> statement ) => Bounded(
            ctx => ctx.Scope().Frame.EnterRegion( kind ),
            statement,
            static ctx => ctx.Scope().Frame.LeaveRegion()
        );

        static Type ExceptionType( ParseContext ctx, (Type Value, int Offset) located ) =>
            typeof( Exception ).IsAssignableFrom( located.Value )
                ? located.Value
                : throw new SyntaxException( $"'{located.Value}' is not an exception, so a catch can't take it.", ctx.Scanner.Cursor, located.Offset );

        static void ThrowIfCatchNeverRuns( ParseContext ctx, IReadOnlyList<CatchClause> clauses )
        {
            for ( var i = 1; i < clauses.Count; i++ )
            {
                var earlier = clauses.Take( i ).FirstOrDefault( clause => clause.Condition == null && clause.Type.IsAssignableFrom( clauses[i].Type ) );

                if ( earlier != null )
                    throw new SyntaxException( $"This catch never runs, because an earlier one takes every '{earlier.Type}'.", ctx.Scanner.Cursor, clauses[i].Offset );
            }
        }

        static bool HasTryType( Expression body, Type type ) =>
            body.Type == type || ImplicitConversion.AlwaysThrows( body ) || !type.IsValueType && !body.Type.IsValueType && type.IsAssignableFrom( body.Type );
    }

    private sealed record CatchClause( Type Type, ParameterExpression Variable, Expression Condition, Expression Body, ParameterExpression[] Variables )
    {
        public int Offset { get; init; }
    }

    // when ( e.Message == "a" )

    private static Expression ReadCatchCondition( ParseContext context, Parser<Expression> expression )
    {
        if ( !TryReadChar( context, '(' ) )
            throw new SyntaxException( "'when' needs a condition in parentheses.", context.Scanner.Cursor );

        var frame = context.Scope().Frame;

        frame.IsCatchCondition = true;
        frame.EnterRegion( JumpRegionKind.Condition );

        var condition = ReadGuard( context, expression );

        frame.LeaveRegion();
        frame.IsCatchCondition = false;

        if ( !TryReadChar( context, ')' ) )
            throw new SyntaxException( "'when' needs a condition in parentheses.", context.Scanner.Cursor );

        return condition;
    }

    private static KeywordParserPair<Expression> NewParser( Parser<Expression> expression )
    {
        var closeParenWithError =
            Terms.Char( ')' ).ElseError( "Invalid new expression: expected closing parenthesis ')'." );
        var closeBracketWithError =
            Terms.Char( ']' ).ElseError( "Invalid new array expression: expected closing bracket ']'." );
        var closeBraceWithError = Terms.Char( '}' ).ElseError( "Expected closing brace '}' for initializer." );

        var item = Value( expression );
        var single = item.Then( static value => new Initializer( null, null, [value] ) );

        // Name = { ... } fills what the member holds already, unless the braces are a block with a value

        var initializers = Deferred<IReadOnlyList<Initializer>>();
        var content = new NestedInitializerParser( initializers )
            .Then( static nested => (Value: (Expression) null, Nested: nested) )
            .Or( item.Then( static value => (Value: value, Nested: (IReadOnlyList<Initializer>) null) ) );

        initializers.Parser =
            Terms.Char( '{' )
                .SkipAnd(
                    Separated(
                        Terms.Char( ',' ),
                        OneOf(
                            // Name = value
                            Terms.Identifier()
                                .AndSkip( EqualSign.AndSkip( Not( Literals.Char( '=' ) ) ) )
                                .And( content )
                                .Then( static parts => new Initializer( parts.Item1.ToString(), null, [parts.Item2.Value], parts.Item2.Nested ) ),

                            // [key] = value, and not a list such as [.. a, 1]
                            If( StartsKey, Between( Terms.Char( '[' ), Separated( Terms.Char( ',' ), item ), Terms.Char( ']' ) ) )
                                .AndSkip( EqualSign )
                                .And( content )
                                .Then( static parts => new Initializer( null, parts.Item1, [parts.Item2.Value], parts.Item2.Nested ) ),

                            // { key, value }, which can turn out to be a block with statements
                            Between( Terms.Char( '{' ), Separated( Terms.Char( ',' ), Located( expression ) ), Terms.Char( '}' ) )
                                .Then( static ( ctx, values ) => new Initializer( null, null, [.. values.Select( value => RequireValue( ctx, value.Value, value.Offset ) )] ) ),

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
                .Then( static parts => (IsArray: false, Ranks: 0, Arguments: parts.Item1 ?? [], Offsets: (int[]) null, Initial: parts.Item2) );

        // new List<int> { 1, 2 }
        var initializedObject = initializers
            .Then( static initial => (IsArray: false, Ranks: 0, Arguments: (IReadOnlyList<Expression>) [], Offsets: (int[]) null, Initial: initial) );

        var rankSpecifier =
            Terms.Char( '[' ).SkipAnd( Terms.Char( ']' ) );

        var arrayConstructor =
            Terms.Char( '[' )
                .SkipAnd( Separated( Terms.Char( ',' ), Located( item ), 0, int.MaxValue ) )
                .AndSkip( closeBracketWithError )
                .And( ZeroOrMany( rankSpecifier ) )
                .And( OneOrDefault( initializers ) )
                .Then( static parts => (IsArray: true, Ranks: parts.Item2.Count,
                    Arguments: (IReadOnlyList<Expression>) [.. (parts.Item1 ?? []).Select( size => size.Value )],
                    Offsets: (parts.Item1 ?? []).Select( size => size.Offset ).ToArray(), Initial: parts.Item3) );

        // new[] { 1, 2 }
        var inferredArray = rankSpecifier
            .SkipAnd( ArrayElementsParser( expression ).ElseError( "An array with no type needs its elements." ) )
            .Then( static elements => NewArray( elements ) );

        var typedObject = NamedType( TypeSuffix.New )
            .Or( Always().Then<NamedType>( static ( ctx, _ ) => throw ctx.FindUnknownType() ??
                new SyntaxException( "Invalid syntax: expected 'new Type( ... ), new Type[size] or new Type { ... }'.", ctx.Scanner.Cursor ) ) )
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
                var ((type, shape), (isArray, ranks, arguments, offsets, initial)) = parts;
                var (_, resolver) = ctx;

                if ( !isArray )
                    return TupleNames.Set( NewObject( resolver, type, shape, arguments, initial ), shape );

                SpanItems.ThrowIfHeld( type, "An array" );

                // The first brackets are the array itself, and the rest are what it holds
                for ( var i = 0; i < ranks; i++ )
                    (type, shape) = (type.MakeArrayType(), TupleShape.Create( null, [shape] ));

                if ( initial != null )
                {
                    ThrowIfNotSize( arguments, initial.Count );
                    return NewInitializedArray( type, initial, shape );
                }

                if ( arguments.Count == 0 )
                {
                    throw new InvalidOperationException(
                        "Array bounds initializer requires at least one argument." );
                }

                foreach ( var bound in arguments )
                    XsParsers.RequireType( bound );

                if ( Array.FindIndex( [.. arguments], IsNegative ) is >= 0 and var negative )
                    throw new SyntaxException( "The size of an array can't be negative.", ctx.Scanner.Cursor, offsets[negative] );

                Expression[] sizes = [.. arguments.Select( bound => ImplicitConversion.ConvertOrKeep( FromNative( bound ), typeof( int ) ) )];

                if ( Array.FindIndex( sizes, size => !IsWholeNumber( Underlying( size.Type ) ) ) is >= 0 and var wrong )
                    throw ScriptError.At( ctx, offsets[wrong], new InvalidOperationException( $"The size of an array has to be a whole number, but this is {TypeResolver.Describe( arguments.Select( bound => bound.Type ) )}." ) );

                return TupleNames.Set( NewArrayBounds( type, sizes ), TupleShape.Create( null, [shape] ) );
            } );

        return new( "new", OneOf( inferredArray, new AnonymousObjectParser( expression ), typedObject ).RequireTermination( require: true ) );
    }

    private static bool IsWholeNumber( Type type ) => !type.IsEnum && Type.GetTypeCode( type ) is >= TypeCode.SByte and <= TypeCode.UInt64;

    private static bool IsNegative( Expression size ) =>
        ImplicitConversion.IsNumber( Underlying( size.Type ) ) && IsConstant( size ) && Evaluate( size ) is { } value and not char && System.Convert.ToDouble( value ) < 0;

    // What an initializer gives a member, a key, or the Add method. "Nested" is an initializer for what the
    // member or key holds, and then there is no value.
    // Whether "{ 1, 2 }" comes next, which only a type makes into an array

    private static bool StartsItems( ParseContext context )
    {
        var text = context.Scanner.Cursor.Span;
        var at = 0;
        var count = 0;

        SourceText.SkipSpace( text, ref at );

        if ( at == text.Length || text[at] != '{' )
            return false;

        for ( ; at < text.Length && (count == 0 || text[at] == ','); count++ )
            at = SourceText.SkipExpression( text, at + 1 );

        return count > 1 && at < text.Length && text[at] == '}';
    }

    // Whether a "[" opens the key of an initializer, which has a "=" after its "]"

    private static bool StartsKey( ParseContext context )
    {
        var text = context.Scanner.Cursor.Span;
        var at = 0;

        SourceText.SkipSpace( text, ref at );

        if ( at == text.Length || text[at] != '[' )
            return false;

        do
            at = SourceText.SkipExpression( text, at + 1 );
        while ( at < text.Length && text[at] == ',' );

        if ( at == text.Length || text[at] != ']' )
            return false;

        at++;
        SourceText.SkipSpace( text, ref at );
        return at < text.Length && text[at] == '=';
    }

    private sealed record Initializer( string Member, IReadOnlyList<Expression> Keys, IReadOnlyList<Expression> Values, IReadOnlyList<Initializer> Nested = null );

    // An array with values has their number, so XS can't use a size that says something else

    private static void ThrowIfNotSize( IReadOnlyList<Expression> sizes, int count )
    {
        if ( sizes.Count == 0 )
            return;

        if ( sizes.Count > 1 )
            throw new InvalidOperationException( "An array with more than one dimension can't have an initializer." );

        if ( (IsConstant( sizes[0] ) ? Evaluate( ImplicitConversion.ConvertOrKeep( sizes[0], typeof( int ) ) ) : null) is not int size )
            throw new InvalidOperationException( "An array with values needs no size, and one that is given has to be a constant." );

        if ( size != count )
            throw new InvalidOperationException( $"The size of the array is {size}, but the number of its values is {count}." );
    }

    private static Expression NewInitializedArray( Type elementType, IReadOnlyList<Initializer> initial, TupleShape shape )
    {
        if ( initial.Any( item => item.Member != null || item.Keys != null || item.Values.Count != 1 ) )
            throw new InvalidOperationException( "An array initializer takes only values." );

        var elements = initial.Select( item => item.Values[0] ).ToArray();

        // new int[] { new int[] { 1 } } is an int[][]

        if ( elements.Length > 0 && Array.TrueForAll( elements, element => element.Type == elementType.MakeArrayType() ) && !elementType.IsAssignableFrom( elements[0].Type ) )
            return NewArrayInit( elements[0].Type, elements );

        return NewArray( elementType, elements, shape );
    }

    private static Expression ToDelegate( Expression value, Type type )
    {
        if ( ImplicitConversion.IsNull( value ) )
            return null;

        if ( ImplicitConversion.TryConvertExactly( value, type, out var converted ) )
            return converted;

        // One delegate can take what another of the same shape does

        if ( !typeof( Delegate ).IsAssignableFrom( value.Type ) || value.Type.GetMethod( "Invoke" ) is not { } from || type.GetMethod( "Invoke" ) is not { } to )
            return null;

        var types = from.GetParameters().Select( parameter => parameter.ParameterType ).ToArray();

        if ( from.ReturnType != to.ReturnType || Array.Exists( types, parameter => parameter.IsByRef ) || !types.SequenceEqual( to.GetParameters().Select( parameter => parameter.ParameterType ) ) )
            return null;

        var function = Variable( value.Type, "function" );
        var parameters = types.Select( ( parameter, i ) => Parameter( parameter, $"p{i + 1}" ) ).ToArray();

        return Block( [function], Assign( function, value ), Lambda( type, Invoke( function, parameters ), parameters ) );
    }

    private static Expression NewObject( TypeResolver resolver, Type type, TupleShape shape, IReadOnlyList<Expression> arguments, IReadOnlyList<Initializer> initial )
    {
        if ( arguments is NamedArguments named )
        {
            return CallInOrder( named, $"new {type.Name}", [.. type.GetConstructors().Select( item => item.GetParameters().Select( parameter => parameter.Name ).ToArray() )],
                ordered => NewObject( resolver, type, shape, ordered, initial ) );
        }

        // new Func<int, int>( x => x + 1 )

        if ( arguments.Count == 1 && !type.IsAbstract && typeof( Delegate ).IsAssignableFrom( type ) && initial is null or { Count: 0 } &&
             ToDelegate( arguments[0], type ) is { } function )
        {
            return function;
        }

        var constructor = TypeResolver.ResolveConstructor( type, arguments );

        // A struct needs no constructor of its own to be created empty
        if ( constructor == null && !(type.IsValueType && arguments.Count == 0) )
        {
            throw new InvalidOperationException( type.IsAbstract
                ? $"A '{type}' can't be created, because it is {(type.IsInterface ? "an interface" : type.IsSealed ? "static" : "abstract")}."
                : $"No constructor of '{type}' takes {TypeResolver.Describe( arguments.Where( arg => arg is not MissingArgumentExpression ).Select( arg => arg is TargetTypedExpression ? null : arg.Type ) )}." );
        }

        var create = constructor == null
            ? New( type )
            : New( constructor, TypeResolver.ConvertArguments( constructor, arguments ) );

        TupleNames.Set( create, shape );

        if ( initial == null || initial.Count == 0 )
            return create;

        if ( CanBind( resolver, type, initial ) )
            return MemberInit( create, BindMembers( resolver, type, shape, initial ) );

        if ( initial.All( item => item.Member == null && item.Keys == null ) )
            return ListInit( create, AddItems( resolver, create, initial ) );

        // An expression tree has no node for a key, so the assignments are written out

        var created = TupleNames.Variable( create );
        var variables = new List<ParameterExpression> { created };
        var body = new List<Expression> { Assign( created, create ) };

        FillObject( resolver, () => created, initial, variables, body );
        body.Add( created );

        return Block( variables, body );
    }
}
