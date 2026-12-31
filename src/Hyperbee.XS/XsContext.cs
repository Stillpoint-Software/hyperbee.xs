using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.Collections;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;

namespace Hyperbee.XS;

public class XsContext : ParseContext
{
    public TypeResolver Resolver { get; }

    internal bool InitialScope { get; init; }
    public ParseScope Scope { get; }

    public List<string> Namespaces { get; } = [];

    /// <summary>
    /// Whether the expression that ends here needs a ';' to be a statement.
    /// </summary>
    public bool RequireTermination
    {
        get => _terminationOffset == Scanner.Cursor.Offset;
        set => _terminationOffset = value ? Scanner.Cursor.Offset : -1;
    }

    private int _terminationOffset = -1;

    // What the last expression that did not parse lacks: a name that exists, or a value after an operator
    internal (string Message, int Start, int End) Missing { get; set; } = (null, -1, -1);

    // Where the last argument is that has no variable after its "out", "ref" or "in"
    internal int InvalidArgument { get; set; } = -1;

    // How many parsers of values are inside each other
    internal int Nesting { get; set; }

    // Where the last block, or keyword form that ends with its body, starts and ends
    internal (int Start, int End) Body { get; set; } = (-1, -1);

    // Where the last ';' ends, and where the white space and comments after it end
    internal (int Start, int End) Terminator { get; set; } = (-1, -1);

    // Where the statement being read starts, with or without a debugger
    internal int StatementStart { get; set; } = -1;

    // Where the last keyword form ends, and where the white space and comments after it end
    private (TextPosition End, int Next) _keyword = (default, -1);

    internal void SetKeywordEnd( TextPosition end )
    {
        // A form that ends with another one ends where that does
        if ( _keyword.Next != end.Offset )
            _keyword.End = end;

        _keyword.Next = Scanner.Cursor.Offset;

        if ( _terminationOffset == end.Offset )
            _terminationOffset = _keyword.Next;
    }

    /// <summary>
    /// Where the expression that was just parsed ends, without what was skipped after it.
    /// </summary>
    internal TextPosition ExpressionEnd =>
        _keyword.Next == Scanner.Cursor.Offset ? _keyword.End : Scanner.Cursor.Position;

    public XsDebugger Debugger { get; init; }

    /// <summary>
    /// The name that the host gave the script, or null.
    /// </summary>
    public string ScriptName { get; init; }

    // Where the types of anonymous objects are defined, or null
    internal string AssemblyName { get; init; }

    // Null when nobody asked for warnings
    internal WarningCollector Warnings { get; init; }

    // Null when nobody asked for the names
    internal NameCollector Names { get; init; }

    // The labels that the script has
    internal HashSet<LabelTarget> Labels { get; } = [];

    // Expressions of extensions that always end their block
    internal HashSet<Expression> Exits { get; } = [];

    // The expressions around a statement that has a value only when its "return" runs
    internal HashSet<Expression> SkippableReturns { get; } = [];

    /// <summary>
    /// The places of the functions in the text that is being parsed.
    /// </summary>
    internal FunctionTable GetFunctions( IReadOnlyCollection<string> keywords )
    {
        var text = Scanner.Buffer;

        if ( ReferenceEquals( text, _functionText ) )
            return _functionTable;

        (_functionText, _functionTable) = (text, new FunctionTable( text, keywords ));
        return _functionTable;
    }

    private string _functionText;
    private FunctionTable _functionTable;

    internal bool HasChecks => Debugger != null || Interrupt != null;

    /// <summary>
    /// Where the statement being parsed starts. Set only when there is a debugger.
    /// </summary>
    public TextPosition StatementPosition { get; internal set; }
    internal TextPosition OuterStatement { get; set; } // the statement that is being read

    // Where the "=>" of the switch arm being parsed is, so that "when ready => 1" is no lambda.
    internal int ArmArrow { get; set; } = -1;

    // Where the value after the last operator starts, and the text of the operator
    internal (int Start, string Operator) Operand { get; set; } = (-1, null);

