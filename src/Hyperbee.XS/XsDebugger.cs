using System.Collections.ObjectModel;

namespace Hyperbee.XS;

public enum BreakMode
{
    None,
    Call, // debug()
    Statements
}

public struct DebugBreak
{
    public XsDebugger Debugger { get; init; }
    public int Line { get; init; }
    public int Column { get; init; }
    public string SourceLine { get; init; }
    public ReadOnlyDictionary<string, object> Variables { get; init; }
}

public class XsDebugger
{
    public List<Breakpoint> Breakpoints { get; set; }
    public DebuggerCallback Handler { private get; init; }

    public BreakMode BreakMode { get; set; } = BreakMode.Call;

    /// <summary>
    /// Whether the debugger stops at a position. A script asks this before every statement, and
    /// collects its variables only for a stop.
    /// </summary>
    public bool StopsAt( int line, int column ) =>
        BreakMode != BreakMode.None && Handler != null && (Breakpoints == null || AnyBreakpoint( line, column ));

    public bool TryBreak( int line, int column, Dictionary<string, object> variables, string sourceLine )
    {
        if ( !StopsAt( line, column ) )
            return false;

        var debugBreak = new DebugBreak
        {
            Debugger = this,
            Line = line,
            Column = column,
            Variables = new ReadOnlyDictionary<string, object>( variables ),
            SourceLine = sourceLine
        };

        Handler( debugBreak );
        return true;
    }

    private bool AnyBreakpoint( int line, int column )
    {
        // A loop, because this runs for every statement and a query allocates

        foreach ( var breakpoint in Breakpoints )
        {
            if ( breakpoint.Line == line && (breakpoint.Columns == null || breakpoint.Columns.Contain( column )) )
                return true;
        }

        return false;
    }

    public record Breakpoint( int Line, ColumnRange Columns = null );

    public record ColumnRange( int Start, int End )
    {
        internal bool Contain( int column ) => column >= Start && column <= End;
    }

    public delegate void DebuggerCallback( DebugBreak debugBreak );
}

