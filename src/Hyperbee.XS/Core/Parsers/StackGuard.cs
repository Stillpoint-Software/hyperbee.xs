using System.Runtime.CompilerServices;
using Parlot;

namespace Hyperbee.XS.Core.Parsers;

internal static class StackGuard
{
    internal const string Message = "The input is nested too deeply to be parsed on the remaining stack.";

    // An overflow ends the process, and nothing can catch it. Parlot looks at the stack too, but only on
    // every 16th nested parser, and one block of a script needs too much stack for that.

    public static void ThrowIfDeep()
    {
        if ( !RuntimeHelpers.TryEnsureSufficientExecutionStack() )
            throw new ParseException( Message, TextPosition.Start );
    }
}
