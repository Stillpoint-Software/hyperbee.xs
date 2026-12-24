using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.Collections;
using Hyperbee.XS.Core;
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

    // Where the last block, or keyword form that ends with its body, starts and ends
    internal (int Start, int End) Body { get; set; } = (-1, -1);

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
    /// Where the statement being parsed starts. Set only when there is a debugger.
    /// </summary>
    public TextPosition StatementPosition { get; internal set; }
    internal TextPosition OuterStatement { get; set; } // the statement that is being read

    // Where the "=>" of the switch arm being parsed is, so that "when ready => 1" is no lambda.
    internal int ArmArrow { get; set; } = -1;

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
    /// Refuses <c>await</c> in the condition of a catch of an async block, where .NET can't wait.
    /// </summary>
    public static void ThrowIfCatchCondition( this ParseContext context, string keyword )
    {
        var cursor = context.Scanner.Cursor;

        var frame = context.Scope().Frame;

        if ( frame.Method.IsAsync && frame.InMethod().Any( outer => outer.IsCatchCondition ) )
            throw new SyntaxException( $"'{keyword}' can't be used in the condition of a catch in an async block.", cursor, FindWord( cursor, keyword, cursor.Offset ) );
    }

    /// <summary>
    /// Refuses a <c>goto</c> to a label that the script or lambda, which ends here, does not have,
    /// or where a jump can't go.
    /// </summary>
    public static void ThrowIfJumpFails( this ParseContext context )
    {
        var method = context.Scope().Frame.Method;

        foreach ( var (name, offset, region, isResumable) in method.Jumps )
        {
            var mistake = method.DeclaredLabels.TryGetValue( name, out var label )
                ? JumpRegion.FindMistake( region, label.Region, isResumable )
                : $"The label '{name}' does not exist.";

            if ( mistake != null )
                throw new SyntaxException( mistake, context.Scanner.Cursor, offset );
        }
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

