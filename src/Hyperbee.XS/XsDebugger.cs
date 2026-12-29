using System.Collections.ObjectModel;
using System.Linq.Expressions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS;

public enum BreakMode
{
    None,
    Call, // debug()
    Statements
}

/// <summary>
/// A stop of a script, which goes on when the handler returns.
/// </summary>
public struct DebugBreak
{
    public XsDebugger Debugger { get; init; }

    /// <summary>
    /// The name that the host gave the script, or null.
    /// </summary>
    public string ScriptName { get; init; }

    public int Line { get; init; }
    public int Column { get; init; }
    public string SourceLine { get; init; }
    public ReadOnlyDictionary<string, object> Variables { get; init; }

    /// <summary>
    /// The variables as the script declares them, with their types. A host that puts them into a
    /// <see cref="ParseScope"/> can parse code that uses them.
    /// </summary>
    public readonly IReadOnlyDictionary<string, ParameterExpression> VariableDefinitions => Stop?.Variables ?? EmptyDefinitions;

    /// <summary>
    /// Where the script stopped, with the calls that led there. Null without <see cref="XsDebugger.TrackCalls"/>.
    /// </summary>
    public DebugFrame Frame { get; init; }

    private static readonly IReadOnlyDictionary<string, ParameterExpression> EmptyDefinitions = new Dictionary<string, ParameterExpression>();

    internal DebugStop Stop { get; init; }

    /// <summary>
    /// Changes a variable. The script goes on with the new value.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// There is no such variable, it is a <c>const</c> or a <c>using</c> variable, or it can't have the value.
    /// </exception>
    /// <exception cref="InvalidOperationException">The script is not stopped any more.</exception>
    public readonly void SetVariable( string name, object value )
    {
        if ( Stop == null )
            throw new InvalidOperationException( "A variable can only be changed while the script is stopped." );

        Stop.SetVariable( name, value );
    }
}

/// <summary>
/// A place where a script can stop.
/// </summary>
/// <param name="ScriptName">The name that the host gave the script, or null.</param>
/// <param name="Line">The line in the script, from 1.</param>
/// <param name="Column">The column in the line, from 1.</param>
public readonly record struct DebugLocation( string ScriptName, int Line, int Column );

/// <summary>
/// A function of a script that is running, and the statement that it is at.
/// </summary>
public sealed class DebugFrame
{
    private static long _lastId;

    /// <summary>
    /// The same for every statement of one call, and different for each call.
    /// </summary>
    public long Id { get; }

    /// <summary>
    /// The variable that the function was assigned to, or null for the script itself and for a function without a name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The name that the host gave the script, or null.
    /// </summary>
    public string ScriptName { get; }

    /// <summary>
    /// The line of the statement that runs, or of the start of the function before its first statement.
    /// </summary>
    public int Line { get; }
    public int Column { get; }

    /// <summary>
    /// 0 for the script itself, 1 for a function that it calls, and so on.
    /// </summary>
    public int Depth { get; }

    /// <summary>
    /// The function that made the call, at the statement with the call. Null for the script itself.
    /// </summary>
    public DebugFrame Caller { get; }

    private DebugFrame( long id, string name, string scriptName, int line, int column, int depth, DebugFrame caller )
    {
        Id = id;
        Name = name;
        ScriptName = scriptName;
        Line = line;
        Column = column;
        Depth = depth;
        Caller = caller;
    }

    internal static DebugFrame Call( FunctionPoint point, DebugFrame caller ) =>
        new( Interlocked.Increment( ref _lastId ), point.Name, point.ScriptName, point.Line, point.Column, (caller?.Depth ?? 0) + 1, caller );

    internal static DebugFrame At( StopPoint point, DebugFrame current ) => current == null
        ? new( Interlocked.Increment( ref _lastId ), null, point.ScriptName, point.Line, point.Column, 0, null )
        : new( current.Id, current.Name, point.ScriptName, point.Line, point.Column, current.Depth, current.Caller );
}

public enum FunctionCallKind
{
    Enter,
    Exit
}

/// <summary>
/// The start or the end of a call to a function of a script.
/// </summary>
public sealed record FunctionCall
{
    public XsDebugger Debugger { get; init; }
    public FunctionCallKind Kind { get; init; }

    /// <summary>
    /// The variable that the function was assigned to, or null for a function without a name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// The name that the host gave the script, or null.
    /// </summary>
    public string ScriptName { get; init; }

    public int Line { get; init; }
    public int Column { get; init; }

    /// <summary>
    /// 1 for a function that the script calls, 2 for one that this function calls, and so on.
    /// </summary>
    public int Depth { get; init; }
}

/// <summary>
/// Stops a script for the host. The script asks for the mode, the breakpoints and the handlers while
/// it runs, so all of them can change after the script is parsed.
/// </summary>
public class XsDebugger
{
    // It follows the flow of the script, so that functions that run side by side do not mix. A frame
    // never changes, because the flows share the one that they start from.
    private readonly AsyncLocal<DebugFrame> _frame = new();

