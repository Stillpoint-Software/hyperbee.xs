namespace Hyperbee.XS.LanguageServer.Analysis;

// The numbers are those of the Language Server Protocol

internal enum ProblemSeverity
{
    Error = 1,
    Warning = 2
}

/// <summary>
/// Something wrong in a script, at the characters from <paramref name="Start"/> up to <paramref name="End"/>.
/// </summary>
internal sealed record Problem( int Start, int End, ProblemSeverity Severity, string Message );
