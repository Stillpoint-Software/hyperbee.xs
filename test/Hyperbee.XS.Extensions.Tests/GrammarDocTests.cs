namespace Hyperbee.XS.Extensions.Tests;

// docs/site/language/grammar.md promises that every fenced `xs` block on it
// parses. This test keeps that promise: it reads the page from the repository
// and parses each block with the standard extensions loaded. It checks parsing
// only; running the examples is left to the feature tests.
[TestClass]
public class GrammarDocTests
{
    private const string GrammarPage = "docs/site/language/grammar.md";

    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    public void GrammarPage_ExamplesShouldParse()
    {
        var blocks = ReadExampleBlocks();

        Assert.IsTrue( blocks.Count >= 10, $"Expected the grammar page's xs examples, found {blocks.Count}." );

        var failures = new List<string>();

        foreach ( var (line, script) in blocks )
        {
            try
            {
                Xs.Parse( script );
            }
            catch ( Exception ex )
            {
                failures.Add( $"{GrammarPage}:{line}: {ex.GetType().Name}: {ex.Message}" );
            }
        }

        Assert.AreEqual( 0, failures.Count, string.Join( Environment.NewLine, failures ) );
    }

    private static List<(int Line, string Script)> ReadExampleBlocks()
    {
        var lines = File.ReadAllLines( FindGrammarPage() );
        var blocks = new List<(int, string)>();

        for ( var i = 0; i < lines.Length; i++ )
        {
            if ( lines[i].Trim() != "```xs" )
                continue;

            var start = i + 1;
            var body = new List<string>();

            for ( i = start; i < lines.Length && lines[i].Trim() != "```"; i++ )
                body.Add( lines[i] );

            blocks.Add( (start + 1, string.Join( "\n", body )) );
        }

        return blocks;
    }

    private static string FindGrammarPage()
    {
        // Walk up from the test output folder to the repository root.
        for ( var dir = new DirectoryInfo( AppContext.BaseDirectory ); dir != null; dir = dir.Parent )
        {
            var candidate = Path.Combine( dir.FullName, GrammarPage );

            if ( File.Exists( candidate ) )
                return candidate;
        }

        Assert.Fail( $"Could not find {GrammarPage} above {AppContext.BaseDirectory}." );
        return null;
    }
}
