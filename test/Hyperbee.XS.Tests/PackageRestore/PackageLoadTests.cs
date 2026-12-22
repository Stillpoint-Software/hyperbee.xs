using System.Reflection;
using System.Runtime.InteropServices;
using Hyperbee.XS.Core;
using NuGet.Packaging;

namespace Hyperbee.XS.Tests.PackageRestore;

/// <summary>
/// Loads packages through LoadPackageAsync alone, as a script's package directive does. That
/// API is the same in 1.8.1, so these can run on the old code, where most of them fail.
/// </summary>
[TestClass]
public class PackageLoadTests
{
    private const string PackagesVariable = "NUGET_PACKAGES";

    private string _root;
    private string _packages;
    private PackageFeed _feed;

    public TestContext TestContext { get; set; }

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

    [TestMethod]
    public async Task LoadPackage_ShouldLoadTypes_ThatNeedADependency()
    {
        var leaf = PackageFeed.Compile( "Leaf", source: "public class LeafBase { }" );
        var top = PackageFeed.Compile( "Top", source: "public class TopType : LeafBase { }", references: leaf );

        _feed.Add( "Leaf", "1.0.0", new Dictionary<string, byte[]> { ["lib/netstandard2.0/Leaf.dll"] = leaf } );
        _feed.Add( "Top", "1.0.0", new Dictionary<string, byte[]> { ["lib/netstandard2.0/Top.dll"] = top }, "Leaf 1.0.0" );

        var assemblies = await LoadAsync( "Top" );

        Assert.AreEqual( "LeafBase", assemblies[0].GetTypes().Single( x => x.Name == "TopType" ).BaseType!.Name );
    }

    [TestMethod]
    public async Task LoadPackage_ShouldInstallIndirectDependencies()
    {
        AddGraph();

        await LoadAsync( "Top" );

        AssertInstalled( "Top", "Mid", "Other", "Leaf" );
    }

    [TestMethod]
    public async Task LoadPackage_ShouldInstallTheRest_WhenOneDependencyIsAlreadyInstalled()
    {
        AddGraph();

        await LoadAsync( "Mid" );
        await LoadAsync( "Top" );

        AssertInstalled( "Top", "Mid", "Other", "Leaf" );
    }

    [TestMethod]
    public async Task LoadPackage_ShouldThrow_WhenADependencyIsMissing()
    {
        _feed.Add( "Top", "1.0.0", "Missing 1.0.0" );

        var ex = await Assert.ThrowsAsync<Exception>( () => LoadAsync( "Top" ) );

        StringAssert.Contains( ex.Message, "Missing" );
    }

    [TestMethod]
    public async Task LoadPackage_ShouldLoadAssemblies_AfterAnInterruptedInstall()
    {
        _feed.Add( "Top", "1.0.0" );

        var folder = Directory.CreateDirectory( Path.Combine( _packages, "top", "1.0.0" ) ).FullName;
        await File.WriteAllTextAsync( Path.Combine( folder, "Top.1.0.0.nupkg" ), "", TestContext.CancellationToken );

        var assemblies = await LoadAsync( "Top" );

        Assert.AreEqual( "Top", assemblies.Single().GetName().Name );
    }

    [TestMethod]
    public async Task LoadPackage_ShouldNotWriteOutsideThePackageFolder()
    {
        _feed.Add( "Top", "1.0.0" ).AddEntry( "Top", "1.0.0", "../../../escaped.txt", "escaped" );

        await Assert.ThrowsAsync<UnsafePackageEntryException>( () => LoadAsync( "Top" ) );

        Assert.IsEmpty( Directory.GetFiles( _root, "escaped.txt", SearchOption.AllDirectories ) );
    }