    // The token an interruptible script checks. Null when the script is not interruptible.
    internal ParameterExpression Interrupt { get; init; }

#if DEBUG
    public Stack<object> ParserStack { get; } = new();
#endif

    public XsContext( XsConfig config, XsDebugger debugger, Scanner scanner, ParseScope scope = null, bool useNewLines = false )
        : this( config, debugger, scanner, scope, useNewLines, CancellationToken.None )
    {
    }

    public XsContext( XsConfig config, XsDebugger debugger, Scanner scanner, ParseScope scope, bool useNewLines, CancellationToken cancellation )
        : base( scanner, useNewLines, disableLoopDetection: false, cancellation )
    {
        Resolver = config.Resolver;
        Debugger = debugger;
        Scope = scope ?? new ParseScope();
        InitialScope = scope == null;

#if DEBUG
        OnEnterParser += ( obj, ctx ) =>
        {
            ParserStack.Push( obj );
        };

        OnExitParser += ( obj, ctx ) =>
        {
            if ( ParserStack.Peek() == obj )
                ParserStack.Pop();
        };
#endif
    }

    public void Deconstruct( out ParseScope scope, out TypeResolver resolver )
    {
        scope = Scope;
        resolver = Resolver;
    }

    public void Deconstruct( out ParseScope scope, out TypeResolver resolver, out Frame frame )
    {
        scope = Scope;
        resolver = Resolver;
        frame = Scope.Frame;
    }
}

public static class XsContextExtensions
{
    private static readonly MethodInfo ThrowIfCancelled = typeof( CancellationToken ).GetMethod( nameof( CancellationToken.ThrowIfCancellationRequested ) );

    /// <summary>
    /// Puts a check for the host's interrupt before an expression. Returns the expression as it is
    /// when the script is not interruptible.
    /// </summary>
    /// <remarks>
    /// An extension that repeats code of its own, as a loop does, calls this on the part it repeats.
    /// </remarks>
    public static Expression WithInterruptCheck( this ParseContext context, Expression expression )
    {
        return context is XsContext { Interrupt: { } token }
            ? Expression.Block( expression.Type, Expression.Call( token, ThrowIfCancelled ), expression )
            : expression;
    }

    public static void Deconstruct( this ParseContext context, out ParseScope scope, out TypeResolver resolver )
    {
        if ( context is XsContext xsContext )
        {
            (scope, resolver) = xsContext;
            return;
        }

        scope = null;
        resolver = null;
    }

    public static void Deconstruct( this ParseContext context, out ParseScope scope, out TypeResolver resolver, out Frame frame )
    {
        if ( context is XsContext xsContext )
        {
            (scope, resolver, frame) = xsContext;
            return;
        }

        scope = null;
        resolver = null;
        frame = null;
    }

    /// <summary>
    /// Keeps where the value after an operator starts. The cursor is right after the operator.
    /// </summary>
    internal static void SetOperand( this ParseContext context, string text )
    {
        if ( context is not XsContext xsContext )
            return;

        var cursor = context.Scanner.Cursor;
        var start = cursor.Offset;
        SourceText.SkipSpace( cursor.Buffer, ref start );

        xsContext.Operand = (start, text);
    }

    /// <summary>
    /// Refuses a declaration right after an operator. The line before it isn't finished, as in "var x = 1 +"
    /// before "var y = 2;".
    /// </summary>
    internal static void ThrowIfAfterOperator( this ParseContext context, int start )
    {
        if ( context is XsContext { Operand: var (operand, text) } && operand == start )
            throw new SyntaxException( $"A declaration can't come right after '{text}'. Finish the line before it, or put the declaration in parentheses.", context.Scanner.Cursor, start );
    }

