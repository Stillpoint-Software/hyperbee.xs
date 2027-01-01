using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Formatting;

/// <summary>
/// Spaces to put in the place of others.
/// </summary>
internal sealed record SpaceEdit( int Start, int End, string Text );

/// <summary>
/// Corrects the spaces at the start and at the end of the lines of a script. The brackets say how far a line
/// goes in. The line breaks, the spaces inside a line, text and comments stay as they are.
/// </summary>
internal sealed class ScriptFormatter
{
    // After the "}" of a block, these go on with the statement before

    private static readonly HashSet<string> Connectors = ["and", "as", "is", "or", "switch", "with"];

    private readonly record struct Line( int Start, int End );

    private readonly string _text;
    private readonly int _size;
    private readonly bool _usesSpaces;
    private readonly ScriptLexer _code;
    private readonly IReadOnlyList<Token> _tokens;
    private readonly List<Line> _lines = [];
    private readonly Dictionary<int, int> _indents = []; // the new width of each line
    private readonly Dictionary<int, int> _cases = []; // the first case of each block that has one
    private readonly System.Collections.BitArray _inside; // the places inside a text or a comment

    private ScriptFormatter( string text, ScriptLexer code, int size, bool usesSpaces )
    {
        _text = text;
        _code = code;
        _tokens = code.Tokens;
        _size = size;
        _usesSpaces = usesSpaces;
        _inside = new System.Collections.BitArray( text.Length + 1 );

        // The code in {x} is a part of the text around it

        foreach ( var (start, end) in code.Comments
            .Concat( _tokens.Where( token => token.Kind == TokenKind.Text ).Select( token => (token.Start, token.End) ) )
            .Concat( _tokens.Where( ( token, i ) => token.IsHole && token.Match > i ).Select( token => (token.Start, _tokens[token.Match].End) ) ) )
        {
            for ( var i = start + 1; i < end; i++ )
                _inside[i] = true;
        }

        for ( var start = 0; start <= text.Length; )
        {
            var length = text.AsSpan( start ).IndexOfAny( '\r', '\n' );
            var end = length < 0 ? text.Length : start + length;

            _lines.Add( new Line( start, end ) );
            start = end + (end + 1 < text.Length && text[end] == '\r' && text[end + 1] == '\n' ? 2 : 1);
        }
    }

    /// <summary>
    /// Finds what to change. There is nothing for a script with a bracket or a text that has no end, because
    /// nobody can tell how far its lines go in.
    /// </summary>
    /// <param name="text">The script.</param>
    /// <param name="size">How many spaces a step is, and a tab.</param>
    /// <param name="usesSpaces">Whether to write spaces, and not tabs.</param>
    public static IReadOnlyList<SpaceEdit> Format( string text, int size, bool usesSpaces )
    {
        var code = ScriptLexer.Read( text );

        if ( code.TooDeep != null || !code.IsClosed || HasLooseBracket( code ) )
            return [];

        var edits = new ScriptFormatter( text, code, Math.Clamp( size, 1, 16 ), usesSpaces ).FindEdits();

        return IsSameCode( text, code, Apply( text, edits ) ) ? edits : [];
    }

    public static string Apply( string text, IReadOnlyList<SpaceEdit> edits )
    {
        var result = new System.Text.StringBuilder();
        var at = 0;

        foreach ( var edit in edits )
        {
            result.Append( text, at, edit.Start - at ).Append( edit.Text );
            at = edit.End;
        }

        return result.Append( text, at, text.Length - at ).ToString();
    }

    private static bool HasLooseBracket( ScriptLexer code ) =>
        Enumerable.Range( 0, code.Tokens.Count ).Any( i => code.Tokens[i].Match < 0 && code.Tokens[i].Kind == TokenKind.Mark && code.TextOf( i ) is "(" or "[" or "{" or ")" or "]" or "}" );

    // The last word on it: each token and each comment has to be there, with the same text

    private static bool IsSameCode( string before, ScriptLexer codeBefore, string after )
    {
        var codeAfter = ScriptLexer.Read( after );

        return Parts( before, codeBefore ).SequenceEqual( Parts( after, codeAfter ) );

        static IEnumerable<string> Parts( string text, ScriptLexer code ) =>
            code.Tokens.Select( token => (token.Start, token.End) ).Concat( code.Comments ).Order().Select( part => text[part.Start..part.End] ).Append( $"{text.Count( c => c is '\n' )}" );
    }

    private List<SpaceEdit> FindEdits()
    {
        for ( var i = 0; i < _tokens.Count; i++ )
        {
            if ( IsCase( i ) )
                _cases.TryAdd( _tokens[i].Parent, i );
        }

        var edits = new List<SpaceEdit>();
        var next = 0; // the first token that starts on the line or after it

        for ( var i = 0; i < _lines.Count; i++ )
        {
            var (start, end) = _lines[i];
            var first = start;

            while ( first < end && _text[first] is ' ' or '\t' )
                first++;

            while ( next < _tokens.Count && _tokens[next].Start < first )
                next++;

            _indents[i] = Width( start, first );

            var isText = IsInside( start );

            if ( !isText && first == end )
            {
                if ( end > start )
                    edits.Add( new SpaceEdit( start, end, "" ) );

                continue;
            }

            if ( !isText && !IsHole( next ) )
            {
                var width = _indents[i] = FindIndent( i, next, isCode: next < _tokens.Count && _tokens[next].Start < end );
                var spaces = _usesSpaces ? new string( ' ', width ) : new string( '\t', width / _size ) + new string( ' ', width % _size );

                if ( !_text.AsSpan( start, first - start ).SequenceEqual( spaces ) )
                    edits.Add( new SpaceEdit( start, first, spaces ) );
            }

            var last = end;

            while ( last > first && _text[last - 1] is ' ' or '\t' )
                last--;

            if ( last < end && last > first && !IsInside( last ) && !IsInside( end ) )
                edits.Add( new SpaceEdit( last, end, "" ) );
        }

        return edits;
    }

