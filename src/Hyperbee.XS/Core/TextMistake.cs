using Parlot;

namespace Hyperbee.XS.Core;

// Says what is wrong with text that can't be read. The parser only says that it found no text.

internal static class TextMistake
{
    /// <summary>
    /// The mistake in the text in quotes that starts at an offset, or null when there is none.
    /// </summary>
    public static SyntaxException Find( Cursor cursor, int offset )
    {
        var text = cursor.Buffer;

        if ( offset >= text.Length || text[offset] is not ('"' or '\'') )
            return null;

        var quote = text[offset];
        var length = 0;

        for ( var i = offset + 1; i < text.Length; i++, length++ )
        {
            if ( text[i] == quote )
            {
                return quote == '\'' && length != 1
                    ? new SyntaxException( "Single quotes hold one character. Text has double quotes.", cursor, offset )
                    : null;
            }

            if ( text[i] != '\\' )
                continue;

            var end = EndOfEscape( text, i );

            if ( end < 0 && i + 1 < text.Length )
                return UnknownEscape( cursor, i );

            i = end - 1;

            if ( end < 0 )
                break;
        }

        return new SyntaxException( "This text has no closing quote.", cursor, offset );
    }

    public static SyntaxException UnknownEscape( Cursor cursor, int offset ) =>
        new( $"'{cursor.Buffer.Substring( offset, 2 )}' is not an escape. A backslash in text is written twice.", cursor, offset );

    /// <summary>
    /// Where the escape at an offset ends, or -1 when it is not one.
    /// </summary>
    public static int EndOfEscape( string text, int offset )
    {
        var next = offset + 1;

        if ( next >= text.Length )
            return -1;

        if ( text[next] is not ('u' or 'x') )
            return "0abfnrtv'\"\\".Contains( text[next] ) ? next + 1 : -1;

        var digits = 0;

        while ( digits < 4 && next + 1 + digits < text.Length && Uri.IsHexDigit( text[next + 1 + digits] ) )
            digits++;

        return digits == 4 || digits > 0 && text[next] == 'x' ? next + 1 + digits : -1;
    }
}
