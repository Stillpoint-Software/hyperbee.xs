namespace Hyperbee.XS;

/// <summary>
/// Options for <see cref="XsParser.Compile{TDelegate}(string, IReadOnlyList{string}, XsCompileOptions)"/>.
/// </summary>
public sealed record XsCompileOptions
{
    /// <summary>
    /// Lets the host stop the script while it runs. The delegate must have one
    /// <see cref="CancellationToken"/> parameter, and the script throws an
    /// <see cref="OperationCanceledException"/> soon after that token is cancelled.
    /// </summary>
    /// <remarks>
    /// The script checks the token on every pass of a loop, on entry to every function, and at
    /// every <c>goto</c> and <c>catch</c>. It cannot stop a call into other .NET code, unless the
    /// script passes the token to that call. This is for scripts that run too long, and does not
    /// make it safe to run a hostile one.
    /// </remarks>
    public bool Interruptible { get; init; }

    /// <summary>
    /// The debugger the script reports to.
    /// </summary>
    public XsDebugger Debugger { get; init; }

    /// <summary>
    /// A name for the script, which the debugger reports at a stop and compares with
    /// <see cref="XsDebugger.Breakpoint.ScriptName"/>.
    /// </summary>
    public string ScriptName { get; init; }

    /// <summary>
    /// The name of the assembly that the script will be saved to, or null when it only runs. The
    /// types of its anonymous objects go there, when the host calls <see cref="Core.AnonymousTypes.Save"/>.
    /// </summary>
    public string AssemblyName { get; init; }

    /// <summary>
    /// A list that gets a warning for each piece of the script that runs, but is probably a mistake.
    /// Null for none.
    /// </summary>
    public ICollection<XsWarning> Warnings { get; init; }

    // Gets the places of the names, for an editor. Null for none.
    internal Core.NameCollector Names { get; init; }

    /// <summary>
    /// Stops the parse. To stop the script itself, use <see cref="Interruptible"/>.
    /// </summary>
    public CancellationToken ParseCancellation { get; init; }
}
