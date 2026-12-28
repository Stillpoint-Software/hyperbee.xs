using System.Linq.Expressions;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// The last thing to try where a value starts. It never matches. It keeps the name that no other
// parser knew, so that an error can show it. Text that no other parser could read is a mistake.

internal sealed class MissingNameParser( XsConfig config ) : Parser<Expression>, ISeekable
{
    private static readonly HashSet<string> Keywords =
    [
        "as", "break", "case", "catch", "checked", "const", "continue", "default", "do", "else", "finally", "goto", "if", "in", "is", "lock", "loop", "nameof", "new",
        "out", "ref", "return", "sizeof", "switch", "throw", "try", "typeof", "unchecked", "using", "var", "when", "while"
    ];

    public bool CanSeek => true;
    public char[] ExpectedChars { get; } = [.. SeekHints.IdentifierStart, '"', '\''];
    public bool SkipWhitespace => true;

    public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        var offset = cursor.Offset;

        if ( TextMistake.Find( cursor, offset ) is { } mistake )
            throw mistake;

        if ( context is XsContext xs && offset >= xs.Missing.Start )
        {
            var end = ReadName( context );
            var name = cursor.Buffer[offset..end];

            if ( name.Length > 0 && !IsKeyword( config, name ) )
                xs.Missing = ($"The name '{name}' does not exist.", offset, end);
        }

        cursor.ResetPosition( start );
        context.ExitParser( this );
        return false;
    }

    /// <summary>
    /// Reads "a.b" or "List&lt;Foo&gt;", and returns where it ends.
    /// </summary>
    internal static int ReadName( ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var end = cursor.Offset;

        while ( IdentifierReader.TryRead( cursor, out _ ) )
        {
            end = cursor.Offset;

            if ( !context.Scanner.ReadChar( '.' ) )
                break;
        }

        // The arguments of a type, which are names too

        var text = cursor.Buffer;
        var last = end;

        if ( end == cursor.Offset && end < text.Length && text[end] == '<' )
        {
            var depth = 0;

            do
            {
                depth += text[last] switch { '<' => 1, '>' => -1, _ => 0 };
                last++;
            } while ( depth > 0 && last < text.Length && (char.IsLetterOrDigit( text[last] ) || text[last] is '<' or '>' or ',' or ' ' or '.' or '_' or '?' or '[' or ']') );

            if ( depth == 0 )
                end = last;
        }

        return end;
    }

    // Some words mean something only after a value, so a label can have them as a name

    internal static bool CanBeLabel( string word ) =>
        word is "as" or "in" or "is" or "out" or "ref" or "when" || word is not ("true" or "false" or "null") && !Keywords.Contains( word );

    internal static bool IsKeyword( XsConfig config, string word ) => Keywords.Contains( word ) || config.Extensions.Any( extension => extension.Key == word );
}
