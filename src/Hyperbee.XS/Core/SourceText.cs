using Hyperbee.XS.Core.Parsers;
using Parlot;

namespace Hyperbee.XS.Core;

// Reads past parts of a script without parsing them, for the places where what comes later decides
// how to parse what comes first.

internal static class SourceText
{
    public static (int Line, int Column) GetPosition( string text, int offset )
    {
        var lineStart = offset == 0 ? 0 : text.LastIndexOf( '\n', offset - 1 ) + 1;
        return (text.Take( lineStart ).Count( character => character == '\n' ) + 1, offset - lineStart + 1);
    }

    public static bool SkipIdentifier( ReadOnlySpan<char> text, ref int at )
    {
        if ( at >= text.Length || !Character.IsIdentifierStart( text[at] ) )
            return false;

        while ( at < text.Length && Character.IsIdentifierPart( text[at] ) )
            at++;

        return true;
    }

    /// <summary>
    /// Skips white space and comments.
    /// </summary>
    public static bool SkipSpace( ReadOnlySpan<char> text, ref int at )
    {
        var start = at;

        while ( at < text.Length )
        {
            var rest = text[at..];

            if ( Character.IsWhiteSpaceOrNewLine( rest[0] ) )
            {
                at++;
                continue;
            }

            var isLine = rest.StartsWith( "//" );

            if ( !isLine && !rest.StartsWith( "/*" ) )
                break;

            var size = isLine ? rest.IndexOf( '\n' ) : rest[2..].IndexOf( "*/" );

            if ( size < 0 )
            {
                at = text.Length;
                break;
            }

            at += isLine ? size + 1 : size + 4;
        }

        return at > start;
    }

    /// <summary>
    /// True for a ':' that is not part of the "::" in <c>config::name</c>.
    /// </summary>
    public static bool IsColon( ReadOnlySpan<char> text, int at ) => at < text.Length && text[at..] is [':', not ':', ..] or [':'];

    /// <summary>
    /// Skips an expression, up to the ',', ';', ':' or closing bracket that ends it. With
    /// <paramref name="toArrow"/>, a "=>" outside any brackets ends it too.
    /// </summary>
    public static int SkipExpression( ReadOnlySpan<char> text, int at, bool toArrow = false )
    {
        var depth = 0;
        var choices = 0; // how many "?" still wait for their ":"

        while ( at < text.Length )
        {
            // Before a name, because "$" can start one

            if ( SkipSpace( text, ref at ) || SkipString( text, ref at ) || SkipIdentifier( text, ref at ) )
                continue;

            switch ( text[at] )
            {
                case '(' or '[' or '{':
                    depth++;
                    break;

                case ')' or ']' or '}' when depth == 0:
                case ',' or ';' when depth == 0:
                case ':' when depth == 0 && choices == 0 && IsColon( text, at ):
                    return at;

                case ':' when !IsColon( text, at ):
                    at++;
                    break;

                case '?' when depth == 0 && text[at..] is ['?', '?', ..]:
                    at++;
                    break;

                case '?' when depth == 0 && text[at..] is not (['?', '.', < '0' or > '9', ..] or ['?', '[', ..]):
                    choices++;
                    break;

                case ':' when depth == 0:
                    choices--;
                    break;

                case ')' or ']' or '}':
                    depth--;
                    break;

                case '=' when toArrow && depth == 0 && text[at..].StartsWith( "=>" ):
                    return at;

                // The comma of "new Dictionary<string, int>()" does not end an argument
                case '<' when SkipTypeArguments( text, ref at ):
                    continue;
            }

            at++;
        }

        return at;
    }

    // "<" opens type arguments when a matching ">" is followed by something that can't be an
    // operand. C# settles "a < b, c > ( d )" the same way.

    private static bool SkipTypeArguments( ReadOnlySpan<char> text, ref int at )
    {
        var end = at;
        var depth = 0;
        var needsName = false;

        do
        {
            if ( end == text.Length )
                return false;

            var current = text[end];

            if ( Character.IsWhiteSpaceOrNewLine( current ) )
            {
                end++;
                continue;
            }

            if ( Character.IsIdentifierStart( current ) )
            {
                SkipIdentifier( text, ref end );
                needsName = false;
                continue;
            }

            if ( current == '(' && depth > 0 && SkipTupleType( text, ref end ) )
            {
                needsName = false;
                continue;
            }

            if ( needsName )
                return false;

            switch ( current )
            {
                case '<':
                    depth++;
                    needsName = true;
                    break;

                case '>':
                    depth--;
                    break;

                case ',' or '?' or '[' or ']':
                    break;

                case '.':
                    needsName = true;
                    break;

                default:
                    return false;
            }

            end++;
        } while ( depth > 0 );

        var next = end;
        SkipSpace( text, ref next );

        if ( next < text.Length && !"()[]{}:;,.?=!|&^".Contains( text[next] ) )
            return false;

        at = end;
        return true;
    }

    /// <summary>
    /// Finds the end of parentheses that have a ',' between them, which are those of a tuple or of the
    /// parameters of a lambda. White space after them is skipped too. The end is also given for
    /// parentheses without a ','.
    /// </summary>
    public static bool TrySkipTuple( ReadOnlySpan<char> text, out int end )
    {
        end = 0;

        if ( text.IsEmpty || text[0] != '(' )
            return false;

        var hasComma = false;

        for ( var at = 1; at < text.Length; at++ )
        {
            at = SkipExpression( text, at );

            if ( at == text.Length || text[at] is not (',' or ':' or ')') )
                return false;

            hasComma |= text[at] == ',';

            if ( text[at] != ')' )
                continue;

            end = at + 1;
            SkipSpace( text, ref end );
            return hasComma;
        }

        return false;
    }

