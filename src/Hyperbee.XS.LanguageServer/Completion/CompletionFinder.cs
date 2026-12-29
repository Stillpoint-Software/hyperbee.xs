using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Completion;

/// <summary>
/// Finds the names that can stand at the caret.
/// </summary>
/// <remarks>
/// The parser reads the script up to the caret, with a name there that nothing else has. When it
/// looks that name up, it knows every variable, and the type of what is before a dot. The parser
/// stops at a mistake, so a statement with one before the caret is left out.
/// </remarks>
internal sealed partial class CompletionFinder
{
    public delegate (CaretWatch Watch, Exception? Error) Probe( string script );

    private const int MaxMistakes = 25;

    private static readonly string[] Keywords =
    [
        "async", "await", "break", "case", "catch", "checked", "config", "const", "continue", "debug", "default", "do", "else", "enumerable", "false", "finally",
        "for", "foreach", "goto", "if", "inject", "lock", "loop", "nameof", "new", "null", "return", "sizeof", "switch", "throw", "true", "try", "typeof", "unchecked", "using", "var", "while", "yield"
    ];

    // Words that go on after a value
    private static readonly string[] Connectors = ["and", "as", "in", "is", "or", "switch", "when", "with"];

    // Words before an argument or a parameter
    private static readonly string[] Modifiers = ["in", "out", "ref"];

    // After any other word, a name is the name of something new
    private static readonly HashSet<string> BeforeValue =
    [
        "and", "await", "case", "do", "else", "finally", "in", "loop", "not", "or", "out", "ref", "return", "switch", "throw", "try", "when", "yield"
    ];

    private readonly Probe _probe;
    private readonly Func<TypeCatalog> _types;
    private readonly string _word;
    private readonly Dictionary<int, string> _below; // the functions below the caret, by the block that they are in
    private string _before; // the script up to the word at the caret
    private ScriptLexer _code;

    private CompletionFinder( string before, string word, ScriptLexer code, Dictionary<int, string> below, Probe probe, Func<TypeCatalog> types )
    {
        _below = below;
        _before = before;
        _word = word;
        _code = code;
        _probe = probe;
        _types = types;
    }

    public static CompletionList Find( string text, int offset, Probe probe, Func<TypeCatalog> types )
    {
        offset = Math.Clamp( offset, 0, text.Length );

        var before = text[..offset];
        var code = ScriptLexer.Read( before );

        if ( code.Place != TextPlace.Code || code.TooDeep != null )
            return CompletionList.Empty;

        var last = code.Tokens.Count == 0 ? null : code.Tokens[^1];
        var word = "";

        if ( last?.End == offset && last.Kind == TokenKind.Number )
            return CompletionList.Empty;

        if ( last?.End == offset && last.Kind == TokenKind.Word )
        {
            word = before[last.Start..];
            before = before[..last.Start];
            code = ScriptLexer.Read( before );
        }

        return new CompletionFinder( before, word, code, FunctionsBelow.Find( text, before, code ), probe, types ).Find();
    }

    private CompletionList Find()
    {
        var last = _code.Tokens.Count - 1;

        if ( _code.Is( last, "." ) )
            return FindMembers( last );

        if ( last < 0 )
            return FindNames();

        var previous = _code.TextOf( last );

        switch ( _code.Tokens[last].Kind )
        {
            case TokenKind.Number or TokenKind.Text when !IsInString( last ):
                return Words( Connectors );

            case TokenKind.Mark when IsNewName( last ):
                return CompletionList.Empty;

            case TokenKind.Mark when previous == ")" && IsValue( last ):
                return Words( Connectors );

            case TokenKind.Mark when previous == "]":
                return _code.Tokens[last].Match == last - 1 ? CompletionList.Empty : Words( Connectors ); // int[] x

            case TokenKind.Mark when previous == ">" && IsEndOfTypeArguments( last ):
                return CompletionList.Empty;

            case TokenKind.Word:
                return previous switch
                {
                    "using" => new CompletionList( [.. _types().NamespacesIn( "" ), .. Words( ["var"] ).Items] ),
                    "new" or "as" or "const" => FindTypes( [] ),
                    "is" => FindTypes( ["not", "null", "var"] ),
                    "goto" or "package" or "source" or "var" => CompletionList.Empty,
                    _ when TypeNames.BuiltIn.Contains( previous ) => CompletionList.Empty,
                    _ => BeforeValue.Contains( previous ) ? FindNames() : Words( Connectors )
                };

            default:
                return FindNames();
        }
    }

    // The text before a hole is not a value

    private bool IsInString( int token ) => _code.Tokens[token].Parent < _code.Tokens.Count && _code.Closing.Length > 0 && _code.Tokens[token].End == _before.Length && _code.Closing[0] is '"' or '`';

