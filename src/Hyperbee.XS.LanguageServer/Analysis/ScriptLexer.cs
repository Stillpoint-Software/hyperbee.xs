namespace Hyperbee.XS.LanguageServer.Analysis;

internal enum TokenKind
{
    Word,
    Number,
    Text,
    Mark
}

/// <summary>
/// What the end of a text is inside of.
/// </summary>
internal enum TextPlace
{
    Code,
    Comment,
    Text,
    Format // of a value in a string, as in {x:N2}
}

/// <param name="Kind">What it is.</param>
/// <param name="Start">Where it starts.</param>
/// <param name="End">Where it ends.</param>
/// <param name="Parent">The index of the bracket around it, or -1.</param>
internal sealed record Token( TokenKind Kind, int Start, int End, int Parent )
{
    /// <summary>
    /// For a bracket, the index of the one that belongs to it, or -1 when there is none.
    /// </summary>
    public int Match { get; set; } = -1;

    /// <summary>
    /// True for the braces around a value in a string.
    /// </summary>
    public bool IsHole { get; init; }
}

/// <summary>
/// Splits a script into words, numbers, text and marks. It takes any text, also when it is cut off
/// or wrong, and says what is still open at the end. The parser can do neither.
/// </summary>
internal sealed class ScriptLexer
{
    private readonly record struct Opening( char Bracket, int Token, string Quote = "", bool IsVerbatim = false )
    {
        public bool IsText => Bracket == '\0';
        public bool IsHole => Bracket == '$';
    }

    private readonly string _text;
    private readonly List<Token> _tokens = [];
    private readonly List<(int Start, int End)> _comments = [];
    private readonly Stack<Opening> _open = new();
    private int _at;

    public IReadOnlyList<Token> Tokens => _tokens;
    public IReadOnlyList<(int Start, int End)> Comments => _comments;

    /// <summary>
    /// Whether each bracket and each text has its end.
    /// </summary>
    public bool IsClosed => _open.Count == 0 && Place == TextPlace.Code;
    public TextPlace Place { get; private set; } = TextPlace.Code;

    /// <summary>
    /// The first bracket that is inside of <see cref="MaxDepth"/> others, or null. The parser can run out of
    /// stack on such code, and nothing can catch that.
    /// </summary>
    public Token? TooDeep { get; private set; }

    public const int MaxDepth = 1000;

    private ScriptLexer( string text ) => _text = text;

    public static ScriptLexer Read( string text )
    {
        var lexer = new ScriptLexer( text );

        while ( lexer._at < text.Length )
        {
            if ( lexer._open.TryPeek( out var open ) && open.IsText )
                lexer.ReadText( open );
            else
                lexer.ReadCode();
        }

        if ( lexer._open.TryPeek( out var last ) && last.IsText )
            lexer.Place = TextPlace.Text;

        return lexer;
    }

    /// <summary>
    /// What closes everything that is open at the end.
    /// </summary>
    public string Closing => Close( _ => "" );

    /// <summary>
    /// The same, with more code at the end of each block. A block is known by where it starts.
    /// </summary>
    public string Close( Func<int, string> endOfBlock ) => string.Concat( _open.Select( open => open switch
    {
        { IsText: true } => open.Quote,
        { Bracket: '(' } => ")",
        { Bracket: '[' } => "]",
        { Bracket: '{' } => $";{endOfBlock( _tokens[open.Token].Start )}}}",
        _ => "}"
    } ) );

    public string TextOf( int token ) => token < 0 || token >= _tokens.Count ? "" : _text[_tokens[token].Start.._tokens[token].End];

    public bool Is( int token, string text ) =>
        token >= 0 && token < _tokens.Count && _tokens[token].Kind is TokenKind.Mark or TokenKind.Word && _text.AsSpan( _tokens[token].Start, _tokens[token].End - _tokens[token].Start ).SequenceEqual( text );

    private string Rest( int size ) => _text.Substring( _at, Math.Min( size, _text.Length - _at ) );

    private bool StartsWith( string text ) => string.CompareOrdinal( _text, _at, text, 0, text.Length ) == 0;

    private void Add( TokenKind kind, int end, bool isHole = false )
    {
        _tokens.Add( new Token( kind, _at, end, Parent ) { IsHole = isHole } );
        _at = end;
    }

    private int Parent => _open.FirstOrDefault( open => !open.IsText, new Opening( '\0', -1 ) ).Token;

    private void ReadCode()
    {
        var current = _text[_at];

        if ( char.IsWhiteSpace( current ) )
        {
            _at++;
        }
        else if ( StartsWith( "//" ) )
        {
            ReadComment( _text.IndexOf( '\n', _at ), 0 );
        }
        else if ( StartsWith( "/*" ) )
        {
            ReadComment( _text.IndexOf( "*/", _at + 2, StringComparison.Ordinal ), 2 );
        }
        else if ( IsWordStart( current ) && !StartsWith( "$\"" ) && !StartsWith( "$@\"" ) )
        {
            var end = _at + 1;

            while ( end < _text.Length && IsWordPart( _text[end] ) )
                end++;

            Add( TokenKind.Word, end );
        }
        else if ( char.IsAsciiDigit( current ) || current == '.' && _at + 1 < _text.Length && char.IsAsciiDigit( _text[_at + 1] ) )
        {
            Add( TokenKind.Number, EndOfNumber() );
        }
        else if ( StartsWith( "\"\"\"" ) )
        {
            var size = _text.AsSpan( _at ).IndexOfAnyExcept( '"' );
            size = size < 0 ? _text.Length - _at : size;

            var end = _text.IndexOf( new string( '"', size ), _at + size, StringComparison.Ordinal );

            if ( end < 0 )
                Place = TextPlace.Text;

            Add( TokenKind.Text, end < 0 ? _text.Length : end + size );
        }
        else if ( FindOpeningQuote() is { Length: > 0 } opening )
        {
            var hasHoles = opening[0] == '`' || opening.Contains( '$' );
            var isVerbatim = opening.Contains( '@' );
            var quote = opening[^1..];

            if ( hasHoles )
            {
                Add( TokenKind.Text, _at + opening.Length );
                _open.Push( new Opening( '\0', -1, quote, isVerbatim ) );
            }
            else
            {
                var end = EndOfText( _at + opening.Length, quote[0], isVerbatim );

                if ( end < 0 )
                    Place = TextPlace.Text;

                Add( TokenKind.Text, end < 0 ? _text.Length : end );
            }
        }
        else
        {
            ReadMark( current );
        }
    }

