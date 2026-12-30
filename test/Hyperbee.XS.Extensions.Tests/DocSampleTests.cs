using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.Expressions;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hyperbee.XS.Extensions.Tests;

// Every sample in the documentation has to work. These tests read the pages from the repository.
//
//   ```xs      Each block is a script of its own, and is parsed and run.
//   ```csharp  The blocks of a page are run in order, each after the ones before it.
//
// A block that needs something the page does not show gets it from Setup below, or from the
// services in CreateServices. The samples in interactive.md are cells of a notebook, and
// Hyperbee.XS.Interactive.Tests runs them.
[TestClass]
public class DocSampleTests
{
    private const string GrammarPage = "docs/site/language/grammar.md";
    private const string ExtensionsPage = "docs/site/extensions.md";
    private const string PackagePage = "docs/site/language/package-directive.md";

    private static readonly IServiceProvider Services = CreateServices();

    // What the C# samples of a page take as given

    private static readonly Dictionary<string, string> Setup = new()
    {
        ["README.md"] = DebugSetup,
        ["docs/site/index.md"] = DebugSetup,
        ["docs/site/running-scripts.md"] =
            """
            public class Order { public decimal Price { get; set; } = 2; public int Quantity { get; set; } = 3; }
            var order = new Order();
            var script = "order.Price * order.Quantity;";
            """,
        ["docs/site/debugging.md"] = ParserSetup,
        ["docs/site/warnings.md"] = ParserSetup,
        ["docs/site/language/config.md"] = ParserSetup,
        ["docs/site/vscode.md"] = "public interface IOrders; public class Orders : IOrders;",
        [PackagePage] =
            """
            var referenceManager = new ReferenceManager();
            var otherManager = new ReferenceManager();
            var user = "user";
            var token = "token";
            """
    };

    private const string ParserSetup = "var parser = new XsParser( new XsConfig { Extensions = [.. XsExtensions.Extensions()] } );";
    private const string DebugSetup = "var script = \"new List<int> { 1, 2 };\";";

    public static IEnumerable<object[]> ScriptSamples() =>
        from page in Pages()
        where page != ExtensionsPage // its scripts use the extension that its C# samples make
        from block in ReadBlocks( page, "xs" )
        select new object[] { page, block.Line, block.Text };

    public static IEnumerable<object[]> CSharpPages() =>
        from page in Pages()
        where ReadBlocks( page, "csharp" ).Count > 0
        select new object[] { page };

    public static string SampleName( MethodInfo method, object[] data ) => $"{method.Name} {string.Join( ":", data.Take( 2 ) )}";

    [TestMethod]
    [DynamicData( nameof( ScriptSamples ), DynamicDataDisplayName = nameof( SampleName ) )]
    public async Task ScriptSample_ShouldRun( string page, int line, string script )
    {
#if NETSTANDARD_ASSET
        if ( ReadsPackage( script ) )
            Assert.Inconclusive( "The netstandard2.1 build has no package directive." );
#endif
        await Run( CreateParser(), script );
    }

    [TestMethod]
    [DynamicData( nameof( CSharpPages ), DynamicDataDisplayName = nameof( SampleName ) )]
    public async Task CSharpSamples_ShouldRun( string page )
    {
#if NETSTANDARD_ASSET
        if ( ReadBlocks( page, "csharp" ).Any( block => ReadsPackage( block.Text ) ) )
            Assert.Inconclusive( "The netstandard2.1 build has no package directive." );
#endif
        var blocks = ReadBlocks( page, "csharp", "xs" );
        var state = await CSharpScript.RunAsync( Setup.GetValueOrDefault( page, "" ), CSharpOptions() );

        foreach ( var (line, language, sample) in blocks )
        {
            var text = sample;

            try
            {
                if ( language == "csharp" )
                {
                    // A C# script has no "using var" outside a block
                    if ( text.Contains( "using var " ) )
                        text = $"{{\n{text}\n}}";

                    // Restoring from a feed with a login can't work here, so that page is only compiled
                    state = page == PackagePage
                        ? Compile( state, text )
                        : await state.ContinueWithAsync( text );
                }
                else if ( page == ExtensionsPage )
                {
                    await Run( (XsParser) state.GetVariable( "parser" ).Value, text );
                }
                else if ( page == "docs/site/debugging.md" )
                {
                    // The C# after a script debugs that script
                    state = await state.ContinueWithAsync( $"var script = {Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral( text, quote: true )};" );
                }
            }
            catch ( Exception ex )
            {
                Assert.Fail( $"{page}:{line}: {ex.GetType().Name}: {ex.Message}" );
            }
        }
    }

