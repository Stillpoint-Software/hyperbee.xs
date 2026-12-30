using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Parlot;
using Parlot.Fluent;

namespace Hyperbee.XS.Core.Parsers;

internal static class StackGuard
{
    internal const string Message = "The script is nested too deeply.";

    // Each expression inside another one takes up to 35 KB of the stack. After 12 of them the parser goes on
    // in a thread with a stack of its own. The limits are below what the compilers of .NET and Hyperbee can
    // take on 1 MB, where an overflow would end the process.

    private const int LevelsOnCaller = 12;
    private const int MaxLevels = 800; // "if ( a ) { if ( b ) { ... } }" takes two, because a block is an expression too
    private const int MaxFunctions = 100;
    private const int StackSize = 24 << 20;

    // An overflow ends the process, and nothing can catch it. Parlot looks at the stack too, but only on
    // every 16th nested parser, and one block of a script needs too much stack for that.

    public static void ThrowIfDeep()
    {
        if ( !RuntimeHelpers.TryEnsureSufficientExecutionStack() )
            throw new ParseException( Message, TextPosition.Start );
    }

    /// <summary>
    /// Reads an expression, which can be inside other ones.
    /// </summary>
    public static bool ParseNested<T>( ParseContext context, NestedParse<T> parse, ref ParseResult<T> result )
    {
        ThrowIfDeep();

        if ( context is not XsContext xs )
            return parse( context, ref result );

        if ( xs.Nesting >= MaxLevels || xs.Scope.Depth > 0 && xs.Scope.Frame.FunctionDepth > MaxFunctions )
            throw new ParseException( Message, TextPosition.Start );

        xs.Nesting++;

        try
        {
            return xs.Nesting == LevelsOnCaller ? ParseOnThread( context, parse, ref result ) : parse( context, ref result );
        }
        finally
        {
            xs.Nesting--;
        }
    }

    private static bool ParseOnThread<T>( ParseContext context, NestedParse<T> parse, ref ParseResult<T> result )
    {
        (int Start, int End, T Value) read = default;
        var success = false;

        RunOnThread( () =>
        {
            var parsed = new ParseResult<T>();
            success = parse( context, ref parsed );
            read = (parsed.Start, parsed.End, parsed.Value);
        } );

        if ( success )
            result.Set( read.Start, read.End, read.Value );

        return success;
    }

    /// <summary>
    /// Runs something that calls itself for what is inside a tree, on another thread when the stack is nearly full.
    /// </summary>
    public static void Run( Action action )
    {
        if ( RuntimeHelpers.TryEnsureSufficientExecutionStack() )
            action();
        else
            RunOnThread( action );
    }

    private static void RunOnThread( Action action )
    {
        ExceptionDispatchInfo exception = null;

        var isChecked = CheckedMath.IsOn;
        var steps = NumberStep.Current;

        var thread = new Thread( () =>
        {
            using var math = CheckedMath.Set( isChecked );
            using var numbers = NumberStep.Set( steps );

            try
            {
                action();
            }
            catch ( Exception e )
            {
                exception = ExceptionDispatchInfo.Capture( e );
            }
        }, StackSize )
        { IsBackground = true, Name = "XS" };

        thread.Start();
        thread.Join();

        exception?.Throw();
    }
}

internal delegate bool NestedParse<T>( ParseContext context, ref ParseResult<T> result );
