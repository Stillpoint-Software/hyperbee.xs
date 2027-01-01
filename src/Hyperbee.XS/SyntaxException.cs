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
        : base( TypeText.Describe( message ) )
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
        : base( TypeText.Describe( message ), inner )
    {
        Buffer = cursor.Buffer;
        Offset = offset;

        (Line, Column) = SourceText.GetPosition( Buffer, offset );
    }

    /// <summary>
    /// Where the mistake is, for an error that is made without the script at hand. It still has no place, so
    /// another way to read the code can be tried. The parser that shows the error can use this one.
    /// </summary>
    internal int? Place { get; init; }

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

            // A tab stays a tab, so that the ^ is under its character at any tab width
            var caretLine = string.Concat( sourceLine.Take( caret ).Select( character => character == '\t' ? '\t' : ' ' ) ) + "^";

            return $"{base.Message}\n({Line} {Column})\n{sourceLine}\n{caretLine}";
        }
    }
}