    [TestMethod]
    public void Samples_ShouldBeFoundAndFormatted()
    {
        Assert.IsGreaterThan( 10, ReadBlocks( GrammarPage, "xs" ).Count );
        Assert.IsGreaterThan( 60, ScriptSamples().Count() );

        var problems = new List<string>();

        foreach ( var page in Pages() )
        {
            foreach ( var (line, language, text) in ReadBlocks( page, "xs", "csharp" ) )
            {
                var lines = text.Split( '\n' );

                for ( var i = 0; i < lines.Length; i++ )
                {
                    if ( lines[i].Contains( '\t' ) || lines[i] != lines[i].TrimEnd() )
                        problems.Add( $"{page}:{line + i}: a tab, or white space at the end" );

                    if ( language == "xs" && System.Text.RegularExpressions.Regex.IsMatch( lines[i], @"\b(if|for|foreach|while|switch|using|catch)\(|\b(if|for|foreach|while|switch|using|catch) \(\S" ) )
                        problems.Add( $"{page}:{line + i}: write 'if ( x )', with the spaces" );
                }
            }
        }

        Assert.IsEmpty( problems, string.Join( Environment.NewLine, problems ) );
    }

    private static XsParser CreateParser() => new( new XsConfig( TypeResolver.Create( Assembly.GetExecutingAssembly() ) )
    {
        Extensions =
        [
            .. XsExtensions.Extensions(),
#if !NETSTANDARD_ASSET
            new PackageSourceParseExtension()
#endif
        ]
    } );

    private static async Task Run( XsParser parser, string script )
    {
        var expression = parser.Parse( script );

        var body = expression.Type == typeof( void )
            ? Expression.Block( expression, Expression.Constant( null ) )
            : (Expression) Expression.Convert( expression, typeof( object ) );

        var result = Expression.Lambda<Func<object>>( body ).Compile( Services )();

        if ( result is Task task )
            await task;
    }

    private static IServiceProvider CreateServices()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection( new Dictionary<string, string>
            {
                ["config_key"] = "value",
                ["port:number"] = "5001"
            } )
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>( config )
            .AddSingleton<IService, Service>()
            .AddKeyedSingleton<IService, Service>( "key" )
            .BuildServiceProvider();
    }

    private static ScriptOptions CSharpOptions() => ScriptOptions.Default
        .WithLanguageVersion( Microsoft.CodeAnalysis.CSharp.LanguageVersion.Latest )
        .AddReferences( ((string) AppContext.GetData( "TRUSTED_PLATFORM_ASSEMBLIES" ))!
            .Split( Path.PathSeparator )
            .Append( typeof( DocSampleTests ).Assembly.Location )
            .Distinct()
            .Select( path => MetadataReference.CreateFromFile( path ) ) )
        .AddImports(
            "System", "System.Collections.Generic", "System.Linq", "System.Threading", "System.Threading.Tasks",
            "System.Linq.Expressions", "System.Linq.Expressions.Expression",
            "Hyperbee.Expressions", "Hyperbee.Expressions.Compiler",
            "Hyperbee.XS", "Hyperbee.XS.Core", "Hyperbee.XS.Core.Writer", "Hyperbee.Xs.Extensions", "Hyperbee.XS.Extensions.Tests",
            "Microsoft.Extensions.Configuration", "Microsoft.Extensions.DependencyInjection", "Microsoft.Extensions.Hosting",
            "Microsoft.VisualStudio.TestTools.UnitTesting",
            "NuGet.Configuration", "Parlot.Fluent", "Parlot.Fluent.Parsers" );

    private static ScriptState<object> Compile( ScriptState<object> state, string text )
    {
        var errors = state.Script.ContinueWith( text ).Compile().Where( diagnostic => diagnostic.Severity == DiagnosticSeverity.Error );
        Assert.IsEmpty( errors );
        return state;
    }

    private static bool ReadsPackage( string text ) => text.Contains( "package " ) || text.Contains( "PackageSource" ) || text.Contains( "RestorePackageAsync" );

    private static IEnumerable<string> Pages()
    {
        var root = FindRoot();

        return Directory.EnumerateFiles( Path.Combine( root, "docs", "site" ), "*.md", SearchOption.AllDirectories )
            .Select( path => Path.GetRelativePath( root, path ).Replace( '\\', '/' ) )
            .Where( page => page != "docs/site/interactive.md" )
            .Append( "README.md" )
            .Order();
    }

    private static List<(int Line, string Language, string Text)> ReadBlocks( string page, params string[] languages )
    {
        var lines = File.ReadAllLines( Path.Combine( FindRoot(), page ) );
        var blocks = new List<(int, string, string)>();

        for ( var i = 0; i < lines.Length; i++ )
        {
            if ( !lines[i].StartsWith( "```" ) )
                continue;

            var language = lines[i][3..].Trim();
            var start = i + 1;

            for ( i = start; i < lines.Length && lines[i].TrimEnd() != "```"; i++ ) { }

            if ( languages.Contains( language ) )
                blocks.Add( (start + 1, language, string.Join( "\n", lines[start..i] )) );
        }

        return blocks;
    }

    private static string FindRoot()
    {
        // Walk up from the test output folder to the repository root
        for ( var dir = new DirectoryInfo( AppContext.BaseDirectory ); dir != null; dir = dir.Parent )
        {
            if ( File.Exists( Path.Combine( dir.FullName, GrammarPage ) ) )
                return dir.FullName;
        }

        throw new FileNotFoundException( $"Could not find {GrammarPage} above {AppContext.BaseDirectory}." );
    }
}

// The service that inject.md asks for

public interface IService;

public class Service : IService;
