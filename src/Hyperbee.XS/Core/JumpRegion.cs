namespace Hyperbee.XS.Core;

/// <summary>
/// The parts of a script that a jump can't enter or leave freely.
/// </summary>
public enum JumpRegionKind
{
    Try,
    Catch,
    Condition,
    Finally,
    Enumerable
}

/// <summary>
/// What an expression of an async or enumerable block means for the code around it.
/// </summary>
public enum WaitKind
{
    /// <summary>Waits, as <c>await</c> does.</summary>
    Await,

    /// <summary>Gives an item, as <c>yield</c> does.</summary>
    Yield,

    /// <summary>An async block, which runs on its own.</summary>
    AsyncBlock,

    /// <summary>An enumerable block, which runs on its own.</summary>
    EnumerableBlock
}

// A try with its catches and its finally. An async or enumerable block runs one that waits in
// steps, so its catch and finally are ordinary code there, and jumps work.

internal sealed class JumpStatement( bool isAsync, bool isEnumerable )
{
    public bool IsOrdinary { get; private set; }

    public void AddWait( WaitKind kind )
    {
        if ( isEnumerable || isAsync && kind != WaitKind.Yield )
            IsOrdinary = true;
    }
}

internal sealed record JumpRegion( JumpRegionKind Kind, JumpRegion Outer, JumpStatement Statement )
{
    public static string FindMistake( JumpRegion from, JumpRegion to )
    {
        for ( var left = from; left != null && !IsInside( to, left ); left = left.Outer )
        {
            if ( left.Kind is JumpRegionKind.Enumerable or JumpRegionKind.Condition || left.Kind == JumpRegionKind.Finally && !left.Statement.IsOrdinary )
                return $"A jump can't leave {left.Name}.";
        }

        for ( var entered = to; entered != null && !IsInside( from, entered ); entered = entered.Outer )
        {
            if ( entered.Kind is not (JumpRegionKind.Catch or JumpRegionKind.Finally) || !entered.Statement.IsOrdinary )
                return $"A jump can't enter {entered.Name}.";
        }

        return null;
    }

    private static bool IsInside( JumpRegion region, JumpRegion outer )
    {
        for ( ; region != null; region = region.Outer )
        {
            if ( ReferenceEquals( region, outer ) )
                return true;
        }

        return false;
    }

    private string Name => Kind switch
    {
        JumpRegionKind.Try => "a try, a using or a foreach",
        JumpRegionKind.Catch => "a catch",
        JumpRegionKind.Condition => "the condition of a catch",
        JumpRegionKind.Finally => "a finally",
        _ => "an enumerable block"
    };
}

// To is where a break, a continue or a return goes. A goto has the name of a label instead, which
// can be read later.

internal sealed record Jump( int Offset, JumpRegion From, JumpRegion To, string Label = null, System.Linq.Expressions.Expression Goto = null );