    private int Width( int start, int end )
    {
        var width = 0;

        for ( var i = start; i < end; i++ )
            width += _text[i] == '\t' ? _size - width % _size : 1;

        return width;
    }

    // How far a line goes in, by its first token, or by the one after its comment

    private int FindIndent( int line, int token, bool isCode )
    {
        if ( token >= _tokens.Count )
            return 0;

        var parent = _tokens[token].Parent;

        if ( IsClosing( token ) )
        {
            // A comment above the end is still inside
            var open = _tokens[token].Match;
            return IndentAt( open ) + (isCode ? 0 : _size + (_cases.ContainsKey( open ) ? _size : 0));
        }

        var level = parent < 0 ? 0 : IndentAt( parent ) + _size;

        if ( _cases.TryGetValue( parent, out var first ) && first < token && !IsCase( token ) )
            level += _size;

        if ( token == 0 || token - 1 == parent )
            return level;

        // A block on a line of its own belongs to what is before it

        if ( _code.Is( token, "{" ) && !StartsStatement( token ) )
            return IndentAt( _tokens[token - 1].Match is >= 0 and { } match && match < token ? match : token - 1 );

        if ( StartsStatement( token ) && !IsLinedUp( token, parent ) )
            return level;

        // The rest of a statement keeps its distance to the start

        var from = LineOf( _tokens[FindStart( token, parent )].Start );
        var distance = _indents[line] - WidthBefore( from );

        if ( _code.Is( token, ";" ) )
            return _indents[from];

        return _indents[from] + (distance > 0 ? distance : _size);
    }

    // A block after "if ( a &&", with "b ) {" on the next line, belongs to the "if"

    private int IndentAt( int token ) =>
        _code.Is( token, "{" ) && token > 0 && _tokens[token - 1].Match is >= 0 and var match && match < token
            ? _indents[Math.Min( LineOf( _tokens[match].Start ), LineOf( _tokens[token].Start ) )]
            : _indents[LineOf( _tokens[token].Start )];

    private int WidthBefore( int line )
    {
        var end = _lines[line].Start;

        while ( end < _lines[line].End && _text[end] is ' ' or '\t' )
            end++;

        return Width( _lines[line].Start, end );
    }

    private int LineOf( int offset )
    {
        var (low, high) = (0, _lines.Count - 1);

        while ( low < high )
        {
            var middle = (low + high + 1) / 2;

            if ( _lines[middle].Start <= offset )
                low = middle;
            else
                high = middle - 1;
        }

        return low;
    }

    // F( a,
    //    b ) is lined up by hand

    private bool IsLinedUp( int token, int parent ) =>
        parent >= 0 && !_code.Is( parent, "{" ) && LineOf( _tokens[parent].Start ) == LineOf( _tokens[parent + 1].Start );

    // The first token of the statement or the item that a token is in

    private int FindStart( int token, int parent )
    {
        var start = token;

        do
            start = Previous( start );
        while ( start - 1 > parent && !StartsStatement( start ) );

        return start;
    }

    // The one before it between the same brackets

    private int Previous( int token ) => _tokens[token - 1] is { Match: >= 0 and var match } && match < token ? match : token - 1;

    private bool StartsStatement( int token )
    {
        var parent = _tokens[token].Parent;
        var before = token - 1;

        if ( before == parent || _code.Is( before, ";" ) )
            return true;

        if ( _code.Is( before, "," ) )
            return parent >= 0;

        if ( _code.Is( before, "}" ) )
            return IsBlock( parent ) && (_tokens[token].Kind != TokenKind.Mark || _code.Is( token, "{" )) && !Connectors.Contains( _code.TextOf( token ) );

        return _code.Is( before, ":" ) && IsBlock( parent ) && EndsLabel( before, parent );
    }

    private bool IsBlock( int parent ) => parent < 0 || _code.Is( parent, "{" );

    // "case 1:", "default:" and "again:", but not the ":" of "a ? b : c"

    private bool EndsLabel( int colon, int parent )
    {
        var start = colon;
        var choices = 0;

        while ( start - 1 > parent && !StartsStatement( start ) )
        {
            start = Previous( start );
            choices += _code.Is( start, "?" ) ? 1 : _code.Is( start, ":" ) ? -1 : 0;
        }

        return _code.Is( start, "case" ) ? choices <= 0 : start == colon - 1 && _tokens[start].Kind == TokenKind.Word;
    }

    private bool IsCase( int token ) =>
        (_code.Is( token, "case" ) || _code.Is( token, "default" ) && _code.Is( token + 1, ":" )) &&
        _code.Is( _tokens[token].Parent, "{" ) && !_tokens[_tokens[token].Parent].IsHole && StartsStatement( token );

    private bool IsClosing( int token ) => _tokens[token].Match >= 0 && _tokens[token].Match < token;

    // A line that starts inside a text or a comment has no spaces of its own

    private bool IsInside( int offset ) => _inside[offset];

    // Text can end with its line, right before a {x}

    private bool IsHole( int token ) => token < _tokens.Count && _tokens[token].IsHole;
}
