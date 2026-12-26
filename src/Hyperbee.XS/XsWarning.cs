namespace Hyperbee.XS;

/// <summary>
/// Something in a script that runs, but is probably a mistake.
/// </summary>
/// <param name="Message">What is wrong.</param>
/// <param name="Line">The line in the script, from 1.</param>
/// <param name="Column">The column in the line, from 1.</param>
/// <param name="SourceLine">The text of the line.</param>
public sealed record XsWarning( string Message, int Line, int Column, string SourceLine )
{
    public override string ToString() => $"({Line} {Column}) {Message}";
}
