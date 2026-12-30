using System.Globalization;
using Parlot;

namespace Hyperbee.XS.Core;

// A name such as "café" stops the parser in many places, and each of them says what it expected there.
// So a script that was refused is looked at again, for a character that only text and comments can have.

internal static class UnknownCharacter
{
    /// <summary>
    /// The error for the character that stopped the parser, or null when something else did.
    /// </summary>
    public static SyntaxException Find( Cursor cursor, SyntaxException mistake )
    {
        var text = cursor.Buffer;

        // One with an error of .NET is about a value that was read

        if ( mistake.Buffer != text || mistake.InnerException != null || FindFrom( text, mistake.Offset ) is not { } at )
            return null;

        // The mark of an accent belongs to the letter before it

        var isMark = CharUnicodeInfo.GetUnicodeCategory( text, at ) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
        var start = isMark && at > 0 ? at - 1 : at;
        var character = StringInfo.GetNextTextElement( text, start );

        if ( IsOther( mistake.Text, text[Math.Min( mistake.Offset, start )..start], character ) )
            return null;

        return new SyntaxException( isMark || char.IsLetterOrDigit( text, at )
            ? $"'{character}' can't be in a name. A name has the letters a to z and A to Z, digits and '_'."
            : $"XS has no '{character}'.", cursor, start );
    }

    // "nosuch + é" has another mistake before the "é", and "café" doesn't

    private static bool IsOther( string message, string before, string character )
    {
        var isAboutWord = message.Contains( "does not exist." ) || message.StartsWith( "XS has no " ) || message.Contains( "is one of the extensions of XS" );

        return isAboutWord && !message.Contains( character ) && !before.All( Character.IsIdentifierPart );
    }

    // The first one in the rest of the statement, outside text and comments

    private static int? FindFrom( string text, int at )
    {
        var depth = 0;

        while ( at < text.Length )
        {
            if ( SourceText.SkipSpace( text, ref at ) || SourceText.SkipString( text, ref at ) )
                continue;

            switch ( text[at] )
            {
                case ';' or '\\' or '`':
                case ':' when text.AsSpan( at ).StartsWith( "::" ): // a pattern of an extension
                case '}' when depth == 0: // the text after a hole
                    return null;

                case '{':
                    depth++;
                    break;

                case '}':
                    depth--;
                    break;

                case > '\x7f':
                    return char.IsWhiteSpace( text[at] ) || char.IsControl( text[at] ) ? null : at;
            }

            at++;
        }

        return null;
    }
}
