using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Hyperbee.Collections;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

public class ParseScope
{
    private readonly Stack<Frame> _frames = new();

    public LinkedDictionary<string, ParameterExpression> Variables = new();
    public Frame Frame => _frames.Peek();
    public int Depth => _frames.Count;

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public virtual void EnterScope( FrameType frameType, LabelTarget breakLabel = null, LabelTarget continueLabel = null )
    {
        var parent = _frames.Count > 0 ? _frames.Peek() : null;
        var frame = new Frame( frameType, parent, breakLabel, continueLabel );

        _frames.Push( frame );
        Variables.Push();
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public virtual void ExitScope()
    {
        var frame = _frames.Pop();
        Variables.Pop();

        frame.LeaveScope();

        // What nothing in the scope declared is left to the scope around it
        if ( frame.FrameType != FrameType.Method )
            frame.Parent?.Undeclared.AddRange( frame.Undeclared );
    }

    /// <summary>
    /// Adds a variable that an expression introduces, such as "var x = 1", "out var x" or "is int x".
    /// </summary>
    /// <remarks>
    /// The name belongs to the current scope. When that scope has no block of its own to declare the
    /// variable, as with the condition of a loop, the nearest one around it does.
    /// </remarks>
    public void AddFromExpression( string name, ParameterExpression variable )
    {
        Variables.Add( name, variable );
        Frame.Undeclared.Add( variable );
    }

    /// <summary>
    /// Adds a variable that the expression using it declares itself, as "using var" does.
    /// </summary>
    public void AddDeclared( string name, ParameterExpression variable )
    {
        Variables.Add( name, variable );
        Frame.Declared.Add( variable );
    }

    private static readonly ConditionalWeakTable<ParameterExpression, object> ReadOnly = new();

    internal bool IsDeclared( ParameterExpression variable ) => _frames.Count > 0 && Frame.Declared.Contains( variable );

    /// <summary>
    /// Stops a script from assigning to a variable again.
    /// </summary>
    public static void SetReadOnly( ParameterExpression variable ) => ReadOnly.GetValue( variable, static _ => new object() );

    internal static bool IsReadOnly( ParameterExpression variable ) => ReadOnly.TryGetValue( variable, out _ );

    // The variables that the current block has declared, without the ones that it started with

    internal HashSet<ParameterExpression> GetDeclared() =>
        [.. Variables.EnumerateValues( LinkedNode.Current ).Union( Frame.Undeclared ).Except( Frame.VariablesAtStart )];

    /// <summary>
    /// The variables that a block for the current scope has to declare.
    /// </summary>
    public IReadOnlyList<ParameterExpression> TakeVariables()
    {
        var variables = Variables.EnumerateValues( LinkedNode.Current ).Union( Frame.Undeclared ).Except( Frame.Declared ).ToArray();
        Frame.Undeclared.Clear();
        return variables;
    }
}

public enum FrameType
{
    Method,
    Statement,
    Block
}

public class Frame
{
    public FrameType FrameType { get; }
    public Frame Parent { get; }

    public LabelTarget BreakLabel { get; }
    internal int BreakCount { get; set; } // how many jump to the break label
    internal bool IsCatch { get; set; } // where "throw;" works
    internal bool IsCatchCondition { get; set; }
    internal bool IsLock { get; set; } // where nothing can wait, because another thread could go on
    internal int DefaultOffset { get; set; } // of a switch
    internal int LastStatement { get; set; } // where the last one starts

    /// <summary>
    /// True for the frame of an async block, where a condition of a catch can't wait.
    /// </summary>
    public bool IsAsync { get; set; }

    /// <summary>
    /// True for the frame of an enumerable block, which gives its items with yield.
    /// </summary>
    public bool IsEnumerable { get; set; }

    /// <summary>
    /// The type of the items of an enumerable block, once it is known.
    /// </summary>
    public Type YieldType { get; set; }

    /// <summary>
    /// The first item of an enumerable block, which says what its items are.
    /// </summary>
    public Expression YieldValue { get; set; }

