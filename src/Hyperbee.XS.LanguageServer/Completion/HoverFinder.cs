using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Completion;

/// <summary>
/// What a word in a script is.
/// </summary>
internal sealed record Hover( int Start, int End, string Text );

/// <summary>
/// Describes the word at a place. What can be written at a place says what the word there is, so this asks
/// for the completion of the word.
/// </summary>
internal static class HoverFinder
{
    // How many places below a new name are tried, until one knows it
    private const int MaxPlaces = 8;

    /// <param name="text">The script.</param>
    /// <param name="offset">A place in the word, or at the end of it.</param>
    /// <param name="complete">Finds what can be written at a place.</param>
    public static Hover? Find( string text, int offset, Func<int, CompletionList> complete )
    {
        var code = ScriptLexer.Read( text );
        var tokens = code.Tokens;
        var at = code.TooDeep != null ? -1 : tokens.TakeWhile( token => token.Start <= offset ).Count() - 1;

        // At the end of a word, the next thing can start already

        if ( at > 0 && tokens[at].Kind != TokenKind.Word && tokens[at].Start == offset )
            at--;

        if ( at < 0 || tokens[at].Kind != TokenKind.Word || tokens[at].End < offset )
            return null;

        var (start, end) = (tokens[at].Start, tokens[at].End);

        // "var" stands for a type

        if ( code.Is( at, "var" ) && at + 1 < tokens.Count && tokens[at + 1].Kind == TokenKind.Word )
            at++;

        var name = code.TextOf( at );
        var found = FindUse() ?? FindNew();

        return found == null ? null : new Hover( start, end, found.Detail );

        // The name of a parameter in "height: 1", and of a member in "Count = 1", is not a variable

        CompletionItem? FindUse()
        {
            var items = complete( tokens[at].End ).Items.Where( item => item.Name == name && item.Detail.Length > 0 ).ToArray();
            var mark = code.Is( at + 1, ":" ) ? ":" : code.Is( at + 1, "=" ) ? "=" : null;

            return (mark == null ? null : items.FirstOrDefault( item => item.Text.TrimEnd() == $"{name}{mark}" || item.Text.TrimEnd() == $"{name} {mark}" ))
                ?? items.Where( item => item.Text == item.Name ).MinBy( item => item.Rank );
        }

        // Where a name is new, it can't be used yet. That starts after the statement, or in the block or the lambda.

        CompletionItem? FindNew()
        {
            return Enumerable.Range( at + 1, tokens.Count - at - 1 )
                .Where( i => code.Is( i, ";" ) || code.Is( i, "{" ) || code.Is( i, "=>" ) )
                .Take( MaxPlaces )
                .Select( i => complete( tokens[i].End ).Items.FirstOrDefault( item => item.Name == name && item.Kind is (CompletionKind.Variable or CompletionKind.Function) ) )
                .FirstOrDefault( item => item != null );
        }
    }
}
