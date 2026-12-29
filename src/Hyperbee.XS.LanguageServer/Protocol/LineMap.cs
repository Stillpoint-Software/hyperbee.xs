using System.Text.Json.Nodes;

namespace Hyperbee.XS.LanguageServer.Protocol;

/// <summary>
/// Turns an offset in a text into a line and a character, both from 0, and back. A character is a
/// UTF-16 one, as in .NET.
/// </summary>
internal sealed class LineMap
{
    private readonly List<int> _starts = [0];
    private readonly string _text;

    public LineMap( string text )
    {
        _text = text;

        for ( var i = 0; i < text.Length; i++ )
        {
            if ( text[i] == '\n' || text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n') )
                _starts.Add( i + 1 );
        }
    }

    public JsonObject ToRange( int start, int end ) => new() { ["start"] = ToPosition( start ), ["end"] = ToPosition( end ) };

    private JsonObject ToPosition( int offset )
    {
        var line = _starts.BinarySearch( offset );

        if ( line < 0 )
            line = ~line - 1;

        return new JsonObject { ["line"] = line, ["character"] = offset - _starts[line] };
    }

    public int ToOffset( int line, int character )
    {
        if ( line >= _starts.Count )
            return _text.Length;

        var end = line + 1 < _starts.Count ? _starts[line + 1] : _text.Length;

        return Math.Clamp( _starts[line] + character, _starts[line], end );
    }
}