    private static CompletionList Words( IEnumerable<string> words ) =>
        new( [.. words.Select( word => new CompletionItem( word, CompletionKind.Keyword, "", 4 ) )] );

    private CompletionList FindNames()
    {
        var (members, isAll) = FindMembersToSetOrTest();

        if ( isAll )
            return new CompletionList( members );

        var call = FindCall();
        var watch = Read( _before.Length, watch => watch.Variables != null );
        var variables = (watch?.Variables ?? []).Select( variable => Describe( variable.Key, variable.Value, watch!.Functions ) ).ToArray();

        var list = FindTypes( call == null ? Keywords : [.. Keywords, .. Modifiers], variables );
        var parameters = call == null ? [] : NamesOf( call, watch );

        return list with { Items = [.. members, .. parameters, .. list.Items] };
    }

    private static CompletionItem Describe( string name, ParameterExpression variable, IReadOnlyDictionary<ParameterExpression, LocalFunction> functions ) =>
        functions.TryGetValue( variable, out var function )
            ? new CompletionItem( name, CompletionKind.Function, TypeNames.Describe( function ), 0 )
            : new CompletionItem( name, CompletionKind.Variable, $"{TypeNames.Of( variable )} {name}", 0 );

    // There are thousands of types, so most of them wait until something is typed

    private CompletionList FindTypes( IEnumerable<string> keywords, IEnumerable<CompletionItem>? others = null )
    {
        var items = (others ?? []).ToList();
        var names = items.Select( item => item.Name ).ToHashSet();

        items.AddRange( Words( keywords.Concat( TypeNames.BuiltIn ) ).Items );
        items.AddRange( _types().NamespacesIn( "" ) );
        items.AddRange( _types().FindTypes( _word, FindNamespaces() ) );

        return new CompletionList( [.. items.Where( ( item, i ) => i < names.Count || !names.Contains( item.Name ) )], IsIncomplete: _word.Length == 0 );
    }

    // System, and the ones of the "using" lines

    private HashSet<string> FindNamespaces()
    {
        var namespaces = new HashSet<string> { "System" };

        for ( var i = 0; i < _code.Tokens.Count; i++ )
        {
            if ( !_code.Is( i, "using" ) || _code.Tokens[i].Parent >= 0 )
                continue;

            var name = "";

            for ( i++; i < _code.Tokens.Count && (_code.Tokens[i].Kind == TokenKind.Word || _code.Is( i, "." )); i++ )
                name += _code.TextOf( i );

            namespaces.Add( name );
        }

        return namespaces;
    }

    private CompletionList FindMembers( int dot )
    {
        var (start, name) = ReadQualifiedName( dot );

        if ( _code.Is( start - 1, "package" ) )
            return CompletionList.Empty;

        if ( _code.Is( start - 1, "using" ) )
            return new CompletionList( [.. _types().NamespacesIn( name )] );

        var chain = _code.Tokens[FindStartOfValue( dot )].Start;
        var watch = Read( chain, watch => watch.Target != null );

        if ( watch?.Target is { } target )
            return new CompletionList( [.. _types().MembersOf( target )] );

        return name.Length == 0 ? CompletionList.Empty : new CompletionList( [.. _types().NamespacesIn( name ), .. _types().TypesIn( name )] );
    }

    // The words before a dot, as in System.Collections. The name is empty when there is more to it.

    private (int Start, string Name) ReadQualifiedName( int dot )
    {
        var name = "";
        var at = dot;

        while ( _code.Is( at, "." ) && at > 0 && _code.Tokens[at - 1].Kind == TokenKind.Word )
        {
            name = name.Length == 0 ? _code.TextOf( at - 1 ) : $"{_code.TextOf( at - 1 )}.{name}";
            at -= 2;
        }

        return (at + 1, _code.Is( at, "." ) ? "" : name);
    }

    // Where the value before a dot starts: at "a" in "x + a.b( c )[d].|"

    private int FindStartOfValue( int dot )
    {
        var at = dot;

        while ( true )
        {
            var token = at - 1;

            if ( _code.Is( token, "?" ) )
                token--;

            // ( ... ) [ ... ] { ... } and <...>, which can follow each other

            while ( token >= 0 && (_code.Tokens[token].Match is >= 0 and var match && match < token || IsEndOfTypeArguments( token )) )
                token = (_code.Tokens[token].Match >= 0 ? _code.Tokens[token].Match : StartOfTypeArguments( token )) - 1;

            if ( token < 0 || _code.Tokens[token].Kind == TokenKind.Mark || BeforeValue.Contains( _code.TextOf( token ) ) )
                return Math.Min( token + 1, at );

            if ( _code.Is( token - 1, "new" ) )
                return token - 1;

            if ( !_code.Is( token - 1, "." ) )
                return token;

            at = token - 1;
        }
    }

