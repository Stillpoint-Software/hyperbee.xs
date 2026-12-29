using System.Diagnostics;
using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Tests;

/// <summary>
/// What is in the editor while someone types is mostly not a whole script.
/// </summary>
[TestClass]
public class StressTests
{
    private static IEnumerable<(string Name, string Text)> Samples() =>
        DocSamples.All().Where( sample => sample.Name.StartsWith( "language/" ) && !sample.Name.Contains( "directive" ) );

    [TestMethod]
    public void Document_ShouldTakeAScriptThatIsCutOffAnywhere()
    {
        var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();

        Parallel.ForEach( Samples(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, sample =>
        {
            var document = new ScriptDocument();
            var random = new Random( 1 );

            for ( var end = random.Next( 7 ); end <= sample.Text.Length; end += 1 + random.Next( 13 ) )
            {
                Check( failures, document, sample.Name, sample.Text[..end], end );
                Check( failures, document, sample.Name, sample.Text, end );
            }
        } );

        Assert.AreEqual( "", string.Join( "\n", failures.Distinct().Take( 40 ) ) );
    }

    [TestMethod]
    public void Document_ShouldTakeAScriptThatMissesACharacter()
    {
        var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();

        Parallel.ForEach( Samples(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, sample =>
        {
            var document = new ScriptDocument();
            var random = new Random( 2 );

            for ( var i = 0; i < 12; i++ )
            {
                var text = sample.Text.Remove( random.Next( sample.Text.Length ), 1 );
                Check( failures, document, sample.Name, text, random.Next( text.Length + 1 ) );
            }
        } );

        Assert.AreEqual( "", string.Join( "\n", failures.Distinct().Take( 40 ) ) );
    }

    // The parser can run out of stack on these, and that ends the server

    [TestMethod]
    [DataRow( "(", ")" )]
    [DataRow( "(", "" )]
    [DataRow( "{", "}" )]
    public void Document_ShouldNotReadCodeThatIsNestedTooDeep( string open, string close )
    {
        var text = string.Concat( Enumerable.Repeat( open, 100_000 ) ) + "1" + string.Concat( Enumerable.Repeat( close, 100_000 ) );
        var document = new ScriptDocument();

        var problem = document.Analyze( text ).Single();

        Assert.AreEqual( ProblemSeverity.Warning, problem.Severity );
        Assert.Contains( "1000", problem.Message );
        Assert.AreEqual( 1000, problem.Start );
        Assert.IsEmpty( document.Complete( text, 100_000 ).Items );
    }

    // XS takes 800 levels itself, and says so where a script has more

    [TestMethod]
    [DataRow( 790, true )]
    [DataRow( 810, false )]
    [DataRow( 1000, false )]
    public void Document_ShouldReadCodeThatIsNestedDeep( int depth, bool isGood )
    {
        var text = $"var x = {new string( '(', depth )}1{new string( ')', depth )};";
        var problems = Script.Analyze( text );

        if ( isGood )
        {
            Assert.IsEmpty( problems );
            return;
        }

        var problem = problems.Single();

        Assert.AreEqual( ProblemSeverity.Error, problem.Severity );
        Assert.Contains( "nested too deeply", problem.Message );
    }

    private static void Check( System.Collections.Concurrent.ConcurrentQueue<string> failures, ScriptDocument document, string name, string text, int offset )
    {
        try
        {
            var watch = Stopwatch.StartNew();

            foreach ( var problem in document.Analyze( text ) )
            {
                if ( problem.Start < 0 || problem.End > text.Length || problem.Start > problem.End || problem.Message.StartsWith( "XS can't read" ) )
                    failures.Enqueue( $"{name}@{offset}: {problem}" );
            }

            document.Complete( text, offset );

            if ( watch.Elapsed > TimeSpan.FromSeconds( 5 ) )
                failures.Enqueue( $"{name}@{offset}: took {watch.Elapsed}" );
        }
        catch ( Exception exception )
        {
            failures.Enqueue( $"{name}@{offset}: {exception.GetType().Name} {exception.Message} {exception.StackTrace?.Split( '\n' )[0]}" );
        }
    }
}
