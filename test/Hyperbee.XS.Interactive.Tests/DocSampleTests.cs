using Microsoft.DotNet.Interactive;
using Microsoft.DotNet.Interactive.CSharp;
using Microsoft.DotNet.Interactive.Events;

namespace Hyperbee.XS.Interactive.Tests;

// The samples in docs/site/interactive.md are the cells of a notebook. This runs them in order.
[TestClass]
public class DocSampleTests
{
    private const string InteractivePage = "docs/site/interactive.md";

    [TestMethod]
    public async Task InteractivePage_CellsShouldRun()
    {
        var csharp = new CSharpKernel().UseWho().UseValueSharing();

        csharp.AddAssemblyReferences( ((string) AppContext.GetData( "TRUSTED_PLATFORM_ASSEMBLIES" ))!
            .Split( Path.PathSeparator )
            .Where( path => Path.GetFileName( path ).StartsWith( "Hyperbee." ) || Path.GetFileName( path ) == "Parlot.dll" ) );

        using var kernel = new CompositeKernel { csharp };
        await new XsKernelExtension().OnLoadAsync( kernel );

        var cells = ReadCells();

        Assert.IsGreaterThan( 6, cells.Count );

        foreach ( var (line, cell) in cells )
        {
            using var events = kernel.KernelEvents.ToSubscribedList();

            await kernel.SubmitCodeAsync( cell );

            var failure = events.OfType<CommandFailed>().FirstOrDefault();
            Assert.IsNull( failure, $"{InteractivePage}:{line}: {failure?.Message}" );
        }
    }

    private static List<(int Line, string Cell)> ReadCells()
    {
        var lines = File.ReadAllLines( FindPage() );
        var cells = new List<(int, string)>();

        for ( var i = 0; i < lines.Length; i++ )
        {
            if ( lines[i] is not ("```xs" or "```csharp") )
                continue;

            var start = i + 1;

            for ( i = start; i < lines.Length && lines[i] != "```"; i++ ) { }

            // The test has the assemblies already, so a cell does not load them from NuGet
            var cell = string.Join( "\n", lines[start..i].Where( line => !line.StartsWith( "#r " ) ) );

            // This package is made up
            if ( !cell.Contains( "CustomNuget" ) && !cell.Contains( "\"RepeatExpression\"" ) )
                cells.Add( (start + 1, cell) );
        }

        return cells;
    }

    private static string FindPage()
    {
        // Walk up from the test output folder to the repository root
        for ( var dir = new DirectoryInfo( AppContext.BaseDirectory ); dir != null; dir = dir.Parent )
        {
            var candidate = Path.Combine( dir.FullName, InteractivePage );

            if ( File.Exists( candidate ) )
                return candidate;
        }

        throw new FileNotFoundException( $"Could not find {InteractivePage} above {AppContext.BaseDirectory}." );
    }
}
