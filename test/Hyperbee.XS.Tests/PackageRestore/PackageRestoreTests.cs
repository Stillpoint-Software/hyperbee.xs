using System.Net;
using System.Reflection;
using System.Text;
using Hyperbee.XS.Core;
using NuGet.Configuration;
using NuGet.Packaging;
using NuGet.Packaging.Signing;

namespace Hyperbee.XS.Tests.PackageRestore;

[TestClass]
public class PackageRestoreTests
{
    private string _root;
    private string _packages;
    private PackageFeed _feed;

    public TestContext TestContext { get; set; }

    private CancellationToken Cancellation => TestContext.CancellationToken;

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine( Path.GetTempPath(), "xs-packages", Guid.NewGuid().ToString( "N" ) );
        _packages = Path.Combine( _root, "packages" );
        _feed = new PackageFeed( Path.Combine( _root, "feed" ) );
    }

    [TestCleanup]
    public void Cleanup()
    {
        try
        {
            Directory.Delete( _root, true );
        }
        catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
        {
            // Assemblies this test loaded are still mapped, so their files stay until the process ends.
        }
    }

    // Signatures

    [TestMethod]
    public async Task Restore_ShouldSayWhy_WhenTheSignatureIsRefused()
    {
        // Linux and macOS check signatures only when this is on

        const string setting = "DOTNET_NUGET_SIGNATURE_VERIFICATION";
        var before = Environment.GetEnvironmentVariable( setting );

        await _feed.Add( "Signed", "1.0.0" ).SignAsync( "Signed", "1.0.0", Cancellation );

        var archive = _feed.GetArchivePath( "Signed", "1.0.0" );
        var content = await File.ReadAllBytesAsync( archive, Cancellation );
        content[10] ^= 1; // the time of the first file
        await File.WriteAllBytesAsync( archive, content, Cancellation );

        try
        {
            Environment.SetEnvironmentVariable( setting, "true" );

            var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>( () => RestoreAsync( "Signed", "1.0.0" ) );

            StringAssert.StartsWith( error.Message, "Failed to install package: NuGet refuses the signature of Signed 1.0.0. NU3008: " );
            Assert.IsInstanceOfType<SignatureException>( error.InnerException );
        }
        finally
        {
            Environment.SetEnvironmentVariable( setting, before );
        }
    }

    // Resolution

    [TestMethod]
    public async Task Restore_ShouldIncludeEveryPackage_WhenDependenciesAreIndirect()
    {
        _feed.Add( "Leaf", "1.0.0" ).Add( "Mid", "1.0.0", "Leaf 1.0.0" ).Add( "Other", "1.0.0" ).Add( "Top", "1.0.0", "Mid 1.0.0", "Other 1.0.0" );

        var result = await RestoreAsync( "Top", "1.0.0" );

        Assert.AreEqual( "Top 1.0.0, Mid 1.0.0, Other 1.0.0, Leaf 1.0.0", Describe( result ) );
    }

    [TestMethod]
    public async Task Restore_ShouldIncludeEveryPackage_WhenOneIsAlreadyInstalled()
    {
        _feed.Add( "Leaf", "1.0.0" ).Add( "Mid", "1.0.0", "Leaf 1.0.0" ).Add( "Other", "1.0.0" ).Add( "Top", "1.0.0", "Mid 1.0.0", "Other 1.0.0" );

        await RestoreAsync( "Mid", "1.0.0" );
        var result = await RestoreAsync( "Top", "1.0.0" );

        Assert.AreEqual( "Top 1.0.0, Mid 1.0.0, Other 1.0.0, Leaf 1.0.0", Describe( result ) );
        Assert.IsTrue( result.Packages.All( x => File.Exists( Path.Combine( x.Path, "lib/netstandard2.0", $"{x.Id}.dll" ) ) ) );
    }

    [TestMethod]
    public async Task Restore_ShouldTakeTheVersionEveryPackageAccepts_WhenANearerPackageAsksForLess()
    {
        _feed.Add( "Shared", "1.0.0" ).Add( "Shared", "2.0.0" ).Add( "Shared", "3.0.0" );
        _feed.Add( "Deep", "1.0.0", "Shared 2.0.0" ).Add( "Top", "1.0.0", "Deep 1.0.0", "Shared 1.0.0" );

        var result = await RestoreAsync( "Top", "1.0.0" );

        Assert.AreEqual( "Top 1.0.0, Deep 1.0.0, Shared 2.0.0", Describe( result ) );
    }

    [TestMethod]
    public async Task Restore_ShouldDropDependencies_WhenOnlyAReplacedVersionNeededThem()
    {
        _feed.Add( "Old", "1.0.0" ).Add( "Shared", "1.0.0", "Old 1.0.0" ).Add( "Shared", "2.0.0" );
        _feed.Add( "Deep", "1.0.0", "Shared 2.0.0" ).Add( "Top", "1.0.0", "Shared 1.0.0", "Deep 1.0.0" );

        var result = await RestoreAsync( "Top", "1.0.0" );

        Assert.AreEqual( "Top 1.0.0, Shared 2.0.0, Deep 1.0.0", Describe( result ) );
    }

    [TestMethod]
    public async Task Restore_ShouldThrow_WhenNoVersionSuitsEveryPackage()
    {
        _feed.Add( "Shared", "1.0.0" ).Add( "Shared", "2.0.0" );
        _feed.Add( "One", "1.0.0", "Shared [1.0.0]" ).Add( "Two", "1.0.0", "Shared [2.0.0]" ).Add( "Top", "1.0.0", "One 1.0.0", "Two 1.0.0" );

        var ex = await Assert.ThrowsExactlyAsync<InvalidOperationException>( () => RestoreAsync( "Top", "1.0.0" ) );

        StringAssert.Contains( ex.Message, "One 1.0.0 needs" );
        StringAssert.Contains( ex.Message, "Two 1.0.0 needs" );
    }

    [TestMethod]
    public async Task Restore_ShouldThrow_EveryTimeADependencyIsMissing()
    {
        _feed.Add( "Top", "1.0.0", "Missing 1.0.0" );

        for ( var i = 0; i < 2; i++ )
        {
            var ex = await Assert.ThrowsExactlyAsync<InvalidOperationException>( () => RestoreAsync( "Top", "1.0.0" ) );
            StringAssert.Contains( ex.Message, "Missing" );
        }
    }

    [TestMethod]
    public async Task Restore_ShouldUseOnlyTheRunningFrameworksDependencies()
    {
        _feed.Add( "Current", "1.0.0" ).Add( "Old", "1.0.0" ).Add( "Top", "1.0.0", "net8.0:Current 1.0.0", "netstandard2.0:Old 1.0.0", "net472:Old 1.0.0" );

        var result = await RestoreAsync( "Top", "1.0.0" );

        Assert.AreEqual( "Top 1.0.0, Current 1.0.0", Describe( result ) );
    }

    [TestMethod]
    public async Task Restore_ShouldPreferAStableVersion_WhenThePackageAskedForIsGone()
    {
        _feed.Add( "Dep", "1.1.0-beta" ).Add( "Dep", "1.2.0" ).Add( "Top", "1.0.0", "Dep 1.0.0" );

        var result = await RestoreAsync( "Top", "1.0.0" );

        Assert.AreEqual( "Top 1.0.0, Dep 1.2.0", Describe( result ) );
    }

    // Sources

    [TestMethod]
    [DataRow( null )]
    [DataRow( "latest" )]
    public async Task Restore_ShouldTakeTheNewestStableVersion_WhenNoneIsGiven( string version )
    {
        _feed.Add( "Top", "1.0.0" ).Add( "Top", "1.10.0" ).Add( "Top", "1.9.0" ).Add( "Top", "2.0.0-beta" );

        var result = await RestoreAsync( "Top", version );

        Assert.AreEqual( "Top 1.10.0", Describe( result ) );
    }

    [TestMethod]
    public async Task Restore_ShouldFindADependencyInAnotherSource()
    {
        var other = new PackageFeed( Path.Combine( _root, "other" ) ).Add( "Public", "1.0.0" );
        _feed.Add( "Private", "1.0.0", "Public 1.0.0" );

        var manager = CreateManager( _feed.Path, other.Path );
        var result = await manager.RestorePackageAsync( "Private", "1.0.0", cancellation: Cancellation );

        Assert.AreEqual( "Private 1.0.0, Public 1.0.0", Describe( result ) );
        Assert.AreEqual( other.Path, result.Packages[1].Source );
    }

    [TestMethod]
    public async Task Restore_ShouldTakeTheLatestFromTheFirstSource_WhenAnotherHasAHigherVersion()
    {
        var other = new PackageFeed( Path.Combine( _root, "other" ) ).Add( "Private", "99.0.0" );
        _feed.Add( "Private", "1.0.0" );

        var manager = CreateManager( _feed.Path, other.Path );
        var result = await manager.RestorePackageAsync( "Private", cancellation: Cancellation );

        Assert.AreEqual( "Private 1.0.0", Describe( result ) );
    }

    [TestMethod]
    public async Task Restore_ShouldSignIn_WhenTheSourceHasCredentials()
    {
        _feed.Add( "Top", "1.0.0" );
        using var server = new LoginFeed( _feed, "Top", "1.0.0", "user", "secret" );

        var manager = CreateManager();
        manager.AddSource( new PackageSource( server.Address, "login" )
        {
            Credentials = new PackageSourceCredential( "login", "user", "secret", isPasswordClearText: true, validAuthenticationTypesText: null ),
            AllowInsecureConnections = true
        } );

        var result = await manager.RestorePackageAsync( "Top", "1.0.0", server.Address, cancellation: Cancellation );

        Assert.AreEqual( "Top 1.0.0", Describe( result ) );
        Assert.IsGreaterThan( 0, server.Refused, "The feed should have asked for a login." );
    }

    // Installation

    [TestMethod]
    public async Task Restore_ShouldRepairAnInterruptedInstall()
    {
        _feed.Add( "Top", "1.0.0" );

        var folder = Directory.CreateDirectory( Path.Combine( _packages, "top", "1.0.0" ) ).FullName;
        await File.WriteAllTextAsync( Path.Combine( folder, "Top.1.0.0.nupkg" ), "", Cancellation );

        var result = await RestoreAsync( "Top", "1.0.0" );

        Assert.HasCount( 1, result.Assemblies );
    }

    [TestMethod]
    public async Task Restore_ShouldRefuseAnArchive_ThatWritesOutsideItsFolder()
    {
        _feed.Add( "Top", "1.0.0" ).AddEntry( "Top", "1.0.0", "../../../escaped.txt", "escaped" );

        await Assert.ThrowsExactlyAsync<UnsafePackageEntryException>( () => RestoreAsync( "Top", "1.0.0" ) );

        Assert.IsEmpty( Directory.GetFiles( _root, "escaped.txt", SearchOption.AllDirectories ) );
    }

    [TestMethod]
    public async Task Restore_ShouldSucceed_WhenManyRunAtOnce()
    {
        _feed.Add( "Leaf", "1.0.0" ).Add( "Top", "1.0.0", "Leaf 1.0.0" );

        var results = await Task.WhenAll( Enumerable.Range( 0, 8 ).Select( _ => Task.Run( () => RestoreAsync( "Top", "1.0.0" ), Cancellation ) ) );

        Assert.IsTrue( results.All( x => Describe( x ) == "Top 1.0.0, Leaf 1.0.0" && x.Assemblies.Count == 2 ) );
    }

    [TestMethod]
    public async Task Restore_ShouldStop_WhenCancelled()
    {
        _feed.Add( "Top", "1.0.0" );
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        var manager = CreateManager( _feed.Path );

        try
        {
            await manager.RestorePackageAsync( "Top", "1.0.0", cancellation: source.Token );
            Assert.Fail( "The restore should have been cancelled." );
        }
        catch ( OperationCanceledException )
        {
        }

        Assert.AreEqual( "Top 1.0.0", Describe( await RestoreAsync( "Top", "1.0.0" ) ) );
    }

    // Loading

    [TestMethod]
    public async Task Load_ShouldMakeDependencyTypesUsable()
    {
        var leaf = PackageFeed.Compile( "Leaf", source: "namespace Leaves { public class Leaf { public int Value => 42; } }" );
        var top = PackageFeed.Compile( "Top", source: "namespace Tops { public class Top : Leaves.Leaf { } }", references: leaf );

        _feed.Add( "Leaf", "1.0.0", new Dictionary<string, byte[]> { ["lib/netstandard2.0/Leaf.dll"] = leaf } );
        _feed.Add( "Top", "1.0.0", new Dictionary<string, byte[]> { ["lib/netstandard2.0/Top.dll"] = top }, "Leaf 1.0.0" );

        var manager = CreateManager( _feed.Path );
        var assemblies = (await manager.LoadPackageAsync( "Top", "1.0.0", cancellation: Cancellation )).ToList();

        Assert.AreEqual( "Top, Leaf", string.Join( ", ", assemblies.Select( x => x.GetName().Name ) ) );

        var resolver = TypeResolver.Create( manager );
        Assert.AreEqual( resolver.ResolveType( "Leaves.Leaf" ), resolver.ResolveType( "Tops.Top" ).BaseType );
    }

    [TestMethod]
    public async Task Load_ShouldReturnDependencyAssemblies_WhenThePackageHasNone()
    {
        _feed.Add( "Real", "1.0.0" ).Add( "Meta", "1.0.0", new Dictionary<string, byte[]> { ["readme.txt"] = [1] }, "Real 1.0.0" );

        var assemblies = await CreateManager( _feed.Path ).LoadPackageAsync( "Meta", "1.0.0", cancellation: Cancellation );

        Assert.AreEqual( "Real", assemblies.Single().GetName().Name );
    }

    [TestMethod]
    public async Task Load_ShouldShareTheHostsAssembly_WhenItIsNewEnough()
    {
        _feed.Add( "Parlot", "0.1.0", new Dictionary<string, byte[]> { ["lib/netstandard2.0/Parlot.dll"] = PackageFeed.Compile( "Parlot", "0.1.0" ) } );
        _feed.Add( "System.Text.Json", "1.0.0" ).Add( "Top", "1.0.0", "Parlot 0.1.0", "System.Text.Json 1.0.0" );

        var manager = CreateManager( _feed.Path );
        var result = await manager.RestorePackageAsync( "Top", "1.0.0", cancellation: Cancellation );

        CollectionAssert.Contains( result.Assemblies.ToList(), typeof( Parlot.Scanner ).Assembly );
        CollectionAssert.Contains( result.Assemblies.ToList(), typeof( System.Text.Json.JsonSerializer ).Assembly );
        CollectionAssert.Contains( manager.Assemblies.ToList(), typeof( System.Text.Json.JsonSerializer ).Assembly );
    }

    [TestMethod]
    public async Task Load_ShouldUseThePackagesAssembly_WhenTheHostsIsOlder()
    {
        _feed.Add( "System.Text.Json", "999.0.0" );

        var result = await RestoreAsync( "System.Text.Json", "999.0.0" );

        Assert.AreNotEqual( typeof( System.Text.Json.JsonSerializer ).Assembly, result.Assemblies.Single() );
        Assert.AreEqual( 999, result.Assemblies.Single().GetName().Version!.Major );
    }

    [TestMethod]
    public async Task Load_ShouldThrow_WhenAnOlderVersionIsAlreadyLoaded()
    {
        _feed.Add( "Shared", "1.0.0" ).Add( "Shared", "2.0.0" ).Add( "Top", "1.0.0", "Shared 2.0.0" );

        var manager = CreateManager( _feed.Path );
        await manager.LoadPackageAsync( "Shared", "1.0.0", cancellation: Cancellation );

        var ex = await Assert.ThrowsExactlyAsync<InvalidOperationException>( () => manager.LoadPackageAsync( "Top", "1.0.0", cancellation: Cancellation ) );

        StringAssert.Contains( ex.Message, "Shared 1.0.0.0 is already loaded" );
        Assert.AreEqual( "Shared", string.Join( ", ", manager.PackageAssemblies.Select( x => x.GetName().Name ) ) );
    }

    [TestMethod]
    public async Task Load_ShouldReuseAnAssembly_WhenANewerVersionIsAlreadyLoaded()
    {
        _feed.Add( "Shared", "1.0.0" ).Add( "Shared", "2.0.0" ).Add( "Top", "1.0.0", "Shared 1.0.0" );

        var manager = CreateManager( _feed.Path );
        var first = await manager.LoadPackageAsync( "Shared", "2.0.0", cancellation: Cancellation );
        var second = await manager.LoadPackageAsync( "Top", "1.0.0", cancellation: Cancellation );

        CollectionAssert.Contains( second.ToList(), first.Single() );
    }

    [TestMethod]
    public async Task Load_ShouldKeepTheRestOfAPackage_WhenOneTypeNeedsAMissingAssembly()
    {
        var absent = PackageFeed.Compile( "Absent", source: "public class AbsentBase { }" );
        var top = PackageFeed.Compile( "Top", source:
            """
            public class Good { }
            public class Bad : AbsentBase { }
            public static class Extensions
            {
                public static int Twice( this int value ) => value * 2;
                public static int Lost( this AbsentBase value ) => 0;
            }
            """, references: absent );

        _feed.Add( "Top", "1.0.0", new Dictionary<string, byte[]> { ["lib/netstandard2.0/Top.dll"] = top } );

        var manager = CreateManager( _feed.Path );
        await manager.LoadPackageAsync( "Top", "1.0.0", cancellation: Cancellation );

        var parser = new XsParser( new XsConfig( TypeResolver.Create( manager ) ) );
        var lambda = System.Linq.Expressions.Expression.Lambda<Func<int>>( parser.Parse( "var good = new Good(); 21.Twice();" ) );

        Assert.AreEqual( 42, lambda.Compile()() );
    }

    [TestMethod]
    public async Task Load_ShouldFindSatelliteResources()
    {
        _feed.Add( "Top", "1.0.0", new Dictionary<string, byte[]>
        {
            ["lib/netstandard2.0/Top.dll"] = PackageFeed.Compile( "Top" ),
            ["lib/netstandard2.0/fr/Top.resources.dll"] = PackageFeed.Compile( "Top.resources", source: "[assembly: System.Reflection.AssemblyCulture( \"fr\" )]" )
        } );

        var result = await RestoreAsync( "Top", "1.0.0" );

        Assert.HasCount( 1, result.Assemblies );
        Assert.AreEqual( "fr", result.Assemblies[0].GetSatelliteAssembly( new System.Globalization.CultureInfo( "fr" ) ).GetName().CultureName );
    }

    // Locking

    [TestMethod]
    public async Task RestoreLocked_ShouldReproduceTheRestore()
    {
        var locked = await LockAsync();
        Directory.Delete( _packages, true );

        var result = await RestoreLockedAsync( locked );

        Assert.AreEqual( "Top 1.0.0, Leaf 1.0.0", Describe( result ) );
        Assert.HasCount( 2, result.Assemblies );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldNeedNoSource_WhenEverythingIsInstalled()
    {
        var locked = await LockAsync();
        Directory.Delete( _feed.Path, true );

        var result = await RestoreLockedAsync( locked );

        Assert.AreEqual( "Top 1.0.0, Leaf 1.0.0", Describe( result ) );
    }

    [TestMethod]
    [DataRow( null )]
    [DataRow( "" )]
    [DataRow( "latest" )]
    [DataRow( "*" )]
    [DataRow( "1.*" )]
    [DataRow( "[1.0.0, 2.0.0)" )]
    public async Task RestoreLocked_ShouldRefuseAVersionThatIsNotExact( string version )
    {
        var locked = await LockAsync();
        locked[1] = locked[1] with { Version = version };

        await AssertRefusedAsync( locked, "exact version" );
    }

    [TestMethod]
    [DataRow( null )]
    [DataRow( "" )]
    public async Task RestoreLocked_ShouldRefuseAMissingHash( string hash )
    {
        var locked = await LockAsync();
        locked[1] = locked[1] with { ContentHash = hash };

        await AssertRefusedAsync( locked, "content hash" );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldRefuseADifferentHash()
    {
        var locked = await LockAsync();
        locked[1] = locked[1] with { ContentHash = locked[0].ContentHash };

        await AssertRefusedAsync( locked, "does not match its locked hash" );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldRefuseAPackage_ThatTheFeedReplaced()
    {
        var locked = await LockAsync();
        Directory.Delete( _packages, true );
        _feed.AddEntry( "Leaf", "1.0.0", "content/changed.txt", "changed" );

        await AssertRefusedAsync( locked, "does not match its locked hash" );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldRefuseAnAssembly_EditedAfterItWasInstalled()
    {
        var locked = await LockAsync();
        await File.AppendAllTextAsync( Path.Combine( _packages, "leaf", "1.0.0", "lib", "netstandard2.0", "Leaf.dll" ), "edited", Cancellation );

        await AssertRefusedAsync( locked, "changed after it was installed" );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldRefuseAnEditedAssembly_WhenTheSavedHashIsEditedToo()
    {
        var locked = await LockAsync();
        var folder = Path.Combine( _packages, "leaf", "1.0.0" );
        _feed.AddEntry( "Leaf", "1.0.0", "content/changed.txt", "changed" );
        File.Copy( _feed.GetArchivePath( "Leaf", "1.0.0" ), Path.Combine( folder, "leaf.1.0.0.nupkg" ), overwrite: true );

        // The metadata still says the package is the one that was locked.
        StringAssert.Contains( await File.ReadAllTextAsync( Path.Combine( folder, ".nupkg.metadata" ), Cancellation ), locked[1].ContentHash );

        await AssertRefusedAsync( locked, "does not match its locked hash" );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldIgnoreAFile_ThatIsNotInThePackage()
    {
        var locked = await LockAsync();
        var planted = Directory.CreateDirectory( Path.Combine( _packages, "leaf", "1.0.0", "lib", $"net{Environment.Version.Major}.0" ) ).FullName;
        await File.WriteAllBytesAsync( Path.Combine( planted, "Leaf.dll" ), PackageFeed.Compile( "Leaf", "6.6.6" ), Cancellation );

        var result = await RestoreLockedAsync( locked );

        Assert.AreEqual( new Version( 1, 0, 0, 0 ), result.Assemblies.Single( x => x.GetName().Name == "Leaf" ).GetName().Version );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldRefuseALock_ThatLeavesOutADependency()
    {
        var locked = await LockAsync();
        locked.RemoveAt( 1 );

        await AssertRefusedAsync( locked, "needs Leaf" );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldRefuseALock_WhoseVersionsDoNotFit()
    {
        _feed.Add( "Leaf", "0.5.0" );
        var old = await RestoreAsync( "Leaf", "0.5.0" );
        var locked = await LockAsync();
        locked[1] = ToLock( old.Packages[0] );

        await AssertRefusedAsync( locked, "The lock is inconsistent" );
    }

    [TestMethod]
    public async Task RestoreLocked_ShouldRefuseAPackage_LockedTwice()
    {
        var locked = await LockAsync();
        locked.Add( locked[0] with { Id = "TOP" } );

        await AssertRefusedAsync( locked, "more than once" );
    }

    [TestMethod]
    public async Task Restore_ShouldReportTheHashOfTheArchive()
    {
        _feed.Add( "Top", "1.0.0" );

        var package = (await RestoreAsync( "Top", "1.0.0" )).Packages.Single();
        var expected = Convert.ToBase64String( System.Security.Cryptography.SHA512.HashData( await File.ReadAllBytesAsync( _feed.GetArchivePath( "Top", "1.0.0" ), Cancellation ) ) );

        Assert.AreEqual( expected, package.PackageHash );
        Assert.AreEqual( expected, package.ContentHash ); // the same when a package is not signed
    }

    // Helpers

    private ReferenceManager CreateManager( params string[] sources )
    {
        // Only the test's own feeds, so that no test reaches nuget.org.
        return new ReferenceManager( _packages, sources.Select( x => new PackageSource( x ) ) );
    }

    private Task<PackageRestoreResult> RestoreAsync( string id, string version )
        => CreateManager( _feed.Path ).RestorePackageAsync( id, version, cancellation: Cancellation );

    private Task<PackageRestoreResult> RestoreLockedAsync( IEnumerable<LockedPackage> locked )
        => CreateManager( _feed.Path ).RestoreLockedAsync( locked, cancellation: Cancellation );

    private async Task<List<LockedPackage>> LockAsync()
    {
        _feed.Add( "Leaf", "1.0.0" ).Add( "Top", "1.0.0", "Leaf 1.0.0" );

        // Installs without loading, so the tests can change the installed files.
        using var resolver = new PackageResolver( _packages, [new PackageSource( _feed.Path )], null );
        return [.. (await resolver.RestoreAsync( "Top", "1.0.0", Cancellation )).Select( ToLock )];
    }

    private static LockedPackage ToLock( ResolvedPackage package ) => new( package.Id, package.Version, package.ContentHash );

    private async Task AssertRefusedAsync( IEnumerable<LockedPackage> locked, string message )
    {
        var manager = CreateManager( _feed.Path );
        var ex = await Assert.ThrowsExactlyAsync<InvalidOperationException>( () => manager.RestoreLockedAsync( locked, cancellation: Cancellation ) );

        StringAssert.Contains( ex.Message, message );
        Assert.IsEmpty( manager.PackageAssemblies );
    }

    private static string Describe( PackageRestoreResult result ) => string.Join( ", ", result.Packages.Select( x => $"{x.Id} {x.Version}" ) );

    /// <summary>
    /// Serves one package over HTTP, to callers that sign in.
    /// </summary>
    private sealed class LoginFeed : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Dictionary<string, byte[]> _responses;
        private readonly string _authorization;
        private int _refused;

        public string Address { get; }
        public int Refused => _refused;

        public LoginFeed( PackageFeed feed, string id, string version, string user, string password )
        {
            var root = $"http://localhost:{GetFreePort()}/";
            var package = $"/flat/{id.ToLowerInvariant()}";
            var file = $"{package}/{version}/{id.ToLowerInvariant()}.{version}.nupkg";

            Address = $"{root}index.json";
            _authorization = "Basic " + Convert.ToBase64String( Encoding.UTF8.GetBytes( $"{user}:{password}" ) );
            _responses = new Dictionary<string, byte[]>
            {
                ["/index.json"] = Encoding.UTF8.GetBytes( $$"""{"version":"3.0.0","resources":[{"@id":"{{root}}flat/","@type":"PackageBaseAddress/3.0.0"}]}""" ),
                [$"{package}/index.json"] = Encoding.UTF8.GetBytes( $$"""{"versions":["{{version}}"]}""" ),
                [file] = File.ReadAllBytes( feed.GetArchivePath( id, version ) )
            };

            _listener.Prefixes.Add( root );
            _listener.Start();
            _ = Task.Run( ServeAsync );
        }

        private async Task ServeAsync()
        {
            while ( _listener.IsListening )
            {
                HttpListenerContext context;

                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch ( Exception ex ) when ( ex is HttpListenerException or ObjectDisposedException )
                {
                    return;
                }

                if ( context.Request.Headers["Authorization"] != _authorization )
                {
                    Interlocked.Increment( ref _refused );
                    context.Response.StatusCode = 401;
                    context.Response.AddHeader( "WWW-Authenticate", "Basic realm=\"tests\"" );
                }
                else if ( _responses.TryGetValue( context.Request.Url!.AbsolutePath, out var body ) )
                {
                    await context.Response.OutputStream.WriteAsync( body );
                }
                else
                {
                    context.Response.StatusCode = 404;
                }

                context.Response.Close();
            }
        }

        private static int GetFreePort()
        {
            var listener = new System.Net.Sockets.TcpListener( IPAddress.Loopback, 0 );
            listener.Start();
            var port = ((IPEndPoint) listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        public void Dispose() => _listener.Close();
    }
}
