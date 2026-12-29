using System.Text.Json;
using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Tests;

internal static class Script
{
    public static IReadOnlyList<Problem> Analyze( string text ) => new ScriptDocument().Analyze( text );

    /// <summary>
    /// The names offered at the "|", which is not part of the script.
    /// </summary>
    public static string[] Complete( string marked )
    {
        var at = marked.IndexOf( '|' );
        return [.. new ScriptDocument().Complete( marked.Remove( at, 1 ), at ).Items.Select( item => item.Name )];
    }

    public static (string Text, int Start, int End) Read( string marked )
    {
        var start = marked.IndexOf( '«' );
        var end = marked.IndexOf( '»' ) - 1;
        return (marked.Replace( "«", "" ).Replace( "»", "" ), start, end);
    }

    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        var folder = AppContext.BaseDirectory;

        while ( !File.Exists( Path.Combine( folder, "Hyperbee.XS.slnx" ) ) )
            folder = Path.GetDirectoryName( folder ) ?? throw new InvalidOperationException( "The repository was not found." );

        return folder;
    }
}

internal static class DocSamples
{
    public static IEnumerable<(string Name, string Text)> All()
    {
        var docs = Path.Combine( Script.Root, "docs", "site" );

        foreach ( var page in Directory.GetFiles( docs, "*.md", SearchOption.AllDirectories ).Order() )
        {
            var lines = File.ReadAllLines( page );

            for ( var i = 0; i < lines.Length; i++ )
            {
                if ( lines[i].Trim() != "```xs" )
                    continue;

                var start = ++i;

                while ( lines[i].Trim() != "```" )
                    i++;

                yield return ($"{Path.GetRelativePath( docs, page ).Replace( '\\', '/' )}:{start + 1}", string.Join( "\n", lines[start..i] ));
            }
        }
    }
}

internal static class Snippets
{
    /// <summary>
    /// The snippets of the extension, with the text that they start with.
    /// </summary>
    public static IReadOnlyList<(string Name, string Text)> All()
    {
        using var json = JsonDocument.Parse( File.ReadAllText( Path.Combine( Script.Root, "vscode", "snippets", "xs.json" ) ) );

        return [.. json.RootElement.EnumerateObject().Select( snippet =>
            (snippet.Name, Expand( string.Join( "\n", snippet.Value.GetProperty( "body" ).EnumerateArray().Select( line => line.GetString() ) ) )) )];
    }

    // ${1:text} is text, and $0 is nothing

    private static string Expand( string body )
    {
        body = System.Text.RegularExpressions.Regex.Replace( body, @"\$\{\d+:((?:\\.|[^}\\])*)\}", "$1" );
        return System.Text.RegularExpressions.Regex.Replace( body, @"\$\d+", "" ).Replace( "\\}", "}" );
    }
}