    private void ReadComment( int end, int closing )
    {
        if ( end < 0 )
            Place = TextPlace.Comment;

        var start = _at;

        _at = end < 0 ? _text.Length : end + closing;
        _comments.Add( (start, _at) );
    }

    private string FindOpeningQuote()
    {
        foreach ( var opening in new[] { "$@\"", "@$\"", "$\"", "@\"", "\"", "'", "`" } )
        {
            if ( StartsWith( opening ) )
                return opening;
        }

        return "";
    }

    private int EndOfText( int at, char quote, bool isVerbatim )
    {
        while ( at < _text.Length )
        {
            if ( _text[at] == quote )
            {
                if ( !isVerbatim || at + 1 >= _text.Length || _text[at + 1] != quote )
                    return at + 1;

                at++;
            }
            else if ( _text[at] == '\\' && !isVerbatim )
            {
                at++;
            }

            at++;
        }

        return -1;
    }

    private int EndOfNumber()
    {
        var isDecimal = !StartsWith( "0x" ) && !StartsWith( "0X" ) && !StartsWith( "0b" ) && !StartsWith( "0B" );
        var end = _at + 1;

        while ( end < _text.Length )
        {
            var current = _text[end];

            var belongs = IsWordPart( current ) ||
                isDecimal && current == '.' && end + 1 < _text.Length && char.IsAsciiDigit( _text[end + 1] ) ||
                isDecimal && current is '+' or '-' && _text[end - 1] is 'e' or 'E' && end + 1 < _text.Length && char.IsAsciiDigit( _text[end + 1] );

            if ( !belongs )
                break;

            end++;
        }

        return end;
    }

    // The text between the holes of a string

    private void ReadText( Opening open )
    {
        var quote = open.Quote[0];
        var end = _at;

        while ( end < _text.Length )
        {
            var current = _text[end];
            var isDouble = end + 1 < _text.Length && _text[end + 1] == current;

            if ( current == '\\' && !open.IsVerbatim || isDouble && (current is '{' or '}' || current == quote && open.IsVerbatim) )
            {
                end = Math.Min( end + 2, _text.Length );
            }
            else if ( current == quote )
            {
                Add( TokenKind.Text, end + 1 );
                _open.Pop();
                return;
            }
            else if ( current == '{' )
            {
                if ( end > _at )
                    Add( TokenKind.Text, end );

                Add( TokenKind.Mark, end + 1, isHole: true );
                _open.Push( new Opening( '$', _tokens.Count - 1 ) );
                return;
            }
            else
            {
                end++;
            }
        }

        if ( end > _at )
            Add( TokenKind.Text, end );
    }

    private void ReadMark( char current )
    {
        switch ( current )
        {
            case '(' or '[' or '{':
                Add( TokenKind.Mark, _at + 1 );

                if ( _open.Count >= MaxDepth )
                    TooDeep ??= _tokens[^1];

                _open.Push( new Opening( current, _tokens.Count - 1 ) );
                break;

            case ')' or ']' or '}':
                Close( current );
                break;

            case ':' when _open.TryPeek( out var open ) && open.IsHole && !StartsWith( "::" ) && _text[_at - 1] != ':':
                ReadFormat();
                break;

            default:
                Add( TokenKind.Mark, _at + (Rest( 2 ) is ".." or "=>" ? 2 : 1) );
                break;
        }
    }

    private void ReadFormat()
    {
        var end = _text.IndexOfAny( ['}', '"', '`'], _at );

        if ( end < 0 )
            Place = TextPlace.Format;

        Add( TokenKind.Text, end < 0 ? _text.Length : end );
    }

    // A bracket closes the nearest one like it, and those left open inside. One that closes nothing
    // is only a mark.

    private void Close( char bracket )
    {
        var depth = 0;
        var isFound = false;

        foreach ( var open in _open )
        {
            if ( open.IsText )
                break;

            depth++;

            isFound = (open.Bracket, bracket) is ('(', ')' ) or ('[', ']' ) or ('{', '}' ) or ('$', '}' );

            if ( isFound || open.IsHole )
                break;
        }

        if ( !isFound )
        {
            Add( TokenKind.Mark, _at + 1 );
            return;
        }

        for ( var i = 1; i < depth; i++ )
            _open.Pop();

        var opening = _open.Pop();

        Add( TokenKind.Mark, _at + 1, opening.IsHole );
        _tokens[opening.Token].Match = _tokens.Count - 1;
        _tokens[^1].Match = opening.Token;
    }

    public static bool IsWordStart( char character ) => char.IsAsciiLetter( character ) || character is '_' or '$';

    public static bool IsWordPart( char character ) => IsWordStart( character ) || char.IsAsciiDigit( character );
}
