namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Where a breakpoint belongs. The language server uses this file too, so that the editor and the debugger agree.
/// </summary>
internal static class BreakpointPlace
{
    /// <summary>
    /// Finds the first statement on a line, or else the next one below it. Lines and columns count from 1.
    /// </summary>
    /// <param name="locations">The places where the script can stop.</param>
    /// <param name="line">The line of the breakpoint.</param>
    /// <param name="column">Where to start on the line, or null for the first statement on it.</param>
    /// <returns>The place, or null when no statement starts there or below.</returns>
    public static DebugLocation? Find( IEnumerable<DebugLocation> locations, int line, int? column = null )
    {
        var place = locations
            .Where( location => location.Line > line || (location.Line == line && location.Column >= (column ?? 1)) )
            .OrderBy( location => location.Line )
            .ThenBy( location => location.Column )
            .Select( location => (DebugLocation?) location )
            .FirstOrDefault();

        return place ?? (column > 1 ? Find( locations, line ) : null);
    }
}
