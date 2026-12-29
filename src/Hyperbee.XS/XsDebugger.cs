using System.Collections.ObjectModel;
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
    private readonly AsyncLocal<int> _depth = new();

    public List<Breakpoint> Breakpoints { get; set; }
    public DebuggerCallback Handler { private get; init; }

    /// <summary>
    /// Called when a function of the script starts and when it ends, also when it throws. This does not
    /// depend on <see cref="BreakMode"/>. An <c>async</c> function ends when it returns its task.
    /// </summary>
    public Action<FunctionCall> FunctionHandler { private get; set; }

    public BreakMode BreakMode { get; set; } = BreakMode.Call;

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

    internal void Break( StopPoint point, Dictionary<string, object> variables, DebugStop stop ) => Handler( new DebugBreak
    {
        Debugger = this,
        ScriptName = point.ScriptName,
        Line = point.Line,
        Column = point.Column,
        Variables = new ReadOnlyDictionary<string, object>( variables ),
        SourceLine = point.SourceLine,
        Stop = stop
    } );

    // The depth follows the flow of the script, so that functions that run side by side do not mix

    internal int EnterFunction( FunctionPoint point )
    {
        // Read once, because the host can set it to null at any time

        var handler = FunctionHandler;

        if ( handler == null )
            return 0;

        var depth = _depth.Value + 1;

        handler( point.CreateCall( FunctionCallKind.Enter, depth ) );
        _depth.Value = depth;

        return depth;
    }

    internal void ExitFunction( FunctionCall call )
    {
        _depth.Value = call.Depth - 1;
        FunctionHandler?.Invoke( call );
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