    /// <summary>
    /// Refuses a name that the current scope already has. The name is the last one before the
    /// offset, or before the cursor.
    /// </summary>
    public static void ThrowIfDeclared( this ParseContext context, string name, int? before = null )
    {
        if ( !context.Scope().Variables.EnumerateKeys( LinkedNode.Current ).Contains( name ) )
            return;

        var cursor = context.Scanner.Cursor;

        throw new SyntaxException( $"The name '{name}' is already declared.", cursor, FindWord( cursor, name, before ?? cursor.Offset ) );
    }

    /// <summary>
    /// Says that a variable was declared, so that an editor can find it. The name is the last one before
    /// the offset, or before the cursor.
    /// </summary>
    public static void AddDeclaration( this ParseContext context, string name, ParameterExpression variable, int? before = null )
    {
        if ( context is XsContext { Names: { } names } )
            names.Declare( FindWord( context.Scanner.Cursor, name, before ?? context.Scanner.Cursor.Offset ), name, variable );
    }

    /// <summary>
    /// Refuses <c>await</c> in the condition of a catch of an async block, where .NET can't wait, and in a lock.
    /// </summary>
    public static void ThrowIfCatchCondition( this ParseContext context, string keyword )
    {
        var cursor = context.Scanner.Cursor;

        var frame = context.Scope().Frame;

        if ( frame.Method.IsAsync && frame.InMethod().Any( outer => outer.IsCatchCondition ) )
            throw new SyntaxException( $"'{keyword}' can't be used in the condition of a catch in an async block.", cursor, FindWord( cursor, keyword, cursor.Offset ) );

        if ( frame.Method.IsAsync )
            ThrowIfLocked( context, keyword );
    }

    // Another thread could go on after the wait, and can't give the lock back

    private static void ThrowIfLocked( ParseContext context, string keyword )
    {
        var cursor = context.Scanner.Cursor;

        if ( context.Scope().Frame.InMethod().Any( outer => outer.IsLock ) )
            throw new SyntaxException( $"'{keyword}' can't be used in a lock.", cursor, FindWord( cursor, keyword, cursor.Offset ) );
    }

    /// <summary>
    /// Refuses a <c>goto</c> to a label that the script or lambda, which ends here, does not have,
    /// or where a jump can't go.
    /// </summary>
    public static void ThrowIfJumpFails( this ParseContext context )
    {
        var method = context.Scope().Frame.Method;

        foreach ( var jump in method.Jumps )
        {
            var label = (Offset: 0, Region: jump.To);

            var mistake = jump.Label == null || method.DeclaredLabels.TryGetValue( jump.Label, out label )
                ? JumpRegion.FindMistake( jump.From, label.Region )
                : $"The label '{jump.Label}' does not exist.";

            if ( mistake != null )
                throw new SyntaxException( mistake, context.Scanner.Cursor, jump.Offset );
        }
    }

    /// <summary>
    /// Refuses a <c>goto</c> to a label inside a value, such as <c>goto a; x = { a: 5; };</c>.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="code">The expressions of the script, the lambda or the block that ends here.</param>
    public static void ThrowIfJumpEntersValue( this ParseContext context, params Expression[] code )
    {
        var frame = context.Scope().Frame;
        var method = frame.Method;

        if ( method.DeclaredLabels.Count == 0 || method.Jumps.All( jump => jump.Goto == null ) )
            return;

        if ( ValueJumps.Find( code, method.Jumps, frame.InAsync, frame.InEnumerable ) is { } mistake )
            throw new SyntaxException( $"A jump can't enter a value, and the label '{mistake.Label}' is inside one.", context.Scanner.Cursor, mistake.Offset );
    }

    /// <summary>
    /// Tells the parser that an expression waits, or runs on its own. An extension with an expression
    /// like <c>await</c> or <c>yield</c> calls this, because jumps around it can go to other places.
    /// </summary>
    public static T WithWait<T>( this ParseContext context, T expression, WaitKind kind ) where T : Expression
    {
        ValueJumps.SetKind( expression, kind );

        if ( kind == WaitKind.Yield )
            ThrowIfLocked( context, "yield" );

        if ( kind != WaitKind.EnumerableBlock )
            context.Scope().Frame.AddWait( kind );

        return expression;
    }

