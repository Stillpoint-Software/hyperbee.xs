using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

public class RawStringParser : Parser<TextSpan>, ISeekable
{
    // Parse skips white space, then its Initial state fails on any char but a
    // quote: a raw string opens with three or more of them.
    private static readonly char[] Quote = ['"'];

    public bool CanSeek => true;
    public char[] ExpectedChars => Quote;
    public bool SkipWhitespace => true;

    // A raw string opens with three or more quotes and closes at the first
    // run of the same number of quotes. Shorter runs are content.
    public override bool Parse( ParseContext context, ref ParseResult<TextSpan> result )
    {
        context.EnterParser( this );

        var scanner = context.Scanner;
        var cursor = scanner.Cursor;
        var start = cursor.Position;

        scanner.SkipWhiteSpaceOrNewLine();

        var delimiterLength = 0;

        while ( cursor.Current == '"' )
        {
            delimiterLength++;
            cursor.Advance();
        }

        if ( delimiterLength >= 3 )
        {
            var begin = cursor.Position.Offset;
            var quoteRun = 0;

            while ( !cursor.Eof )
            {
                if ( cursor.Current != '"' )
                {
                    quoteRun = 0;
                    cursor.Advance();
                    continue;
                }

                quoteRun++;
                cursor.Advance();

                if ( quoteRun != delimiterLength )
                    continue;

                var end = cursor.Position.Offset;

                var decoded = Character.DecodeString(
                    new TextSpan( scanner.Buffer, begin, end - begin - delimiterLength )
                );

                result.Set( start.Offset, end, decoded );
                context.ExitParser( this );
                return true;
            }
        }

        cursor.ResetPosition( start );
        context.ExitParser( this );
        return false;
    }
}
