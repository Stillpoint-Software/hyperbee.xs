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

        // What nothing in the scope declared is left to the scope around it
        if ( frame.FrameType != FrameType.Method )
            frame.Parent?.Undeclared.AddRange( frame.Undeclared );
    }

    /// <summary>
    /// Adds a variable that an expression introduces, such as "out var x" or "is int x".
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
    internal Expression SwitchValue { get; set; } // what the patterns of a switch are tested on
    internal List<ParameterExpression> Undeclared { get; } = [];
    internal List<ParameterExpression> Declared { get; } = [];
    public LabelTarget ContinueLabel { get; }
    public LabelTarget ReturnLabel { get; private set; }

    public Dictionary<string, LabelTarget> Labels { get; } = new();

    public Frame( FrameType frameType, Frame parent = null, LabelTarget breakLabel = null, LabelTarget continueLabel = null )
    {
        FrameType = frameType;
        Parent = parent;
        BreakLabel = breakLabel;
        ContinueLabel = continueLabel;
    }

    /// <summary>
    /// Forgets what belonged to the script before, when scripts are parsed into one scope.
    /// </summary>
    internal void StartScript()
    {
        ReturnLabel = null;
        Labels.Clear();
        Undeclared.Clear();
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
