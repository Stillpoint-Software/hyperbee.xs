namespace Hyperbee.XS.Core;

/// <summary>
/// The parts of a script that a jump can't enter or leave freely.
/// </summary>
public enum JumpRegionKind
{
    Try,
    Catch,
    Finally,
    Enumerable
}

internal sealed record JumpRegion( JumpRegionKind Kind, JumpRegion Outer )
{
    // A block that waits or yields runs its catch and finally as ordinary code, so jumps work there

    public static string FindMistake( JumpRegion from, JumpRegion to, bool isResumable )
    {
        for ( var left = from; left != null && !IsInside( to, left ); left = left.Outer )
        {
            if ( left.Kind == JumpRegionKind.Enumerable || left.Kind == JumpRegionKind.Finally && !isResumable )
                return $"A jump can't leave {left.Name}.";
        }

        for ( var entered = to; entered != null && !IsInside( from, entered ); entered = entered.Outer )
        {
            if ( entered.Kind is JumpRegionKind.Try or JumpRegionKind.Enumerable || !isResumable )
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
        JumpRegionKind.Finally => "a finally",
        _ => "an enumerable block"
    };
}
