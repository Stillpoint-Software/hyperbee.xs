using Hyperbee.XS.Core;
using Parlot;

namespace Hyperbee.XS;

public class SyntaxException : Exception
{
    public int Line { get; }
    public int Column { get; }
    public int Offset { get; }

    public string Buffer { get; }

    public SyntaxException( string message, Cursor cursor = null )
        : base( message )
    {
        if ( cursor == null )
            return;

        Line = cursor.Position.Line;
        Column = cursor.Position.Column;
        Offset = cursor.Position.Offset;
        Buffer = cursor.Buffer;
    }

    /// <summary>
    /// An error at a place that the parser has already read past.
    /// </summary>
    public SyntaxException( string message, Cursor cursor, int offset, Exception inner = null )
        : base( message, inner )
    {
        Buffer = cursor.Buffer;
        Offset = offset;

        var lineStart = offset == 0 ? 0 : Buffer.LastIndexOf( '\n', offset - 1 ) + 1;

        Line = Buffer.Take( lineStart ).Count( character => character == '\n' ) + 1;
        Column = offset - lineStart + 1;
    }

    /// <summary>
    /// The message without the place and the line of the script.
    /// </summary>
    internal string Text => base.Message;

    public override string Message
    {
        get
        {
            // ToString(): netstandard2.1 has no interpolated-string handler, so the
            // compiler lowers interpolation to string.Format and a span cannot be boxed.
            var sourceLine = BufferHelper.GetLine( Buffer, Offset, out var caret ).ToString();
            var caretLine = new string( ' ', caret ) + "^";

            return $"{base.Message}\n({Line} {Column})\n{sourceLine}\n{caretLine}";
        }
    }
}