    private bool IsEndOfTypeArguments( int token ) => StartOfTypeArguments( token ) >= 0;

    // List<int>, and not a < b > c

    private int StartOfTypeArguments( int token )
    {
        if ( !_code.Is( token, ">" ) )
            return -1;

        var depth = 0;

        for ( var at = token; at > 0; at-- )
        {
            if ( _code.Is( at, ">" ) )
                depth++;
            else if ( _code.Is( at, "<" ) && --depth == 0 )
                return _code.Tokens[at - 1].Kind == TokenKind.Word && _code.Tokens[at - 1].End == _code.Tokens[at].Start ? at : -1;
            else if ( _code.Tokens[at].Kind != TokenKind.Word && _code.TextOf( at ) is not ("<" or ">" or "," or "." or "?" or "[" or "]" or "(" or ")") )
                return -1;
        }

        return -1;
    }

    // Reads the script up to the caret. Every mistake on the way costs the statement that it is in.

    private CaretWatch? Read( int value, Predicate<CaretWatch> isFound )
    {
        var isAlone = false; // whether the statement at the caret has only the value there left

        for ( var i = 0; i < MaxMistakes; i++ )
        {
            var (watch, error) = _probe( _before + CaretWatch.Name + _code.Close( block => _below.GetValueOrDefault( block, "" ) ) + (_below.TryGetValue( -1, out var functions ) ? $";{functions}" : "") );

            if ( isFound( watch ) )
                return watch;

            // A mistake in a function below the caret

            if ( _below.Count > 0 && error is SyntaxException { Offset: var place } && place > _before.Length + CaretWatch.Name.Length )
            {
                _below.Clear();
                continue;
            }

            if ( isAlone && error is not SyntaxException )
                return null;

            var (start, end) = error is SyntaxException mistake ? FindStatement( mistake.Offset ) : (0, _before.Length);

            if ( end >= value )
            {
                if ( isAlone )
                    return null;

                isAlone = true;
                (start, end) = (FindStatement( _before.Length ).Start, value);
            }

            if ( !isAlone && string.IsNullOrWhiteSpace( _before[start..end] ) )
                return null;

            // Spaces keep every other place where it was

            _before = string.Concat( _before.AsSpan( 0, start ), new string( ' ', end - start ), _before.AsSpan( end ) );
            _code = ScriptLexer.Read( _before );
        }

        return null;
    }

    /// <summary>
    /// The statement at an offset. One that has the caret in a block of its own ends where that block starts.
    /// </summary>
    private (int Start, int End) FindStatement( int offset )
    {
        var tokens = _code.Tokens;

        if ( tokens.Count == 0 )
            return (0, _before.Length);

        var at = 0;

        while ( at < tokens.Count - 1 && tokens[at].End <= offset )
            at++;

        // The end of the text can be inside brackets that are still open

        var parent = offset >= _before.Length ? FindOpenBracket() : tokens[at].Parent;

        if ( offset >= _before.Length )
            at = tokens.Count;

        while ( parent >= 0 && !IsBlock( parent ) )
            (at, parent) = (parent, tokens[parent].Parent);

        var start = at;

        while ( start > 0 && start - 1 != parent && !IsEnd( start - 1 ) )
            start--;

        var end = at;

        while ( end < tokens.Count && !(tokens[end].Parent == parent && (IsEnd( end ) || _code.Is( end, "{" ) && tokens[end].Match < 0)) )
        {
            if ( parent >= 0 && end == tokens[parent].Match )
                break;

            end++;
        }

        var from = start < tokens.Count ? tokens[start].Start : _before.Length;

        if ( end >= tokens.Count )
            return (from, _before.Length);

        return (from, IsEnd( end ) && end != tokens.ElementAtOrDefault( parent )?.Match ? tokens[end].End : tokens[end].Start);

        bool IsBlock( int token ) => _code.Is( token, "{" ) && !tokens[token].IsHole;

        bool IsEnd( int token ) => tokens[token].Parent == parent && (_code.Is( token, ";" ) || _code.Is( token, "}" ) && !tokens[token].IsHole);
    }

    private int FindOpenBracket()
    {
        for ( var i = _code.Tokens.Count - 1; i >= 0; i-- )
        {
            if ( _code.Tokens[i].Match < 0 && (_code.Is( i, "(" ) || _code.Is( i, "[" ) || _code.Is( i, "{" )) )
                return i;
        }

        return -1;
    }
}