    public List<Breakpoint> Breakpoints { get; set; }
    public DebuggerCallback Handler { private get; init; }

    /// <summary>
    /// Called when a function of the script starts and when it ends, also when it throws. This does not
    /// depend on <see cref="BreakMode"/>. An <c>async</c> function ends when it returns its task.
    /// </summary>
    public Action<FunctionCall> FunctionHandler { private get; set; }

    public BreakMode BreakMode { get; set; } = BreakMode.Call;

    /// <summary>
    /// Asked at each statement without a breakpoint in <see cref="BreakMode.Statements"/>, and the script stops
    /// there when it returns true. It runs before the variables are collected, so that a host can step over
    /// code that runs long. The callers of the frame are there with <see cref="TrackCalls"/> only.
    /// </summary>
    public Func<DebugFrame, bool> StopCondition { private get; set; }

    /// <summary>
    /// Keeps the statement that each running function is at, for <see cref="DebugBreak.Frame"/>. Every statement
    /// takes a little time and memory for it, but no variables are collected.
    /// </summary>
    public bool TrackCalls { get; init; }

    /// <summary>
    /// The function that runs now, or null without <see cref="TrackCalls"/>. It belongs to the thread, or to the
    /// async code, that asks.
    /// </summary>
    public DebugFrame CurrentFrame => TrackCalls ? _frame.Value : null;

    /// <summary>
    /// Gets each place where a script that is parsed with this debugger can stop. Null for none.
    /// </summary>
    public ISet<DebugLocation> Locations { get; init; }

    public bool TryBreak( int line, int column, Dictionary<string, object> variables, string sourceLine )
    {
        if ( BreakMode == BreakMode.None || !StopsAt( null, line, column ) )
            return false;

        Handler( new DebugBreak
        {
            Debugger = this,
            Line = line,
            Column = column,
            Variables = new ReadOnlyDictionary<string, object>( variables ),
            SourceLine = sourceLine
        } );

        return true;
    }

    internal bool StopsAt( string scriptName, int line, int column )
    {
        if ( Handler == null )
            return false;

        // Read once, because the host can set it to null at any time

        var breakpoints = Breakpoints;

        if ( breakpoints == null )
            return true;

        // A loop, because this runs for every statement and a query allocates

        foreach ( var breakpoint in breakpoints )
        {
            if ( breakpoint.Line == line &&
                 (breakpoint.Columns == null || breakpoint.Columns.Contain( column )) &&
                 (breakpoint.ScriptName == null || breakpoint.ScriptName == scriptName) )
            {
                return true;
            }
        }

        return false;
    }

    internal bool StopsAtStatement( StopPoint point )
    {
        var frame = TrackCalls ? _frame.Value = DebugFrame.At( point, _frame.Value ) : null;

        if ( BreakMode != BreakMode.Statements || Handler == null )
            return false;

        return StopsAt( point.ScriptName, point.Line, point.Column ) ||
            (StopCondition is { } condition && condition( frame ?? DebugFrame.At( point, null ) ));
    }

    // Beside breakpoints, a call stops the script also where no breakpoint is. Without them, the script
    // stops at the statement that the call is in.

    internal bool StopsAtCall( StopPoint point ) => BreakMode switch
    {
        BreakMode.Call => StopsAt( point.ScriptName, point.Line, point.Column ),
        BreakMode.Statements => Handler != null && Breakpoints != null,
        _ => false
    };

    internal void Break( StopPoint point, Dictionary<string, object> variables, DebugStop stop ) => Handler( new DebugBreak
    {
        Debugger = this,
        ScriptName = point.ScriptName,
        Line = point.Line,
        Column = point.Column,
        Variables = new ReadOnlyDictionary<string, object>( variables ),
        SourceLine = point.SourceLine,
        Frame = CurrentFrame,
        Stop = stop
    } );

    internal int EnterFunction( FunctionPoint point )
    {
        // Read once, because the host can set it to null at any time

        var handler = FunctionHandler;

        if ( handler == null && !TrackCalls )
            return 0;

        var frame = DebugFrame.Call( point, _frame.Value );

        handler?.Invoke( point.CreateCall( FunctionCallKind.Enter, frame.Depth ) );
        _frame.Value = frame;

        return frame.Depth;
    }

    internal void ExitFunction( FunctionPoint point, int depth )
    {
        var frame = _frame.Value;

        while ( frame != null && frame.Depth >= depth )
            frame = frame.Caller;

        _frame.Value = frame;
        FunctionHandler?.Invoke( point.CreateCall( FunctionCallKind.Exit, depth ) );
    }

    /// <summary>
    /// A place to stop. Without <see cref="ScriptName"/> it counts for every script.
    /// </summary>
    public record Breakpoint( int Line, ColumnRange Columns = null )
    {
        /// <summary>
        /// The only script to stop in, by the name that the host gave it.
        /// </summary>
        public string ScriptName { get; init; }
    }

    public record ColumnRange( int Start, int End )
    {
        internal bool Contain( int column ) => column >= Start && column <= End;
    }

    public delegate void DebuggerCallback( DebugBreak debugBreak );
}
