namespace Hyperbee.XS.Core;

/// <summary>
/// What a name that doesn't exist was probably meant to be.
/// </summary>
internal static class Suggestion
{
    /// <summary>
    /// The end of a message, as in " Did you mean 'Length'?", or an empty text when no name comes close.
    /// </summary>
    public static string For( string name, IEnumerable<string> candidates, int shortest = 3 ) =>
        Find( name, candidates, shortest ) is { } found ? $" Did you mean '{found}'?" : "";

    /// <summary>
    /// The name that comes closest. One with only another case is always close.
    /// </summary>
    /// <param name="name">The name in the script.</param>
    /// <param name="candidates">The names that exist, with the ones to prefer first.</param>
    /// <param name="shortest">How long a name has to be for one that differs in more than its case.</param>
    public static string Find( string name, IEnumerable<string> candidates, int shortest = 3 )
    {
        var limit = name.Length < shortest ? 0 : name.Length < 9 ? 1 : 2;

        string best = null;
        var bestDistance = limit + 1;

        foreach ( var candidate in candidates )
        {
            if ( candidate == name )
                continue;

            if ( string.Equals( candidate, name, StringComparison.OrdinalIgnoreCase ) )
                return candidate;

            if ( Math.Abs( candidate.Length - name.Length ) >= bestDistance || Distance( name, candidate ) is var distance && distance >= bestDistance )
                continue;

            (best, bestDistance) = (candidate, distance);
        }

        return best;
    }

    // How many letters to add, remove, change or swap with the next one

    private static int Distance( string from, string to )
    {
        var steps = new int[from.Length + 1, to.Length + 1];

        for ( var i = 0; i <= from.Length; i++ )
            steps[i, 0] = i;

        for ( var j = 0; j <= to.Length; j++ )
            steps[0, j] = j;

        for ( var i = 1; i <= from.Length; i++ )
        {
            for ( var j = 1; j <= to.Length; j++ )
            {
                var isSame = char.ToUpperInvariant( from[i - 1] ) == char.ToUpperInvariant( to[j - 1] );
                var least = Math.Min( Math.Min( steps[i - 1, j], steps[i, j - 1] ) + 1, steps[i - 1, j - 1] + (isSame ? 0 : 1) );

                if ( i > 1 && j > 1 && from[i - 1] == to[j - 2] && from[i - 2] == to[j - 1] )
                    least = Math.Min( least, steps[i - 2, j - 2] + 1 );

                steps[i, j] = least;
            }
        }

        return steps[from.Length, to.Length];
    }
}