    /// <summary>
    /// Skips the type of a tuple, such as ( int, List&lt;string&gt; ), without checking its names.
    /// </summary>
    public static bool SkipTupleType( ReadOnlySpan<char> text, ref int at )
    {
        if ( at >= text.Length || text[at] != '(' )
            return false;

        var end = at;
        var count = 0;

        do
        {
            end++;
            SkipSpace( text, ref end );

            if ( !SkipType( text, ref end ) )
                return false;

            count++;
            SkipIdentifier( text, ref end );
            SkipSpace( text, ref end );
        } while ( end < text.Length && text[end] == ',' );

        if ( count < 2 || end == text.Length || text[end] != ')' )
            return false;

        at = end + 1;
        return true;
    }

    // Skips the white space after the type too

    public static bool SkipType( ReadOnlySpan<char> text, ref int at )
    {
        StackGuard.ThrowIfDeep();

        if ( !SkipTupleType( text, ref at ) )
        {
            do
            {
                if ( !SkipIdentifier( text, ref at ) )
                    return false;
            } while ( at < text.Length && text[at] == '.' && at++ >= 0 );

            SkipSpace( text, ref at );

            if ( at < text.Length && text[at] == '<' )
            {
                do
                {
                    at++;
                    SkipSpace( text, ref at );

                    if ( !SkipType( text, ref at ) )
                        return false;
                } while ( at < text.Length && text[at] == ',' );

                if ( at == text.Length || text[at] != '>' )
                    return false;

                at++;
            }
        }

        // int?, int[], int[,]

        SkipSpace( text, ref at );

        if ( at < text.Length && text[at] == '?' )
        {
            at++;
            SkipSpace( text, ref at );
        }

        while ( at < text.Length && text[at] == '[' )
        {
            do
            {
                at++;
                SkipSpace( text, ref at );
            } while ( at < text.Length && text[at] == ',' );

            if ( at == text.Length || text[at] != ']' )
                return false;

            at++;
            SkipSpace( text, ref at );
        }

        return true;
    }

    /// <summary>
    /// Skips the "&lt;T&gt;" after the name of a function, and the white space after it.
    /// </summary>
    public static void SkipTypeParameters( ReadOnlySpan<char> text, ref int at )
    {
        var end = at;

        if ( end >= text.Length || text[end] != '<' )
            return;

        do
        {
            end++;
            SkipSpace( text, ref end );

            if ( !SkipType( text, ref end ) )
                return;
        } while ( end < text.Length && text[end] == ',' );

        if ( end == text.Length || text[end] != '>' )
            return;

        at = end + 1;
        SkipSpace( text, ref at );
    }

    public static bool SkipString( ReadOnlySpan<char> text, ref int at )
    {
        var rest = text[at..];

        if ( rest[0] == '\'' )
        {
            at = SkipQuoted( text, at + 1, '\'', isVerbatim: false, hasHoles: false );
            return true;
        }

        if ( rest.StartsWith( "\"\"\"" ) )
        {
            var size = 3;

            while ( size < rest.Length && rest[size] == '"' )
                size++;

            var end = rest[size..].IndexOf( rest[..size] );
            at = end < 0 ? text.Length : at + size + end + size;
            return true;
        }

        if ( rest.StartsWith( "::" ) )
            return SkipPattern( text, ref at );

        var prefix = rest[0] == '"' ? 1
            : rest.StartsWith( "$\"" ) || rest.StartsWith( "@\"" ) ? 2
            : rest.StartsWith( "$@\"" ) || rest.StartsWith( "@$\"" ) ? 3
            : 0;

        if ( prefix == 0 )
            return false;

        var opening = rest[..prefix];
        at = SkipQuoted( text, at + prefix, '"', opening.IndexOf( '@' ) >= 0, opening.IndexOf( '$' ) >= 0 );
        return true;
    }

    // The ::/a:b/ of a regex or a json path

    private static bool SkipPattern( ReadOnlySpan<char> text, ref int at )
    {
        var start = at + 2;

        while ( start < text.Length && char.IsWhiteSpace( text[start] ) )
            start++;

        if ( start == text.Length || text[start] != '/' || start + 1 < text.Length && text[start + 1] is '/' or '*' )
            return false;

        at = SkipQuoted( text, start + 1, '/', isVerbatim: false, hasHoles: false );
        return true;
    }

    private static int SkipQuoted( ReadOnlySpan<char> text, int at, char quote, bool isVerbatim, bool hasHoles )
    {
        while ( at < text.Length )
        {
            var current = text[at];
            var isDoubled = at + 1 < text.Length && text[at + 1] == current;

            if ( current == quote && !(isVerbatim && isDoubled) )
                return at + 1;

            if ( hasHoles && current == '{' && !isDoubled )
            {
                at = SkipHole( text, at + 1 );
                continue;
            }

            at += current == '\\' && !isVerbatim || current == quote || hasHoles && current is '{' or '}' && isDoubled ? 2 : 1;
        }

        return text.Length;
    }

    private static int SkipHole( ReadOnlySpan<char> text, int at )
    {
        at = SkipExpression( text, at );

        // {value,10:N2}
        while ( at < text.Length && text[at] is not ('}' or '"') )
            at++;

        return at < text.Length && text[at] == '}' ? at + 1 : at;
    }
}
