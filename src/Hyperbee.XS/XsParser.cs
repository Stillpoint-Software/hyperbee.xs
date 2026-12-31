using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.Collections;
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
    private Parser<Expression> _xs;
    private XsConfig _config;

    // One instance for every parse. From Parlot 2.2.0 the WhiteSpaceParser
    // setter runs LoopAnalysis.CanReachDeferred, cached per parser instance, so
    // a fresh instance per Parse missed that cache and re-explored the grammar
    // every time. The parser is stateless, which makes sharing it safe.
    private static readonly Parser<TextSpan> SharedWhiteSpaceParser = WhitespaceOrNewLineOrComment();

    public XsParser()
        : this( default )
    {
    }

    public XsParser( XsConfig config )
    {
        _config = config ?? new XsConfig();
        _xs = CreateParser( _config );
    }

    public void Reset( XsConfig config )
    {
        _config = config ?? new XsConfig();
        _xs = CreateParser( _config );
    }

    // The composed grammar graph, for Parlot's GrammarAnalyzer. The analyzer needs
    // the root Parser<T>, and XsParserTests.Grammar uses it to assert the grammar
    // has no correctness findings. Not public: callers have Parse.
    internal Parser<Expression> Grammar => _xs;

    public void AddExtensions( params IParseExtension[] extension )
    {
        _config.Extensions.AddRange( extension );
        Reset( _config );
    }

    // Parse

    public Expression Parse( string script, XsDebugger debugger = null, ParseScope scope = null )
    {
        return Parse( script, debugger, scope, CancellationToken.None );
    }

    /// <summary>
    /// Parses a script, and stops with an <see cref="OperationCanceledException"/> when cancelled.
    /// </summary>
    public Expression Parse( string script, CancellationToken cancellation )
    {
        return Parse( script, null, null, cancellation );
    }

    /// <inheritdoc cref="Parse(string, CancellationToken)"/>
    public Expression Parse( string script, XsDebugger debugger, ParseScope scope, CancellationToken cancellation )
    {
        return Parse( script, scope, new XsCompileOptions { Debugger = debugger, ParseCancellation = cancellation } );
    }

    /// <summary>
    /// Parses a script with the options that <see cref="Compile{TDelegate}(string, IReadOnlyList{string}, XsCompileOptions)"/> takes.
    /// </summary>
    /// <param name="script">The script.</param>
    /// <param name="scope">The scope to parse into, or null for a new one.</param>
    /// <param name="options">The options, or null for the defaults. A script can only be interruptible when it is compiled to a delegate.</param>
    public Expression Parse( string script, ParseScope scope, XsCompileOptions options )
    {
        options ??= new XsCompileOptions();

        return options.Interruptible
            ? throw new ArgumentException( $"An interruptible script needs a delegate. Use {nameof( ParseLambda )} or {nameof( Compile )}.", nameof( options ) )
            : Parse( script, options, scope, ownScope: scope == null, interrupt: null );
    }

    // ownScope gives the script a scope inside the given one, instead of parsing into it.
    private Expression Parse( string script, XsCompileOptions options, ParseScope scope, bool ownScope, ParameterExpression interrupt )
    {
        var cancellation = options.ParseCancellation;

        cancellation.ThrowIfCancellationRequested();

        if ( !ownScope && scope is { Depth: > 0 } )
            scope.Frame.StartScript();

        var scanner = new Scanner( script );
        var context = new XsContext( _config, options.Debugger, scanner, scope, useNewLines: false, cancellation )
        {
            WhiteSpaceParser = SharedWhiteSpaceParser,
            InitialScope = ownScope,
            Interrupt = interrupt,
            ScriptName = options.ScriptName,
            AssemblyName = options.AssemblyName,
            Warnings = options.Warnings == null ? null : new WarningCollector(),
            Names = options.Names
        };

        using var _ = CheckedMath.Set( false );

        var inputs = scope?.Variables.EnumerateItems( LinkedNode.All ).Select( item => item.Value ).ToArray() ?? [];

        try
        {
            var result = _xs.Parse( context );

            foreach ( var warning in context.Warnings?.Finish( script, result ) ?? [] )
                options.Warnings!.Add( warning );

            return options.AssemblyName == null ? CompiledScript.Wrap( result, inputs ) : result;
        }
        catch ( ParseException ex )
        {
            var mistake = context.FindMistake( ex.Message );
            throw UnknownCharacter.Find( scanner.Cursor, mistake ) ?? mistake;
        }
        catch ( SyntaxException mistake ) when ( UnknownCharacter.Find( scanner.Cursor, mistake ) is { } unknown )
        {
            throw unknown;
        }
    }

    // Parsers

    private static Parser<Expression> CreateParser( XsConfig config )
    {
        var statement = Deferred<Expression>();

        // Expressions

        var expression = ExpressionParser( statement, config );
        var expressionStatement = expression.WithTermination();

        expressionStatement = expressionStatement.Debuggable();

        // Directives

        var directives = KeywordLookup<Expression>( "keyword-directives" )
            .Add( UsingDirectiveParser() )
            .Add( config.Extensions.Statements( ExtensionType.Directive, expression, statement ) );

        // Compose Statements

        var terminatedStatements = KeywordLookup<Expression>( "keyword-terminated" )
            .Add(
                BreakParser(),
                ContinueParser(),
                GotoParser(),
                ReturnParser( expression ),
                ThrowParser( expression )
            ).Add(
                config.Extensions.Statements( ExtensionType.Terminated, expression, statement )
            );

        statement.Parser = new FunctionOrStatementParser( Located( OneOf(
            terminatedStatements.Debuggable(),
            LabelParser(), // before an expression, because a label can have the name of a variable
            expressionStatement,
            MistakeParser( config )
        ).WithScriptErrors() ).Then( static ( ctx, located ) =>
        {
            ctx.Scope().Frame.LastStatement = located.Offset;

            // Nothing gives a type to the value of a statement

            if ( TargetTypedExpression.Find( XsParsersHelper.WithoutStop( located.Value ) ) is { } target )
            {
                var mistake = target.NoTarget();
                throw ScriptError.IsMistake( mistake ) ? ScriptError.At( ctx, located.Offset, mistake ) : mistake;
            }

            if ( ctx is XsContext { Warnings: { } warnings } )
                warnings.AddStatement( located.Offset );

            return located.Value;
        } ), expression, BlockParser( statement ), config ).Named( "statement" );

        // Create the final parser

        var xs = ZeroOrMany( directives )
            .And( Statements( statement ) );

        return SynthesizeMethod( xs );
    }

    private static Parser<Expression> ExpressionParser( Deferred<Expression> statement, XsConfig config )
    {
        var expression = Deferred<Expression>();
        var unary = Deferred<Expression>(); // what a cast, or an operator such as await, applies to
        var operand = Deferred<Expression>(); // a constant in a pattern

        // Literals

        var literal = LiteralParser( config, expression );

        // Identifiers

        var variable = Variable();
        var typeConstant = TypeConstant();

        var identifier = OneOf(
            variable,
            TypedDeclarationParser( expression ),
            typeConstant
        ).Named( "identifier" );

        var patterns = new PatternReader( variable, operand );

        // Grouped

        // Reading the parameters of a lambda as a group would declare them around it

        var groupedExpression = If(
                static ctx => !StartsLambda( ctx ),
                Between(
                    Terms.Char( '(' ),
                    expression,
                    Terms.Char( ')' )
                )
            )
            .Lookup( skipWhiteSpace: true, '(' )
            .Named( "group" );

        // Block

        var blockExpression = BlockParser( statement );

        // Expression statements

        var complexExpression = KeywordLookup<Expression>( "keyword-expression" )
            .Add(
                DefaultParser( DeclaredTypeConstant() ),
                DeclarationParser( expression ),
                ConstantDeclarationParser( expression ),
                TypeOfParser(),
                CheckedParser( "checked", true, expression, blockExpression ),
                CheckedParser( "unchecked", false, expression, blockExpression ),
                NameOfParser( variable, typeConstant ),
                SizeOfParser(),
                LockParser( expression, statement ),
                NewParser( expression ),
                ConditionalParser( expression, statement ),
                LoopParser( blockExpression ),
                DoParser( expression, statement ),
                TryCatchParser( expression, statement ),
                SwitchParser( expression, statement, patterns )
            )
            .Add(
                config.Extensions.Statements( ExtensionType.Expression, expression, statement, unary )
            ).WithBody();

        // Primary Expressions

        var lambdaExpression = LambdaParser( DeclaredTypeConstant(), expression );

        // a ?? throw new Exception()
        var throwExpression = KeywordLookup<Expression>( "keyword-throw" )
            .Add( "throw", Located( Value( expression ) ).Then<Expression>( static ( ctx, exception ) => Throw( ThrowIfNoException( ctx, exception.Value, exception.Offset ) ) ) );

        var accessorExpression = new LeftAssociativeParser<Expression>( OneOf(
            new UntypedLambdaParser( expression ),
            variable,
            literal,
            identifier,
            new TupleParser( expression ),
            new ListParser( expression ), // after the literals, because an extension can have one with brackets
            groupedExpression,
            blockExpression,
            complexExpression,
            throwExpression,
            lambdaExpression,
            new MissingNameParser( config )
        ),
        [.. Accessors( expression ), ( left, _ ) => PostfixParser( left )] )
        .Named( "accessor" );

        // A group can't be a type, so only here do parentheses with types hold one: o as ( int, string )

        var primaryExpression = accessorExpression.LeftOperators( // casting
            OneOf( TupleTypeConstant(), TypeConstantBeforeColon(), accessorExpression ),
            (Terms.Text( "as?" ), ( left, right ) => TupleNames.SetCast( AsOrNull( left, CastToType( right, nullable: true ) ), right )),
            (Terms.Text( "as" ), ( left, right ) => TupleNames.SetCast( ConvertAs( ThrowIfBoxed( left, CastToType( right ) ), CastToType( right ), right ), right ))
        )
        .Named( "primary" );

        // Prefix Expressions

        var prefixExpression = OneOf(
                Terms.Text( "++" ),
                Terms.Text( "--" )
            )
            .And( accessorExpression )
            .Then<Expression>( static parts =>
            {
                var (op, target) = parts;

                return op switch
                {
                    "++" => Step( target, increment: true, prefix: true ),
                    "--" => Step( target, increment: false, prefix: true ),
                    _ => throw new InvalidOperationException( $"Unsupported prefix operator: {op}." )
                };
            } ).Named( "prefix" );

        // Unary Expressions

        var unaryExpression = OneOf(
            prefixExpression,
            CastParser( unary ),
            primaryExpression
        ).Unary(
            (Mark( "?" ), Unary( "?", IsTrue )),
            (Mark( "!?" ), Unary( "!?", IsFalse )),
            (Mark( "!" ), NotValue),
            (Mark( "-" ).AndSkip( Not( Literals.Char( '-' ) ) ), Unary( "-", NegateValue )), // "--" is the prefix operator
            (Mark( "+" ).AndSkip( Not( Literals.Char( '+' ) ) ), Unary( "+", PlusValue )),
            (Mark( "~" ), Unary( "~", Complement )),
            (Mark( "^" ), Unary( "^", FromEnd ))
        ).WithScriptErrors().Named( "unary" );

        unary.Parser = unaryExpression;

        // Binary Expressions
        //
        // One level per C# precedence group, tightest first, so that
        // "x == 1 + 2" is "x == (1 + 2)" and "a < b && b < c" is
        // "(a < b) && (b < c)". "**" has no C# counterpart and binds tighter
        // than "*", as it does in most languages that have it.
        //
        // Within a level, operators are tried in order, so one that starts
        // another shadows it: with "<" before "<=", "a <= b" matches "<",
        // finds no operand, rolls the operator back and leaves "<= b"
        // unparsed. Keep "<=" ahead of "<" and ">=" ahead of ">". Across
        // levels the tighter level runs first, so "<<" is consumed before the
        // relational level sees it, and "&" or "|" meeting "&&", "||" or a
        // compound assignment finds no operand and rolls back.

        operand.Parser = new RangeParser( unaryExpression )
            .LeftAssociative( // switch expression
                left => new SwitchExpressionParser( left, patterns, expression ),
                left => new WithParser( left, expression )
            )
            .RightOperators( // exponent
                (Terms.Text( "**" ), SafePower)
            )
            .LeftOperators( // multiplicative
                (Terms.Text( "*" ), Operator( ExpressionType.Multiply )),
                (Terms.Text( "/" ), Operator( ExpressionType.Divide )),
                (Terms.Text( "%" ), Operator( ExpressionType.Modulo ))
            )
            .LeftOperators( // additive
                (Terms.Text( "+" ), AddOrConcat),
                (Terms.Text( "-" ), Operator( ExpressionType.Subtract ))
            )
            .LeftOperators( // shift
                (Terms.Text( "<<" ), Operator( ExpressionType.LeftShift )),
                (Terms.Text( ">>>" ), UnsignedShift),
                (Terms.Text( ">>" ), Operator( ExpressionType.RightShift ))
            );

        return expression.Parser = operand
            .LeftOperators( // relational
                (Terms.Text( "<=" ), Operator( ExpressionType.LessThanOrEqual )),
                (Terms.Text( ">=" ), Operator( ExpressionType.GreaterThanOrEqual )),
                (Terms.Text( "<" ), Operator( ExpressionType.LessThan )),
                (Terms.Text( ">" ), Operator( ExpressionType.GreaterThan ))
            )
            .LeftAssociative( // pattern
                left => new IsPatternParser( left, patterns )
            )
            .LeftOperators( // equality
                (Terms.Text( "==" ), Operator( ExpressionType.Equal )),
                (Terms.Text( "!=" ), Operator( ExpressionType.NotEqual ))
            )
            .LeftOperators( // bitwise and
                (Terms.Text( "&" ), Operator( ExpressionType.And ))
            )
            .LeftOperators( // bitwise xor
                (Terms.Text( "^" ), Operator( ExpressionType.ExclusiveOr ))
            )
            .LeftOperators( // bitwise or
                (Terms.Text( "|" ), Operator( ExpressionType.Or ))
            )
            .LeftOperators( // conditional and
                (Terms.Text( "&&" ), AndAlso)
            )
            .LeftOperators( // conditional or
                (Terms.Text( "||" ), OrElse)
            )
            .RightOperators( // null coalescing
                (Terms.Text( "??" ), CoalesceValues)
            )
            .And( // conditional
                OneOrDefault(
                    If( static ctx => !ctx.IsAfterBody(), Mark( "?" ) )
                        .And( Choice( expression ) )
                        .AndSkip( Mark( ":" ) )
                        .And( Choice( expression ) )
                )
            )
            .Then<Expression>( static ( ctx, start, _, parts ) =>
            {
                var (test, (_, left, right)) = parts;

                if ( left == null )
                    return test;

                SourceText.SkipSpace( ctx.Scanner.Cursor.Buffer, ref start );
                return Choose( ToCondition( ctx, test, start ), left, right );
            } )
            .Assignments(
                (Terms.Text( "=" ), AssignValue),
                (Terms.Text( "+=" ), AddOrConcatAssign),
                (Terms.Text( "-=" ), CompoundAssign( ExpressionType.Subtract, SubtractAssign )),
                (Terms.Text( "*=" ), CompoundAssign( ExpressionType.Multiply, MultiplyAssign )),
                (Terms.Text( "/=" ), CompoundAssign( ExpressionType.Divide, DivideAssign )),
                (Terms.Text( "%=" ), CompoundAssign( ExpressionType.Modulo, ModuloAssign )),
                (Terms.Text( "**=" ), SafePowerAssign),
                (Terms.Text( "??=" ), CoalesceAssign),

                // bitwise
                (Terms.Text( "^=" ), CompoundAssign( ExpressionType.ExclusiveOr, ExclusiveOrAssign )),
                (Terms.Text( "&=" ), CompoundAssign( ExpressionType.And, AndAssign )),
                (Terms.Text( "|=" ), CompoundAssign( ExpressionType.Or, OrAssign )),
                (Terms.Text( "<<=" ), CompoundAssign( ExpressionType.LeftShift, LeftShiftAssign )),
                (Terms.Text( ">>>=" ), UnsignedShiftAssign),
                (Terms.Text( ">>=" ), CompoundAssign( ExpressionType.RightShift, RightShiftAssign ))
            )
            .WithScriptErrors()
            .Nested()
            .Named( "expression" );
    }

    // Helper parsers

    // An operator that isn't in an OperatorParser

    private static Parser<string> Mark( string text ) => Terms.Text( text ).Then( static ( ctx, found ) =>
    {
        ctx.SetOperand( found );
        return found;
    } );

    private static bool StartsLambda( ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();
        SourceText.TrySkipTuple( cursor.Span, out var end );

        var isLambda = end > 0 && cursor.Span[end..].StartsWith( "=>" ) && context is XsContext xsContext && cursor.Offset + end != xsContext.ArmArrow;

        cursor.ResetPosition( start );
        return isLambda;
    }

    // Only a target that can be assigned takes a postfix operator. Anything else leaves it for the
    // next statement, as in "if ( a ) { b; } ++c;".

    private static readonly Parser<Expression> NoPostfix = Terms.Text( "++" ).When( static ( _, _ ) => false ).Then<Expression>( static _ => null );

    private static Parser<Expression> PostfixParser( Expression target )
    {
        if ( !IsTarget( target ) )
            return NoPostfix;

        return OneOf(
                Terms.Text( "++" ),
                Terms.Text( "--" )
            )
            .Then( op => Step( target, increment: op == "++", prefix: false ) )
            .Named( "postfix" );
    }

    private static Parser<IReadOnlyList<NamedType>> TypeArgsParser()
    {
        return Separated( Terms.Char( ',' ), NamedType( TypeSuffix.Declared ), 0, int.MaxValue );
    }

    private static KeywordParserPair<Expression> UsingDirectiveParser()
    {
        return new(
            "using",
            If( ctx => !ctx.StartsWith( "(" ), // "using ( ... )" is a statement
            Terms.NamespaceIdentifier().ElseInvalidIdentifier()
                .AndSkip( Terms.Char( ';' ) )
                .Then<Expression>( ( ctx, parts ) =>
                {
                    var ns = parts.ToString();

                    if ( ctx is XsContext xsContext )
                        xsContext.Namespaces.Add( ns );

                    return new DirectiveExpression( $"using {ns}" );
                } ) )
        );
    }

    private static Parser<Expression> SynthesizeMethod( Sequence<IReadOnlyList<Expression>, IReadOnlyList<Expression>> parser )
    {
        return Bounded(
            static ctx =>
            {
                if ( ctx is not XsContext xsContext || xsContext.InitialScope )
                    ctx.EnterScope( FrameType.Method );
            },
            parser.Then( ( ctx, parts ) =>
            {
                var (directives, body) = parts;

                ctx.ThrowIfJumpFails();

                try
                {
                    var script = ConvertToSingleExpression( ctx, [.. directives, .. body] );
                    ctx.ThrowIfJumpEntersValue( script );

                    return ctx.WithInterruptCheck( script );
                }
                catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
                {
                    throw ScriptError.At( ctx, ctx.Scope().Frame.LastStatement, exception );
                }
            } ),
            static ctx =>
            {
                if ( ctx is not XsContext xsContext || xsContext.InitialScope )
                    ctx.ExitScope();

                ThrowIfNotEof( ctx );
            }
        );

        static void ThrowIfNotEof( ParseContext ctx )
        {
            var cursor = ctx.Scanner.Cursor;
            ctx.SkipWhiteSpace();

            if ( cursor.Eof == false )
                throw ctx.FindMistake( cursor.Current == '`' ? "This text has no closing quote." : $"Invalid syntax at '{cursor.Current}'." );
        }
    }

    // Helper methods

    private static Expression ConvertToSingleExpression( ParseContext context, IReadOnlyList<Expression> expressions ) =>
        ConvertToSingleExpression( context, expressions, 0 );

    // skipped: how many statements at the end were left out
    // stop: where the debugger stops for them, or null

    private static Expression ConvertToSingleExpression( ParseContext context, IReadOnlyList<Expression> expressions, int skipped, Expression stop = null )
    {
        if ( expressions == null || expressions.Count == 0 )
            return stop ?? Default( typeof( void ) );

        expressions = FunctionDeclaration.TakeFrom( expressions, out var functions );

        WarnAboutStatements( context, expressions, skipped, hasResult: true );

        if ( stop != null )
            expressions = [.. expressions, stop];

        if ( expressions.Any( IsDeclarations ) )
            expressions = [.. expressions.SelectMany( expression => IsDeclarations( expression ) ? ((BlockExpression) expression).Expressions : (IEnumerable<Expression>) [expression] )];

        expressions = RestOfBlockExpression.ComposeCore( context, FunctionDeclaration.Place( context, expressions, functions ) );

        var scope = context.Scope();

        var returnLabel = scope.Frame.ReturnLabel;
        var locals = scope.TakeVariables();

        // A lone expression needs no block, unless a return jumps to the
        // return label, which only the block places.
        if ( expressions.Count == 1 && locals.Count == 0 && returnLabel == null )
            return expressions[0];

        return Block( locals, AddReturns( context, expressions ) );
    }

    // A block with returns of its own takes the type of the place it goes to, like a lambda does

    internal static Expression CreateBlock( ParseContext context, IReadOnlyList<Expression> statements, Func<IReadOnlyList<Expression>, Expression> create, Func<Type, Type> valueType )
    {
        var block = CreateOwnBlock( context, statements, create, valueType );

        // A block that is a Task and gives no value can be a ValueTask too

        return block.Type == typeof( Task ) && !TargetTypedExpression.HasChoice( block )
            ? TargetTypedExpression.WithChoice( block, target => ToValueTask( target, _ => block ) )
            : block;
    }

    // An async block is a Task, and a ValueTask where one is asked for

    private static Expression ToValueTask( Type type, Func<Type, Expression> create )
    {
        var task = type == typeof( ValueTask ) ? typeof( Task )
            : type.IsGenericType && type.GetGenericTypeDefinition() == typeof( ValueTask<> ) ? typeof( Task<> ).MakeGenericType( type.GetGenericArguments() )
            : null;

        return task != null && create( task ) is { } value ? New( type.GetConstructor( [task] )!, value ) : null;
    }

    private static Expression CreateOwnBlock( ParseContext context, IReadOnlyList<Expression> statements, Func<IReadOnlyList<Expression>, Expression> create, Func<Type, Type> valueType )
    {
        if ( statements.Count == 0 )
            return create( statements );

        var last = statements[^1];
        var returns = ReturnValues.FindOfBlock( context, last );

        // A block that only throws, or never ends, can be of any type

        var neverEnds = context.Scope().Frame.ReturnLabel == null && context.AlwaysLeaves( last );

        if ( returns == null && !neverEnds )
            return create( AddReturns( context, statements ) );

        // Without a common type there is only an error to show when nothing gives the block a type

        Expression block = null;

        if ( returns is not { AreMixed: true } || returns.FindType() != null )
            block = TargetTypedExpression.WithChoice( create( AddReturns( context, statements ) ), Convert );
        else if ( CanSkipReturn( last, context ) )
            throw returns.FindMistake();
        else
            block = new UntypedReturnsExpression( returns.FindMistake(), returns.Values, Convert, isBlock: true );

        return block;

        Expression Convert( Type target )
        {
            if ( valueType( target ) is not { } type )
                return ToValueTask( target, task => task == typeof( Task ) && task.IsAssignableFrom( block.Type ) ? block : Convert( task ) );

            var code = returns == null ? [.. statements, Default( type )] : returns.Convert( statements, type );

            if ( code == null )
                return null;

            var converted = create( code );
            ValueJumps.CopyKind( block, converted );
            return converted;
        }
    }

    // Gives the returns of a script or a block somewhere to go, and one type

    private static IReadOnlyList<Expression> AddReturns( ParseContext context, IReadOnlyList<Expression> statements )
    {
        if ( context.Scope().Frame.ReturnLabel is not { } returnLabel )
            return statements;

        var last = statements[^1];
        var returns = ReturnValues.Find( context, last );
        var isMixed = returns is { AreMixed: true };

        if ( !isMixed && returnLabel.Type != last.Type && !context.AlwaysLeaves( last ) )
            throw new InvalidOperationException( last.Type == typeof( void ) ? EndsWithoutValue( returnLabel.Type ) : $"Mismatched return types: Expected {returnLabel.Type}, found {last.Type}." );

        var type = isMixed ? returns.FindType() ?? throw returns.FindMistake() : returnLabel.Type;

        if ( type != typeof( void ) && CanSkipReturn( last, context ) )
            throw new InvalidOperationException( EndsWithoutValue( type ) );

        if ( isMixed )
            return returns.Convert( statements, type );

        return last.Type == returnLabel.Type && HasFinalValue( last )
            ? [.. statements.SkipLast( 1 ), Label( returnLabel, last )]
            : [.. statements, Label( returnLabel, Default( returnLabel.Type ) )];
    }

    private static string EndsWithoutValue( Type type ) => $"This can end without a value, but a 'return' gives a '{type}'.";

    private static bool IsDeclarations( Expression expression ) => Declarations.TryGetValue( expression, out _ );

    // True when the return label has to carry the value of the final statement, for when no
    // return is reached. A jump never gets that far, and a default is what the label gives anyway.
    internal static bool HasFinalValue( Expression final )
    {
        while ( final is BlockExpression block && block.Type != typeof( void ) )
            final = block.Expressions[^1];

        return final.Type != typeof( void ) && final is not (GotoExpression or DefaultExpression);
    }

    // The values of a tuple convert one by one, as they do in a cast

    private static Expression AsOrNull( Expression value, Type type ) =>
        value.Type.IsByRefLike ? throw new SyntaxException( ScriptError.OfConversion( value, type ) ) : TypeAs( value, type );

    private static Expression ConvertAs( Expression value, Type type, Expression named )
    {
        if ( !TupleValue.IsTuple( Nullable.GetUnderlyingType( type ) ?? type ) )
            return InOperator.Conversion( value, type ) ?? ConvertByScriptInSteps( value, type );

        TupleNames.Expect( value, type, TupleNames.Of( named ) );
        return CastValue( type, value );
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    private static Type CastToType( Expression expression, bool nullable = false )
    {
        if ( expression is not ConstantExpression ce || ce.Value is not Type type )
            throw new InvalidOperationException( "The right-side of a cast operator requires a Type." );

        if ( nullable && type.IsValueType )
            return typeof( Nullable<> ).MakeGenericType( type );

        return type;
    }

    // The expression tree Add has no operator for string, so "+" names the method that joins
    // text, as the C# compiler does. When either side is a string, the other can be any value.

    private static readonly MethodInfo ConcatStrings = typeof( string ).GetMethod( nameof( string.Concat ), [typeof( string ), typeof( string )] )!;
    private static readonly MethodInfo ConcatObjects = typeof( string ).GetMethod( nameof( string.Concat ), [typeof( object ), typeof( object )] )!;

    private static Expression AddOrConcat( Expression left, Expression right )
    {
        if ( !IsConcat( left, right ) )
            return OperateIfPossible( ExpressionType.Add, left, right );

        (left, right) = (SpanItems.ToText( left ), SpanItems.ToText( right ));

        return ShortenText( left.Type == typeof( string ) && right.Type == typeof( string )
            ? Add( left, right, ConcatStrings )
            : Add( Box( left ), Box( right ), ConcatObjects ) );
    }

    // Each addition is a level of the tree, and a compiler can overflow the stack on a few thousand of them.
    // So every hundred become one call, that joins them all.

    private const int MaxAdditions = 100;

    private static readonly MethodInfo ConcatArray = typeof( string ).GetMethod( nameof( string.Concat ), [typeof( string[] )] )!;
    private static readonly MethodInfo TextOfObject = typeof( string ).GetMethod( nameof( string.Concat ), [typeof( object )] )!;

    private static Expression ShortenText( Expression addition )
    {
        var parts = new List<Expression>();
        var text = addition;

        while ( text is BinaryExpression { NodeType: ExpressionType.Add } add && (add.Method == ConcatStrings || add.Method == ConcatObjects) )
        {
            parts.Add( add.Right );
            text = add.Left;

            if ( parts.Count == MaxAdditions )
                break;
        }

        if ( parts.Count < MaxAdditions )
            return addition;

        // The start can be such a call already

        if ( text is MethodCallExpression { Arguments: [NewArrayExpression joined] } call && call.Method == ConcatArray )
            parts.AddRange( joined.Expressions.Reverse() );
        else
            parts.Add( text );

        parts.Reverse();

        // Each part becomes text before the next one runs

        return Call( ConcatArray, NewArrayInit( typeof( string ), parts.Select( part => part.Type == typeof( string ) ? part : Call( TextOfObject, part ) ) ) );
    }

    private static Expression AddOrConcatAssign( Expression left, Expression right )
    {
        if ( ElementPlace.Find( left ) is { } place )
            return place.With( element => AddOrConcatAssign( element, right ) );

        // The target has to be able to hold the text
        if ( !IsConcat( left, right ) || !left.Type.IsAssignableFrom( typeof( string ) ) )
            return CompoundAssign( ExpressionType.Add, AddAssign )( left, right );

        right = SpanItems.ToText( right );

        // AddAssign needs a target of the type that joining gives
        if ( left.Type != typeof( string ) || IsInStruct( left ) )
            return AssignOnce( left, target => AddOrConcat( target, right ) );

        return right.Type == typeof( string )
            ? AddAssign( left, right, ConcatStrings )
            : AddAssign( left, Box( right ), ConcatObjects );
    }

    private static bool IsConcat( Expression left, Expression right )
    {
        if ( left.Type != typeof( string ) && right.Type != typeof( string ) )
            return false;

        if ( left.Type == typeof( void ) || right.Type == typeof( void ) )
            return false;

        // A type can define its own "+" with a string
        return !HasOperator( left.Type ) && !HasOperator( right.Type );

        bool HasOperator( Type type ) => Array.Exists(
            type.GetMethods( BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy ),
            method => method.Name == "op_Addition" && method.GetParameters() is [var one, var other] &&
                InOperator.TypeOf( one ).IsAssignableFrom( left.Type ) && InOperator.TypeOf( other ).IsAssignableFrom( right.Type ) );
    }

    private static Expression Box( Expression value ) => value.Type.IsValueType ? Convert( value, typeof( object ) ) : value;

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    private static Expression CoalesceAssign( Expression left, Expression right )
    {
        return AssignOnce( left, target => CoalesceValues( target, right ) );
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    private static Expression SafePowerAssign( Expression left, Expression right )
    {
        if ( ImplicitConversion.IsNull( right ) && !IsNullable( left.Type ) )
            throw new InvalidOperationException( ScriptError.OfOperator( "**=", left, right ) );

        return AssignOnce( left, target =>
        {
            var power = SafePower( target, right );
            var from = Underlying( power.Type );
            var to = Underlying( target.Type );

            // A small type gets its int back, or an error when it doesn't fit

            if ( from != to && !(from == typeof( int ) && (IsSmall( to ) || to == typeof( char ))) )
                throw new InvalidOperationException( ScriptError.OfOperator( "**=", left, right ) );

            return power.Type == target.Type ? power : ConvertChecked( power, target.Type );
        } );
    }

    internal static bool IsTarget( Expression expression ) =>
        expression is ParameterExpression or MemberExpression or IndexExpression || ElementPlace.Find( expression ) != null;

    internal const string InvalidStepMessage = "The operand of ++ or -- must be a variable, a member or an indexer.";

    private static Func<Expression, Expression> Unary( string text, Func<Expression, Expression> build ) =>
        value => ScriptError.Build( () => build( XsParsers.RequireType( value ) ), () => ScriptError.OfOperator( text, value ) );

    private static Expression Step( Expression target, bool increment, bool prefix ) =>
        ScriptError.Build( () => StepValue( target, increment, prefix ), () => ScriptError.OfOperator( increment ? "++" : "--", target ) );

    private static Expression StepValue( Expression target, bool increment, bool prefix )
    {
        if ( !IsTarget( target ) )
            throw new SyntaxException( InvalidStepMessage );

        if ( ElementPlace.Find( target ) is { } place )
            return place.With( element => StepValue( element, increment, prefix ) );

        ThrowIfConstant( target );

        var type = Underlying( target.Type );
        var needsCast = type.IsEnum || IsSmall( type ) || type == typeof( char ) || IsNative( type );

        if ( InOperator.Unary( increment ? "op_Increment" : "op_Decrement", target ) != null )
            return AssignOnce( target, value => InOperator.Unary( increment ? "op_Increment" : "op_Decrement", value ), givePrevious: !prefix );

        var isChecked = CheckedMath.IsOn && (CheckedMath.IsWhole( type ) || FindStep( type ) != null);

        if ( !needsCast && !isChecked && !IsInStruct( target ) )
        {
            return (increment, prefix) switch
            {
                (true, true ) => PreIncrementAssign( target ),
                (false, true ) => PreDecrementAssign( target ),
                (true, false ) => PostIncrementAssign( target ),
                (false, false ) => PostDecrementAssign( target )
            };
        }

        return AssignOnce( target, Next, givePrevious: !prefix );

        Expression Next( Expression value )
        {
            if ( needsCast )
                return Cast( Operate( increment ? ExpressionType.Add : ExpressionType.Subtract, value, Constant( 1 ) ), value.Type );

            if ( isChecked && FindStep( value.Type ) is { } step )
                return increment ? Increment( value, step ) : Decrement( value, step );

            // A type of its own can define "++" and "--"
            if ( !type.IsPrimitive && type != typeof( decimal ) )
                return increment ? Increment( value ) : Decrement( value );

            Expression one = Constant( System.Convert.ChangeType( 1, type ) );
            return CheckedMath.MakeBinary( increment ? ExpressionType.Add : ExpressionType.Subtract, value, CastTo( one, value.Type ) );
        }

        MethodInfo FindStep( Type owner ) => CheckedMath.Find( owner, increment ? "op_CheckedIncrement" : "op_CheckedDecrement", owner );
    }

    private static bool IsInStruct( Expression target )
    {
        var instance = target switch
        {
            MemberExpression member => member.Expression,
            IndexExpression index => index.Object,
            _ => null
        };

        return instance is { Type.IsValueType: true };
    }

    // Reads the target and assigns to it, working out what it refers to once: a[n++] ??= x
    // moves n one step.

    private static Expression AssignOnce( Expression left, Func<Expression, Expression> value, bool givePrevious = false )
    {
        var variables = new List<ParameterExpression>();
        var body = new List<Expression>();

        var target = HoldTarget( left, variables, body );

        if ( givePrevious )
        {
            var previous = TupleNames.Variable( target );
            variables.Add( previous );

            return Block( variables, [.. body, Assign( previous, target ), AssignValue( target, value( previous ) ), previous] );
        }

        var assign = AssignValue( target, value( target ) );

        return variables.Count == 0 ? assign : Block( variables, [.. body, assign] );
    }

    // Works out what a target refers to, and gives the target to assign to

    private static Expression HoldTarget( Expression target, List<ParameterExpression> variables, List<Expression> body )
    {
        switch ( target )
        {
            case MemberExpression { Expression: not null } member:
                return member.Update( HoldObject( member.Expression ) );

            case IndexExpression index:
                var instance = index.Object == null || SpanItems.SpanOf( index ) != null ? index.Object : HoldObject( index.Object );
                return index.Update( instance!, index.Arguments.Select( Hold ).ToArray() );

            case BlockExpression when ElementPlace.Find( target ) is { } place:
                variables.AddRange( place.Variables );
                body.AddRange( place.Body );
                return HoldTarget( place.Element, variables, body );

            default:
                return target;
        }

        // Holding a struct would assign to a copy of it
        Expression HoldObject( Expression expression ) =>
            expression.Type.IsValueType ? HoldTarget( expression, variables, body ) : Hold( expression );

        Expression Hold( Expression expression )
        {
            if ( expression is ParameterExpression or ConstantExpression )
                return expression;

            var variable = TupleNames.Variable( expression );
            variables.Add( variable );
            body.Add( Assign( variable, expression ) );

            return variable;
        }
    }

    // Whole numbers and decimals are worked out exactly, and a result that doesn't fit is an error.
    // The type of the result follows the other calculations, except that a whole exponent never changes it.

    private static Expression SafePower( Expression left, Expression right )
    {
        if ( ImplicitConversion.IsNull( left ) )
            left = TypedNull( ExpressionType.Power, right, left );
        else if ( ImplicitConversion.IsNull( right ) )
            right = TypedNull( ExpressionType.Power, left, right );

        if ( IsNative( left.Type ) || IsNative( right.Type ) )
        {
            var power = SafePower( FromNative( left ), FromNative( right ) );
            return IsNative( left.Type ) && Underlying( power.Type ) == Underlying( FromNative( left ).Type ) ? ToNative( power, left.Type ) : power;
        }

        var leftType = Underlying( left.Type );
        var rightType = Underlying( right.Type );

        if ( !ImplicitConversion.IsNumber( leftType ) || !ImplicitConversion.IsNumber( rightType ) )
            throw new InvalidOperationException( ScriptError.OfOperator( "**", left, right ) );

        var isDecimal = leftType == typeof( decimal ) || rightType == typeof( decimal );
        var isDouble = leftType == typeof( double ) || rightType == typeof( double );
        var isFloat = leftType == typeof( float ) || rightType == typeof( float );

        if ( isDecimal && (isDouble || isFloat) )
            throw new InvalidOperationException( ScriptError.OfOperator( "**", left, right ) );

        // With a nullable on either side, null gives null

        var isLifted = IsNullable( left.Type ) || IsNullable( right.Type );

        if ( isDouble || isFloat )
        {
            var power = Power( Pass( left, typeof( double ) ), Pass( right, typeof( double ) ) );
            return isDouble ? power : Convert( power, Lift( typeof( float ) ) );
        }

        var valueType = isDecimal ? typeof( decimal ) : IsSmall( leftType ) || leftType == typeof( char ) ? typeof( int ) : leftType;
        var exponentType = isDecimal ? typeof( decimal ) : rightType == typeof( ulong ) || rightType == typeof( long ) ? rightType : rightType == typeof( uint ) ? typeof( long ) : typeof( int );

        var result = Power( Pass( left, valueType ), Pass( right, exponentType ), Core.Power.MethodFor( valueType, exponentType ) );

        if ( IsConstant( left ) && IsConstant( right ) )
            ThrowIfFails( result );

        return result;

        Type Lift( Type type ) => isLifted ? typeof( Nullable<> ).MakeGenericType( type ) : type;

        Expression Pass( Expression value, Type type )
        {
            if ( !IsNullable( value.Type ) )
                value = ImplicitConversion.ConvertNumber( value, type );

            return CastTo( value, Lift( type ) );
        }
    }

    private static Expression CastTo( Expression value, Type type ) => value.Type == type ? value : Convert( value, type );
}