    internal Dictionary<string, (int Offset, JumpRegion Region)> DeclaredLabels { get; } = [];
    internal List<Jump> Jumps { get; } = [];
    private JumpRegion Region { get; set; } // of a method: what is being read
    private JumpRegion LastRegion { get; set; } // of a method: what was read before that
    private readonly JumpRegion _outerRegion;
    internal Expression SwitchValue { get; set; } // what the patterns of a switch are tested on
    internal FunctionGroup Functions { get; set; } // the ones that this scope has declared
    internal Dictionary<int, LocalFunction> DeclaredFunctions { get; } = [];
    internal ParameterExpression[] VariablesAtStart { get; set; } = []; // of a block with functions
    internal LocalFunction Function { get; set; } // whose body this is
    internal List<ParameterExpression> Undeclared { get; } = [];
    internal List<ParameterExpression> Declared { get; } = [];
    public LabelTarget ContinueLabel { get; }
    public LabelTarget ReturnLabel { get; private set; }

    // How many functions, lambdas and async blocks are around the code being read
    internal int FunctionDepth { get; }

    public Dictionary<string, LabelTarget> Labels { get; } = new();

    public Frame( FrameType frameType, Frame parent = null, LabelTarget breakLabel = null, LabelTarget continueLabel = null )
    {
        FrameType = frameType;
        Parent = parent;
        BreakLabel = breakLabel;
        ContinueLabel = continueLabel;
        FunctionDepth = (parent?.FunctionDepth ?? 0) + (frameType == FrameType.Method ? 1 : 0);
        _outerRegion = frameType == FrameType.Method ? null : FindMethod()?.Region;
    }

    /// <summary>
    /// Says that the rest of the current scope is in a region that jumps can't enter or leave freely.
    /// </summary>
    public void EnterRegion( JumpRegionKind kind )
    {
        if ( FindMethod() is not { } method )
            return;

        // A catch and a finally belong to the try that was just read

        var statement = kind is JumpRegionKind.Catch or JumpRegionKind.Finally && method.LastRegion is { } last && ReferenceEquals( last.Outer, method.Region )
            ? last.Statement
            : new JumpStatement( InAsync, InEnumerable );

        method.Region = new JumpRegion( kind, method.Region, statement );
    }

    /// <summary>
    /// Ends the last region, when its scope goes on.
    /// </summary>
    public void LeaveRegion()
    {
        if ( FindMethod() is { Region: not null } method )
            (method.LastRegion, method.Region) = (method.Region, method.Region.Outer);
    }

    /// <summary>
    /// Says that the code being read waits here, which changes where jumps can go around it.
    /// </summary>
    internal void AddWait( WaitKind kind )
    {
        // An async block waits for what is in it. A lambda does not.

        for ( var method = FindMethod(); method != null; method = method.IsAsync ? method.Parent?.FindMethod() : null )
        {
            for ( var region = method.Region; region != null; region = region.Outer )
                region.Statement.AddWait( kind );
        }
    }

    internal void LeaveScope()
    {
        if ( FrameType == FrameType.Method || FindMethod() is not { } method )
            return;

        while ( method.Region != null && !ReferenceEquals( method.Region, _outerRegion ) )
            LeaveRegion();
    }

    private Frame FindMethod()
    {
        var frame = this;

        while ( frame != null && frame.FrameType != FrameType.Method )
            frame = frame.Parent;

        return frame;
    }

    private Frame Resumable => InMethod().FirstOrDefault( frame => frame.IsAsync || frame.IsEnumerable );
    internal bool InAsync => Resumable is { IsEnumerable: false };
    internal bool InEnumerable => Resumable is { IsEnumerable: true };

    // Jumps are checked at the end, because a label or an await can follow

    internal void AddGoto( string label, int offset, Expression jump ) => Method.Jumps.Add( new( offset, Method.Region, null, label, jump ) );

    internal void AddBreak( int offset ) => Method.Jumps.Add( new( offset, Method.Region, FindStatementFrame()?._outerRegion ) );

    // The same place can be read more than once, so each return is known by where it is

    internal Dictionary<int, (LabelTarget Label, Expression Value)> Returns { get; } = [];

