namespace Hyperbee.XS.LanguageServer.Analysis;

/// <summary>
/// Turns what the parser says into something to mark in the editor. The parser gives one place,
/// and the editor marks the word there.
/// </summary>
internal static class ProblemFactory
{
    public static Problem Create( string text, Exception error )
    {
        if ( error is not SyntaxException mistake )
        {
            Console.Error.WriteLine( error );
            return Create( text, 0, ProblemSeverity.Error, $"XS can't read this script. {error.Message}" );
        }

        return Create( text, mistake.Offset, ProblemSeverity.Error, MessageOf( mistake ) );
    }

    public static Problem Create( string text, XsWarning warning )
    {
        var offset = 0;

        for ( var line = 1; line < warning.Line; line++ )
            offset = text.IndexOf( '\n', offset ) + 1;

        return Create( text, offset + warning.Column - 1, ProblemSeverity.Warning, warning.Message );
    }

    // The message goes on with the place and the line of the script, which the editor shows itself

    private static string MessageOf( SyntaxException mistake )
    {
        var end = mistake.Message.LastIndexOf( $"\n({mistake.Line} {mistake.Column})\n", StringComparison.Ordinal );
        return end < 0 ? mistake.Message : mistake.Message[..end];
    }

    private static Problem Create( string text, int offset, ProblemSeverity severity, string message )
    {
        var (start, end) = FindWord( text, Math.Clamp( offset, 0, text.Length ) );
        return new Problem( start, end, severity, message.ReplaceLineEndings( " " ).Trim() );
    }

    private static (int Start, int End) FindWord( string text, int offset )
    {
        // At white space, what is wrong is that nothing follows the word before it

        var token = ScriptLexer.Read( text ).Tokens.LastOrDefault( token => token.Start <= offset );

        if ( token == null )
            return (Math.Max( 0, Math.Min( offset, text.Length - 1 ) ), Math.Min( offset + 1, text.Length ));

        // An escape in a string is only a part of it

        var start = token.Start < offset && offset < token.End ? offset : token.Start;
        var line = text.IndexOf( '\n', start, token.End - start );

        return (start, line > start ? line : token.End);
    }
}
