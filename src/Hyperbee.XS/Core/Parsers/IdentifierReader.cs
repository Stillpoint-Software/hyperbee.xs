using Parlot;

namespace Hyperbee.XS.Core.Parsers;

// Scanner.ReadIdentifier is obsolete in Parlot 2.x ("Should not be part of the
// Scanner"), and so is the ReadFirstThenOthers it delegated to ("Not
// optimized"): both took char predicates as delegates and advanced the cursor
// once per char. Parlot's own Parlot.Fluent.Identifier reads an identifier by
// counting the chars on the cursor's span first, then advancing once.
//
// The custom parsers here read an identifier mid-parse rather than composing
// Identifier as a sub-parser, which would add an EnterParser/ExitParser pair
// per read and put a node in the grammar graph. So they share this one copy of
// the counting sequence instead.
//
// Parlot's version searches the identifier-part chars with SearchValues on
// .NET 8 and above. Character._identifierPart is internal to Parlot, so the
// loop below is the one Parlot itself compiles for older targets. It is the
// same loop Parlot runs for the first 16 chars on every target, which covers
// nearly every identifier in a script.

internal static class IdentifierReader
{
    // Reads an identifier at the cursor and advances past it. Returns false and
    // leaves the cursor alone when the current char cannot start an identifier.
    public static bool TryRead( Cursor cursor, out ReadOnlySpan<char> identifier )
    {
        if ( !Character.IsIdentifierStart( cursor.Current ) )
        {
            identifier = default;
            return false;
        }

        var start = cursor.Offset;
        var span = cursor.Span;
        var size = 1;

        while ( size < span.Length && Character.IsIdentifierPart( span[size] ) )
        {
            size++;
        }

        // An identifier holds no new line, so the cursor's line and column
        // bookkeeping can be skipped. GetSpan is read after advancing, the way
        // Parlot does it, because advancing is what keeps the offset valid.
        cursor.AdvanceNoNewLines( size );

        identifier = cursor.GetSpan( start, size );
        return true;
    }

    public static bool TryRead( Cursor cursor ) => TryRead( cursor, out _ );
}
