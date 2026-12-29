using Hyperbee.XS.Core;
using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Completion;

/// <summary>
/// Finds the functions that are declared below the caret. The parser reads the script only up to the
/// caret, but a function can be called above its declaration.
/// </summary>
internal static class FunctionsBelow
{
    // No function starts with one of these, or has one as its name

    private static readonly HashSet<string> Statements =
    [
        "await", "case", "catch", "checked", "const", "default", "else", "for", "foreach", "goto", "if", "is", "lock", "loop", "new", "return", "switch",
        "throw", "unchecked", "using", "var", "when", "while", "yield"
    ];

    /// <summary>
    /// The functions without their bodies, by where the block that they are in starts, or -1 for the script.
    /// </summary>
    /// <param name="text">The script.</param>
    /// <param name="before">The script up to the word at the caret.</param>
    /// <param name="codeBefore">The same, as tokens.</param>
    public static Dictionary<int, string> Find( string text, string before, ScriptLexer codeBefore )
    {
        var found = new Dictionary<int, string>();
        var code = ScriptLexer.Read( text );
        var caret = before.Length;

        while ( caret < text.Length && ScriptLexer.IsWordPart( text[caret] ) )
            caret++;

        if ( code.TooDeep != null )
            return found;

        if ( IsUnfinished( code, caret ) )
        {
            // The call at the caret would take the code below it

            var closing = codeBefore.Closing;
            var end = closing.IndexOf( ";}", StringComparison.Ordinal );

            text = $"{before}{(end < 0 ? closing : closing[..end])};\n{text[caret..]}";
            code = ScriptLexer.Read( text );
            caret = before.Length;
        }

        for ( var block = FindBracket( code, caret ); ; block = code.Tokens[block].Parent )
        {
            if ( block < 0 || IsBlock( code, block ) )
            {
                var functions = string.Concat( FindIn( text, code, block, caret ).Select( header => $" {header} {{ throw new System.Exception(); }}" ) );

                if ( functions.Length > 0 )
                    found[block < 0 ? -1 : code.Tokens[block].Start] = functions;
            }

            if ( block < 0 )
                return found;
        }
    }

    // Whether a bracket around the caret has no end, or takes statements that are not its own

    private static bool IsUnfinished( ScriptLexer code, int caret )
    {
        for ( var bracket = FindBracket( code, caret ); bracket >= 0 && !IsBlock( code, bracket ); bracket = code.Tokens[bracket].Parent )
        {
            if ( code.Tokens[bracket].Match < 0 )
                return true;

            for ( var i = bracket + 1; !code.Is( bracket - 1, "for" ) && i < code.Tokens[bracket].Match; i++ )
            {
                if ( code.Tokens[i].Parent == bracket && code.Is( i, ";" ) )
                    return true;
            }
        }

        return false;
    }

    private static bool IsBlock( ScriptLexer code, int token ) => code.Is( token, "{" ) && !code.Tokens[token].IsHole;

    private static int FindBracket( ScriptLexer code, int caret )
    {
        var last = -1;

        while ( last + 1 < code.Tokens.Count && code.Tokens[last + 1].Start < caret )
            last++;

        return last < 0 ? -1
            : code.Is( last, "(" ) || code.Is( last, "[" ) || code.Is( last, "{" ) ? last
            : code.Tokens[last].Parent;
    }

    private static IEnumerable<string> FindIn( string text, ScriptLexer code, int block, int caret )
    {
        var isStart = false;
        var isFirst = true;

        for ( var i = 0; i < code.Tokens.Count; i++ )
        {
            var token = code.Tokens[i];

            if ( token.Parent != block )
                continue;

            if ( token.Start >= caret )
            {
                // Someone who writes a line above a function has not written its ";" yet

                isStart |= isFirst && text.AsSpan( caret, token.Start - caret ).Contains( '\n' );
                isFirst = false;

                if ( isStart && (code.Is( i, "case" ) || code.Is( i, "default" ) && code.Is( i + 1, ":" )) )
                    yield break;

                if ( isStart && ReadHeader( text, code, i ) is { } header )
                    yield return header;
            }

            isStart = code.Is( i, ";" ) || code.Is( i, "}" ) || code.Is( i, ":" );
        }
    }

    // int F( ... ) before a { or a =>

    private static string? ReadHeader( string text, ScriptLexer code, int start )
    {
        var end = code.Tokens[start].Start;

        if ( Statements.Contains( code.TextOf( start ) ) || !SourceText.SkipType( text, ref end ) )
            return null;

        var name = start;

        while ( name < code.Tokens.Count && code.Tokens[name].Start < end )
            name++;

        if ( name >= code.Tokens.Count || code.Tokens[name].Kind != TokenKind.Word || Statements.Contains( code.TextOf( name ) ) || !code.Is( name + 1, "(" ) )
            return null;

        var close = code.Tokens[name + 1].Match;

        return close >= 0 && (code.Is( close + 1, "{" ) || code.Is( close + 1, "=>" )) ? text[code.Tokens[start].Start..code.Tokens[close].End] : null;
    }
}