    [TestMethod]
    [DataRow( "net8.0", "net462 net8.0 netstandard2.0" )]
    [DataRow( "net6.0", "net45 net6.0 netstandard2.0" )]
    [DataRow( "netcoreapp3.1", "net472 netcoreapp3.1 netstandard2.0" )]
    [DataRow( "netstandard2.1", "net472 netstandard2.0 netstandard2.1 xamarinios10" )]
    public async Task LoadPackage_ShouldLoadTheNearestFramework( string expected, string available )
    {
        // Each framework's assembly carries its position in the list as its version.
        var frameworks = available.Split( ' ' );
        _feed.Add( "Top", "1.0.0", frameworks.Select( ( x, i ) => (x, i) ).ToDictionary( x => $"lib/{x.x}/Top.dll", x => PackageFeed.Compile( "Top", $"{x.i + 1}.0.0" ) ) );

        var assemblies = await LoadAsync( "Top" );

        Assert.AreEqual( expected, frameworks[assemblies.Single().GetName().Version!.Major - 1] );
    }

    [TestMethod]
    public async Task LoadPackage_ShouldFindANativeLibrary()
    {
        const string source =
            """
            using System.Runtime.InteropServices;

            public static class Checksum
            {
                [DllImport( "xsnative", EntryPoint = "CompressionNative_Crc32" )]
                private static extern uint Crc32( uint crc, byte[] buffer, int length );

                public static uint Compute( byte[] buffer ) => Crc32( 0, buffer, buffer.Length );
            }
            """;

        // The runtime's own compression library, under a name only the package has.
        var (prefix, extension) = OperatingSystem.IsWindows() ? ("", ".dll") : ("lib", OperatingSystem.IsMacOS() ? ".dylib" : ".so");
        var library = Path.Combine( Path.GetDirectoryName( typeof( object ).Assembly.Location )!, $"{prefix}System.IO.Compression.Native{extension}" );

        _feed.Add( "Top", "1.0.0", new Dictionary<string, byte[]>
        {
            ["lib/netstandard2.0/Top.dll"] = PackageFeed.Compile( "Top", source: source ),
            [$"runtimes/{RuntimeInformation.RuntimeIdentifier}/native/{prefix}xsnative{extension}"] = await File.ReadAllBytesAsync( library, TestContext.CancellationToken )
        } );

        var assemblies = await LoadAsync( "Top" );
        var result = assemblies.Single().GetType( "Checksum" )!.GetMethod( "Compute" )!.Invoke( null, ["123456789"u8.ToArray()] );

        Assert.AreEqual( 0xCBF43926u, result ); // the published CRC-32 check value
    }

    [TestMethod]
    public async Task LoadPackage_ShouldSkipAFile_ThatIsNotAnAssembly()
    {
        _feed.Add( "Top", "1.0.0", new Dictionary<string, byte[]>
        {
            ["lib/netstandard2.0/Top.dll"] = PackageFeed.Compile( "Top" ),
            ["lib/netstandard2.0/Native.dll"] = [1, 2, 3]
        } );

        var assemblies = await LoadAsync( "Top" );

        Assert.AreEqual( "Top", assemblies.Single().GetName().Name );
    }

    private void AddGraph()
    {
        _feed.Add( "Leaf", "1.0.0" ).Add( "Mid", "1.0.0", "Leaf 1.0.0" ).Add( "Other", "1.0.0" ).Add( "Top", "1.0.0", "Mid 1.0.0", "Other 1.0.0" );
    }

    private void AssertInstalled( params string[] ids )
    {
        foreach ( var id in ids )
            Assert.IsTrue( File.Exists( Path.Combine( _packages, id.ToLowerInvariant(), "1.0.0", "lib", "netstandard2.0", $"{id}.dll" ) ), $"{id} is not installed." );
    }

    // Uses the public constructor, so the packages folder comes from the environment.
    private async Task<List<Assembly>> LoadAsync( string id )
    {
        var original = Environment.GetEnvironmentVariable( PackagesVariable );
        Environment.SetEnvironmentVariable( PackagesVariable, _packages );

        ReferenceManager manager;

        try
        {
            manager = new ReferenceManager();
        }
        finally
        {
            Environment.SetEnvironmentVariable( PackagesVariable, original );
        }

        return [.. await manager.LoadPackageAsync( id, "1.0.0", _feed.Path, cancellation: TestContext.CancellationToken )];
    }
}
