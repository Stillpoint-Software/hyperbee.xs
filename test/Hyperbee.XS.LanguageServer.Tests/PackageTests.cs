using System.Diagnostics;
using Hyperbee.XS.LanguageServer.Analysis;
using NuGet.Configuration;

namespace Hyperbee.XS.LanguageServer.Tests;

// The editor uses the packages that are on this computer, and never downloads one.

[TestClass]
public class PackageTests
{
    private static readonly string Folder = SettingsUtility.GetGlobalPackagesFolder( Settings.LoadDefaultSettings( null ) );

    // A test of this repository needs it, so it is always there
    private const string Installed = "MSTest.TestFramework";
    private const string InstalledType = "Microsoft.VisualStudio.TestTools.UnitTesting.Assert";

    [TestMethod]
    public void Package_ShouldNotBeDownloaded()
    {
        const string id = "Newtonsoft.Json";
        const string version = "4.0.1";
        var path = Path.Combine( Folder, id.ToLowerInvariant(), version );

        if ( Directory.Exists( path ) )
            Assert.Inconclusive( $"{path} is there already." );

        var problem = Script.Analyze( $"package {id}:\"{version}\";\nvar x = 1;" ).Single();

        Assert.IsFalse( Directory.Exists( path ), "The package was downloaded." );
        Assert.AreEqual( ProblemSeverity.Warning, problem.Severity );
        StringAssert.Contains( problem.Message, $"{id} {version}" );
        StringAssert.Contains( problem.Message, "Run the script once" );
        Assert.AreEqual( "package ".Length, problem.Start );
        Assert.AreEqual( $"package {id}".Length, problem.End );
    }

    [TestMethod]
    public void Package_ShouldHideOtherErrors_WhenItIsMissing()
    {
        // The name comes from the package, for all that the editor knows
        var problems = Script.Analyze( "package No.Such.Package.Of.Xs;\nThing.Of( 1 );" );

        Assert.HasCount( 1, problems );
        StringAssert.Contains( problems[0].Message, "No.Such.Package.Of.Xs" );
    }

    [TestMethod]
    public void Package_ShouldBeUsed_WhenItIsInstalled()
    {
        var version = InstalledVersion();

        Assert.IsEmpty( Script.Analyze( $"package {Installed}:\"{version}\";\n{InstalledType}.IsTrue( true );" ) );
        Assert.IsEmpty( Script.Analyze( $"package {Installed};\n{InstalledType}.IsTrue( true );" ) );
    }

    [TestMethod]
    public void Package_ShouldBeForgotten_WhenItsLineIsRemoved()
    {
        var document = new ScriptDocument();
        var code = $"{InstalledType}.IsTrue( true );";

        Assert.HasCount( 1, document.Analyze( code ) );
        Assert.IsEmpty( document.Analyze( $"package {Installed}:\"{InstalledVersion()}\";\n{code}" ) );
        Assert.HasCount( 1, document.Analyze( code ) );
    }

    [TestMethod]
    public void Package_ShouldGiveCompletion()
    {
        var items = Script.Complete( $"package {Installed}:\"{InstalledVersion()}\";\n{InstalledType}.|" );

        CollectionAssert.Contains( items, "IsTrue" );
    }

    [TestMethod]
    public void Package_ShouldNotStopCompletion_WhenItIsMissing()
    {
        CollectionAssert.Contains( Script.Complete( "package No.Such.Package.Of.Xs;\nvar text = \"a\";\ntext.|" ), "Length" );
    }

    [TestMethod]
    public void Package_ShouldBeFast_WhenItIsMissing()
    {
        var document = new ScriptDocument();
        document.Analyze( "package No.Such.Package.Of.Xs;\n1;" );

        var watch = Stopwatch.StartNew();
        document.Analyze( "package No.Such.Package.Of.Xs;\n2;" );

        Assert.IsLessThan( 1_000, watch.ElapsedMilliseconds );
    }

    private static string InstalledVersion() =>
        Directory.GetDirectories( Path.Combine( Folder, Installed.ToLowerInvariant() ) ).Select( path => Path.GetFileName( path )! ).Where( name => !name.Contains( '-' ) ).OrderBy( Version.Parse ).Last();
}