    /// <summary>
    /// Tells the parser that an expression always ends the block it is in, so that code after it gets a
    /// warning. An extension with an expression like the <c>break</c> of an enumerable block calls this.
    /// </summary>
    public static T WithExit<T>( this ParseContext context, T expression ) where T : Expression
    {
        (context as XsContext)?.Exits.Add( expression );
        return expression;
    }

    /// <summary>
    /// Like <see cref="WithExit{T}"/>, for a loop that goes on while a condition is true. It ends its block
    /// when the condition is the constant <c>true</c> and nothing in the body jumps to the break label.
    /// </summary>
    public static T WithExit<T>( this ParseContext context, T loop, Expression condition, Expression body, LabelTarget breakLabel ) where T : Expression =>
        XsParser.IsEndless( condition, body, breakLabel ) ? context.WithExit( loop ) : loop;

    /// <summary>
    /// Whether the code after an expression can never run, as after a <c>throw</c> or a <c>loop</c> without a <c>break</c>.
    /// </summary>
    public static bool AlwaysLeaves( this ParseContext context, Expression expression ) =>
        context is XsContext xsContext &&
        (XsParser.AlwaysLeaves( expression, xsContext ) || XsParser.AlwaysLeaves( XsParsersHelper.WithoutStop( expression ), xsContext ));

    /// <summary>
    /// Tells the parser that an expression ends as the last statement inside it does. An extension with an
    /// expression around a statement, like <c>using</c>, calls this.
    /// </summary>
    public static T WithEndOf<T>( this ParseContext context, T expression, Expression last ) where T : Expression
    {
        if ( context.AlwaysLeaves( last ) )
            context.WithExit( expression );
        else if ( XsParser.CanSkipReturn( last, context ) )
            (context as XsContext)?.SkippableReturns.Add( expression );

        return expression;
    }

    /// <summary>
    /// Creates a block that its own <c>return</c> ends, like <c>async</c>. Each <c>return</c> gets somewhere to
    /// go, and they and the last statement get one type: that of the place that the block goes to, or else
    /// the one among them that all the others convert to.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="statements">All the statements of the block.</param>
    /// <param name="create">Creates the block from its statements. This can run more than once, also after the block was read.</param>
    /// <param name="valueType">The type of the values that a block of some type gives, such as <c>int</c> for a <c>Task&lt;int&gt;</c>, or null when the block can't have that type.</param>
    public static Expression WithReturns( this ParseContext context, IReadOnlyList<Expression> statements, Func<IReadOnlyList<Expression>, Expression> create, Func<Type, Type> valueType ) =>
        XsParser.CreateBlock( context, statements, create, valueType );

    // A parser that finds nothing it knows only says where it stopped. What it tried last says more,
    // when that is at the same place or after it.

    internal static SyntaxException FindMistake( this ParseContext context, string message )
    {
        var cursor = context.Scanner.Cursor;

        return context.FindMissing() ?? context.FindPatternWord() ?? (message is XsParser.InvalidTypeMessage or XsParser.UnknownTypeMessage && context.FindUnknownType() is { } mistake
            ? mistake
            : new SyntaxException( message, cursor ));
    }

    // An "and" or "or" after a value, which C# has only in patterns

    private static SyntaxException FindPatternWord( this ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var text = cursor.Buffer;
        var start = cursor.Offset;

        SourceText.SkipSpace( text, ref start );

        var (word, sample, instead) = text.AsSpan( start ).StartsWith( "and" ) ? ("and", "x is > 1 and < 5", "&&") : ("or", "x is 1 or 2", "||");
        var end = start + word.Length;

        return text.AsSpan( start ).StartsWith( word ) && end < text.Length && char.IsWhiteSpace( text[end] )
            ? new SyntaxException( $"'{word}' joins patterns, as in '{sample}'. Use '{instead}' between conditions.", cursor, start )
            : null;
    }

