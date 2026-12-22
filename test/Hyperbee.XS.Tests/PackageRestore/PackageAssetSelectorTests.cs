using Hyperbee.XS.Core;
using NuGet.Frameworks;

namespace Hyperbee.XS.Tests.PackageRestore;

[TestClass]
public class PackageAssetSelectorTests
{
    [TestMethod]
    [DataRow( "net11.0", "net10.0", "net10.0 net462 net8.0 net9.0 netstandard2.0" )]
    [DataRow( "net10.0", "net10.0", "net10.0 net462 net8.0 net9.0 netstandard2.0" )]
    [DataRow( "net11.0", "net8.0", "net462 net8.0 netstandard2.0" )]
    [DataRow( "net11.0", "net6.0", "net20 net35 net40 net45 net6.0 netstandard1.0 netstandard1.3 netstandard2.0" )]
    [DataRow( "net11.0", "net6.0", "net6.0 netstandard2.0 netstandard2.1" )]
    [DataRow( "net11.0", "net8.0", "net8.0 net8.0-windows7.0" )]
    [DataRow( "net11.0", "net11.0", "net11.0 net11.0-windows7.0" )]
    [DataRow( "net11.0", "netcoreapp3.1", "net472 netcoreapp3.1" )]
    [DataRow( "net10.0", "netstandard2.0", "net11.0 netstandard2.0" )]
    public void SelectAssets_ShouldFollowNuGetsFrameworkRules( string running, string expected, string available )
    {
        var assets = Select( running, "win-x64", [.. available.Split( ' ' ).Select( x => $"lib/{x}/Top.dll" )] );

        Assert.AreEqual( $"lib/{expected}/Top.dll", assets.Assemblies.Single() );
    }

    [TestMethod]
    public void SelectAssets_ShouldFallBack_WhenNothingSupportsPlainNet()
    {
        var selector = new PackageAssetSelector( [NuGetFramework.Parse( "net11.0" ), NuGetFramework.Parse( "net11.0-windows10.0" ), NuGetFramework.Parse( "net481" )], "win-x64" );

        Assert.AreEqual( "lib/net8.0-windows7.0/Top.dll", Relative( selector, "lib/net8.0-windows7.0/Top.dll", "lib/net48/Top.dll" ).Assemblies.Single() );
        Assert.AreEqual( "lib/net48/Top.dll", Relative( selector, "lib/net48/Top.dll" ).Assemblies.Single() );
    }

    [TestMethod]
    public void SelectAssets_ShouldLoadNothing_WhenTheFrameworkIsMarkedAsBuiltIn()
    {
        var selector = new PackageAssetSelector( [NuGetFramework.Parse( "net11.0" ), NuGetFramework.Parse( "net481" )], "win-x64" );

        Assert.IsEmpty( Relative( selector, "lib/net8.0/_._", "lib/net462/Top.dll" ).Assemblies );
    }

    [TestMethod]
    public void SelectAssets_ShouldNotFallBack_WhenThePackageHasAReferenceForPlainNet()
    {
        // System.Runtime 4.3.0 is laid out this way.
        var selector = new PackageAssetSelector( [NuGetFramework.Parse( "net11.0" ), NuGetFramework.Parse( "net481" )], "win-x64" );

        Assert.IsEmpty( Relative( selector, "ref/netstandard1.5/Top.dll", "lib/net462/Top.dll" ).Assemblies );
    }

    [TestMethod]
    [DataRow( "win-x64", "runtimes/win/lib/net8.0/Top.dll", "runtimes/win-x64/native/sql.dll" )]
    [DataRow( "win-arm64", "runtimes/win/lib/net8.0/Top.dll", "runtimes/win-arm64/native/sql.dll" )]
    [DataRow( "linux-x64", "runtimes/unix/lib/net8.0/Top.dll", "runtimes/linux-x64/native/libsql.so" )]
    [DataRow( "linux-musl-x64", "runtimes/unix/lib/net8.0/Top.dll", "runtimes/linux-musl-x64/native/libsql.so" )]
    [DataRow( "osx-arm64", "runtimes/unix/lib/net8.0/Top.dll", "runtimes/osx-arm64/native/libsql.dylib" )]
    public void SelectAssets_ShouldPreferFilesForTheRunningPlatform( string runtimeIdentifier, string assembly, string native )
    {
        var assets = Select( "net11.0", runtimeIdentifier,
            "lib/net8.0/Top.dll",
            "runtimes/win/lib/net8.0/Top.dll",
            "runtimes/unix/lib/net8.0/Top.dll",
            "runtimes/win-x64/native/sql.dll",
            "runtimes/win-arm64/native/sql.dll",
            "runtimes/linux-x64/native/libsql.so",
            "runtimes/linux-musl-x64/native/libsql.so",
            "runtimes/osx-arm64/native/libsql.dylib" );

        Assert.AreEqual( assembly, assets.Assemblies.Single() );
        Assert.AreEqual( native, assets.NativeLibraries.Single() );
    }

    [TestMethod]
    public void SelectAssets_ShouldKeepSatelliteResourcesApart()
    {
        var assets = Select( "net11.0", "win-x64", "lib/net8.0/Top.dll", "lib/net8.0/fr/Top.resources.dll", "lib/net8.0/de/Top.resources.dll" );

        Assert.AreEqual( "lib/net8.0/Top.dll", assets.Assemblies.Single() );
        Assert.HasCount( 2, assets.Resources );
    }

    private static PackageAssets Select( string running, string runtimeIdentifier, params string[] files )
        => Relative( new PackageAssetSelector( [NuGetFramework.Parse( running )], runtimeIdentifier ), files );

    private static PackageAssets Relative( PackageAssetSelector selector, params string[] files )
    {
        var folder = Path.GetFullPath( Path.Combine( Path.GetTempPath(), "package" ) );
        var assets = selector.SelectAssets( folder, files );

        return new PackageAssets( Trim( assets.Assemblies ), Trim( assets.Resources ), Trim( assets.NativeLibraries ) );

        IReadOnlyList<string> Trim( IReadOnlyList<string> paths ) => [.. paths.Select( x => Path.GetRelativePath( folder, x ).Replace( '\\', '/' ) )];
    }
}
