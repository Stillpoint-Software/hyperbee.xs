using System.Text;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS.Core.Parsers;

// Reads @"C:\temp", where a backslash is only a backslash and "" is a quote.

internal sealed class VerbatimStringParser : Parser<string>, ISeekable
{
    // Parse reads "@". It skips no white space of its own.
    public bool CanSeek => true;
    public char[] ExpectedChars { get; } = ['@'];
    public bool SkipWhitespace => false;

    public VerbatimStringParser()
    {
        Name = "VerbatimString";
    }

    public override bool Parse( ParseContext context, ref ParseResult<string> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        if ( cursor.Current != '@' || cursor.PeekNext() != '"' )
        {
            context.ExitParser( this );
            return false;
        }

        cursor.Advance( 2 );

        var text = new StringBuilder();

        while ( true )
        {
            if ( cursor.Eof )
                throw new SyntaxException( "The string has no closing quote.", cursor );

            if ( cursor.Current == '"' )
            {
                cursor.Advance();

                if ( cursor.Eof || cursor.Current != '"' )
                    break;
            }

            text.Append( cursor.Current );
            cursor.Advance();
        }

        result.Set( start.Offset, cursor.Offset, text.ToString() );
        context.ExitParser( this );
        return true;
    }
}

public static partial class XsParsers
{
    internal static Parser<string> VerbatimString() => SkipWhiteSpace( new VerbatimStringParser() );
}
