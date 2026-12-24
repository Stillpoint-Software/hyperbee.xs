using System.Reflection;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// Building an expression fails with a .NET error when its parts don't fit, such as a method that
// does not exist. That is a mistake in the script, so it is shown at the nearest place that is known.

internal static class ScriptError
{
    public static bool IsMistake( Exception exception ) => exception switch
    {
        SyntaxException syntax => syntax.Buffer == null,
        ObjectDisposedException => false,
        ArgumentException or InvalidOperationException or AmbiguousMatchException => true,
        NotSupportedException or InvalidCastException or FormatException or OverflowException => true,
        _ => false
    };

    public static SyntaxException At( ParseContext context, int offset, Exception exception )
    {
        var message = exception switch
        {
            SyntaxException syntax => syntax.Text,
            ArgumentException { ParamName: { } name } => exception.Message.Replace( $" (Parameter '{name}')", "" ),
            _ => exception.Message
        };

        return new SyntaxException( message, context.Scanner.Cursor, offset, exception is SyntaxException ? exception.InnerException : exception );
    }
}

internal sealed class ScriptErrorParser<T>( Parser<T> parser ) : Parser<T>, ISeekable
{
    public bool CanSeek => SeekHints.Of( parser ).CanSeek;
    public char[] ExpectedChars => SeekHints.Of( parser ).ExpectedChars;
    public bool SkipWhitespace => SeekHints.Of( parser ).SkipWhitespace;

    public override bool Parse( ParseContext context, ref ParseResult<T> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        var offset = cursor.Offset;
        bool isMatch;

        try
        {
            isMatch = parser.Parse( context, ref result );
        }
        catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
        {
            throw ScriptError.At( context, offset, exception );
        }

        if ( !isMatch )
            cursor.ResetPosition( start );

        context.ExitParser( this );
        return isMatch;
    }
}

public static partial class XsParsers
{
    internal static Parser<T> WithScriptErrors<T>( this Parser<T> parser ) => new ScriptErrorParser<T>( parser );
}