    /// <summary>
    /// The name that does not exist, or the operator without a value, that stopped the parser here.
    /// </summary>
    internal static SyntaxException FindMissing( this ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var (message, start, end) = context is XsContext xsContext ? xsContext.Missing : default;

        if ( message == null || end < cursor.Offset && !string.IsNullOrWhiteSpace( cursor.Buffer[end..cursor.Offset] ) )
            return null;

        if ( message == MissingNameParser.UnknownName )
            message = context.DescribeName( cursor.Buffer[start..end], end );

        return new SyntaxException( message, cursor, start );
    }

    // Says why a name doesn't exist, or which one comes close

    internal static string DescribeName( this ParseContext context, string name, int end )
    {
        var (scope, resolver) = context;
        var first = name.Split( '.', '<' )[0];
        var text = context.Scanner.Cursor.Buffer;

        if ( MissingNameParser.WhyNot( first, text, end - name.Length + first.Length ) is { } reason )
            return reason;

        var message = $"The name '{name}' does not exist.";

        // x.y.z, where x exists

        if ( first != name && (scope.Variables.TryGetValue( first, out _ ) || resolver.ResolveType( first ) != null) )
            return message;

        var isCalled = name != first || text.AsSpan( end ).TrimStart() is ['.', ..] or ['<', ..];
        IEnumerable<string> names = scope.Variables.EnumerateItems().Select( item => item.Key );

        return message + Suggestion.For( first, isCalled ? names.Concat( resolver.GetTypeNames() ) : names.Concat( TypeResolver.Keywords ) );
    }

    internal static SyntaxException FindUnknownType( this ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        var offset = cursor.Offset;
        var end = MissingNameParser.ReadName( context );

        cursor.ResetPosition( start );

        if ( end == offset )
            return null;

        // The one in "List<Foo>" that doesn't exist

        var (_, resolver) = context;
        var name = cursor.Buffer[offset..end];
        var words = name.Split( '<', '>', ',', '?', '[', ']', ' ' ).Where( word => word.Length > 0 ).ToArray();
        var unknown = words.FirstOrDefault( word => !word.Contains( '.' ) && !resolver.HasType( word ) );

        return new SyntaxException( $"The type '{name}' does not exist.{(unknown == null ? "" : Suggestion.For( unknown, TypeResolver.Keywords.Concat( resolver.GetTypeNames() ), shortest: 4 ))}", cursor, offset + FindFirstWord( name, unknown ) );
    }

    private static int FindFirstWord( string text, string word )
    {
        if ( word == null )
            return 0;

        for ( var at = text.IndexOf( word, StringComparison.Ordinal ); at >= 0; at = text.IndexOf( word, at + 1, StringComparison.Ordinal ) )
        {
            var end = at + word.Length;

            if ( (at == 0 || !Character.IsIdentifierPart( text[at - 1] )) && (end == text.Length || !Character.IsIdentifierPart( text[end] )) )
                return at;
        }

        return 0;
    }

    // Where a word that was just read starts

    internal static int FindWord( Cursor cursor, string word, int before )
    {
        var text = cursor.Buffer;

        for ( var end = before; end >= word.Length; end-- )
        {
            var at = end - word.Length;

            if ( string.CompareOrdinal( text, at, word, 0, word.Length ) == 0 &&
                 (at == 0 || !Character.IsIdentifierPart( text[at - 1] )) &&
                 (end == text.Length || !Character.IsIdentifierPart( text[end] )) )
                return at;
        }

        return before;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static ParseScope Scope( this ParseContext context )
    {
        if ( context is not XsContext xsContext )
            throw new NotImplementedException( "Context does not implement Scope." );

        return xsContext.Scope;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static void EnterScope( this ParseContext context, FrameType frameType, LabelTarget breakLabel = null, LabelTarget continueLabel = null )
    {
        context.Scope().EnterScope( frameType, breakLabel, continueLabel );
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public static void ExitScope( this ParseContext context )
    {
        context.Scope().ExitScope();
    }
}