    /// <summary>
    /// Adds a return, and gives the jump for it. Its label has the type of the value, and
    /// <see cref="ReturnValues"/> puts one label in the place of them all when their types differ.
    /// </summary>
    internal Expression AddReturn( int offset, Expression value )
    {
        var method = Method;
        var type = value?.Type ?? typeof( void );

        method.Jumps.Add( new( offset, method.Region, null ) );

        if ( method.ReturnLabel == null || method.ReturnLabel.Type == typeof( void ) || type == typeof( void ) )
        {
            var label = GetOrCreateReturnLabel( type );
            method.Returns[offset] = (label, value);

            return value == null ? Return( label ) : Return( label, value, ExpressionType() );
        }

        var known = method.ReturnLabel.Type == type ? method.ReturnLabel : Label( type, method.ReturnLabel.Name );
        method.Returns[offset] = (known, value);

        return Return( known, value, ExpressionType() );

        // What is around the returns sees one type

        Type ExpressionType() => method.ReturnLabel.Type == typeof( TargetTypedExpression ) ? typeof( object ) : method.ReturnLabel.Type;
    }

    /// <summary>
    /// Adds a label, or returns false when it stands somewhere else already. The same place can be
    /// read more than once.
    /// </summary>
    internal bool TryAddLabel( string label, int offset )
    {
        if ( Method.DeclaredLabels.TryGetValue( label, out var known ) && known.Offset != offset )
            return false;

        Method.DeclaredLabels[label] = (offset, Method.Region);
        return true;
    }

    /// <summary>
    /// Forgets what belonged to the script before, when scripts are parsed into one scope.
    /// </summary>
    internal void StartScript()
    {
        ReturnLabel = null;
        Returns.Clear();
        Labels.Clear();
        DeclaredLabels.Clear();
        Jumps.Clear();
        Region = null;
        LastRegion = null;
        Undeclared.Clear();
    }

    /// <summary>
    /// This frame and the ones around it, up to the lambda or the script that they are in.
    /// </summary>
    internal IEnumerable<Frame> InMethod()
    {
        for ( var frame = this; frame != null; frame = frame.Parent )
        {
            yield return frame;

            if ( frame.FrameType == FrameType.Method )
                yield break;
        }
    }

    public LabelTarget ResolveBreakLabel()
    {
        var currentFrame = FindStatementFrame();

        if ( currentFrame != null )
            currentFrame.BreakCount++;

        return currentFrame?.BreakLabel;
    }

    public LabelTarget ResolveContinueLabel()
    {
        return FindStatementFrame()?.ContinueLabel;
    }

    /// <summary>
    /// The nearest loop or switch, or null. A lambda can't jump out to a loop around it.
    /// </summary>
    private Frame FindStatementFrame()
    {
        for ( var frame = this; frame != null && frame.FrameType != FrameType.Method; frame = frame.Parent )
        {
            if ( frame.FrameType == FrameType.Statement )
                return frame;
        }

        return null;
    }

    public LabelTarget GetOrCreateLabel( string labelName )
    {
        var currentFrame = GetEnclosingFrame( FrameType.Method );

        if ( currentFrame.Labels.TryGetValue( labelName, out var label ) )
            return label;

        currentFrame.Labels[labelName] = label = Label( labelName );
        return label;
    }

    public LabelTarget GetOrCreateReturnLabel( Type returnType )
    {
        var currentFrame = GetEnclosingFrame( FrameType.Method );

        currentFrame.ReturnLabel ??= Label( returnType, "ReturnLabel" );

        if ( currentFrame.ReturnLabel.Type != returnType )
            throw new InvalidOperationException( $"Mismatched return types: Expected {currentFrame.ReturnLabel.Type}, found {returnType}." );

        return currentFrame.ReturnLabel;
    }

    internal Frame Method => GetEnclosingFrame( FrameType.Method );

    private Frame GetEnclosingFrame( FrameType frameType )
    {
        var currentFrame = this;
        while ( currentFrame != null )
        {
            if ( currentFrame.FrameType == frameType )
                return currentFrame;

            currentFrame = currentFrame.Parent;
        }

        throw new InvalidOperationException( $"No enclosing {frameType} frame found." );
    }
}
