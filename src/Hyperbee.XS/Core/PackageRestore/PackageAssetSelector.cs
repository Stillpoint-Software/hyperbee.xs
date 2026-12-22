#if !NETSTANDARD
using System.Runtime.InteropServices;
using NuGet.Client;
using NuGet.ContentModel;
using NuGet.Frameworks;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.RuntimeModel;

namespace Hyperbee.XS.Core;

/// <summary>
/// The files of one package that this process should load, as full paths.
/// </summary>
internal sealed record PackageAssets( IReadOnlyList<string> Assemblies, IReadOnlyList<string> Resources, IReadOnlyList<string> NativeLibraries )
{
    public IEnumerable<string> All => Assemblies.Concat( Resources ).Concat( NativeLibraries );
}

/// <summary>
/// Chooses dependency groups and files for the running process by NuGet's own framework
/// and runtime-identifier rules.
/// </summary>
internal sealed class PackageAssetSelector
{
    // Tried in order. The later ones keep packages usable that ship nothing for plain
    // .NET: Windows-only packages on Windows, and .NET Framework packages, which the SDK
    // also accepts as a last resort (NU1701).
    private readonly NuGetFramework[] _frameworks;
    private readonly string _runtimeIdentifier;
    private readonly ManagedCodeConventions _conventions;

    public static PackageAssetSelector Current { get; } = new( GetCurrentFrameworks(), GetPortableRuntimeIdentifier() );

    public PackageAssetSelector( NuGetFramework[] frameworks, string runtimeIdentifier )
    {
        _frameworks = frameworks;
        _runtimeIdentifier = runtimeIdentifier;
        _conventions = new ManagedCodeConventions( CreateRuntimeGraph( runtimeIdentifier ) );
    }

    public IReadOnlyList<PackageDependency> SelectDependencies( IEnumerable<PackageDependencyGroup> groups )
    {
        var available = groups.ToList();

        foreach ( var framework in _frameworks )
        {
            var nearest = NuGetFrameworkUtility.GetNearest( available, framework );

            if ( nearest != null )
                return [.. nearest.Packages];
        }

        return [];
    }

    public PackageAssets SelectAssets( string packageFolder, IEnumerable<string> packageFiles )
    {
        var items = new ContentItemCollection();
        items.Load( packageFiles );

        // One framework is chosen for the whole package. Reference assemblies count, because
        // a package with only those for a framework says the framework supplies the rest.
        var chosen = Array.Find( _frameworks, framework =>
            Find( framework, _conventions.Patterns.RuntimeAssemblies ) != null ||
            Find( framework, _conventions.Patterns.CompileRefAssemblies ) != null ||
            Find( framework, _conventions.Patterns.ResourceAssemblies ) != null ) ?? _frameworks[0];

        return new PackageAssets(
            Select( _conventions.Patterns.RuntimeAssemblies ),
            Select( _conventions.Patterns.ResourceAssemblies ),
            Select( _conventions.Patterns.NativeLibraries )
        );

        ContentItemGroup Find( NuGetFramework framework, PatternSet patterns )
            => items.FindBestItemGroup( _conventions.Criteria.ForFrameworkAndRuntime( framework, _runtimeIdentifier ), patterns );

        IReadOnlyList<string> Select( PatternSet patterns )
        {
            var group = Find( chosen, patterns );

            // "_._" marks a framework as supported with nothing to load.
            return group == null
                ? []
                :
                [
                    .. group.Items
                        .Select( item => item.Path )
                        .Where( path => !path.EndsWith( "/_._", StringComparison.Ordinal ) )
                        .Select( path => Path.GetFullPath( Path.Combine( packageFolder, path ) ) )
                ];
        }
    }

    private static NuGetFramework[] GetCurrentFrameworks()
    {
        var current = $"net{Environment.Version.Major}.{Environment.Version.Minor}";
        var frameworks = new List<NuGetFramework> { NuGetFramework.Parse( current ) };

        if ( OperatingSystem.IsWindows() )
        {
            var windows = Environment.OSVersion.Version;
            frameworks.Add( NuGetFramework.Parse( $"{current}-windows{windows.Major}.{windows.Minor}.{windows.Build}" ) );
        }

        frameworks.Add( NuGetFramework.Parse( "net481" ) );

        return [.. frameworks];
    }

    // Packages are laid out by portable identifier (win-x64, linux-x64). A distribution's
    // own build of .NET can report a specific one instead, such as ubuntu.24.04-x64.
    private static string GetPortableRuntimeIdentifier()
    {
        var architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var identifier = RuntimeInformation.RuntimeIdentifier;

        if ( OperatingSystem.IsWindows() )
            return $"win-{architecture}";

        if ( OperatingSystem.IsMacOS() )
            return $"osx-{architecture}";

        if ( OperatingSystem.IsLinux() )
        {
            var musl = identifier.Contains( "musl", StringComparison.Ordinal ) || identifier.StartsWith( "alpine", StringComparison.Ordinal );
            return musl ? $"linux-musl-{architecture}" : $"linux-{architecture}";
        }

        return identifier;
    }

    // The portable part of NuGet's runtime graph: each identifier falls back to its
    // system, then to unix where that applies, then to any.
    private static RuntimeGraph CreateRuntimeGraph( string runtimeIdentifier )
    {
        var separator = runtimeIdentifier.LastIndexOf( '-' );

        if ( separator < 0 )
            return new RuntimeGraph( [new RuntimeDescription( runtimeIdentifier, ["any"] ), new RuntimeDescription( "any" )] );

        var system = runtimeIdentifier[..separator];
        var architecture = runtimeIdentifier[(separator + 1)..];

        var descriptions = new List<RuntimeDescription> { new( "any" ) };

        switch ( system )
        {
            case "win":
                Add( "win", null );
                break;

            case "linux-musl":
                Add( "unix", null );
                Add( "linux", "unix" );
                Add( "linux-musl", "linux" );
                break;

            default:
                Add( "unix", null );
                Add( system, "unix" );
                break;
        }

        return new RuntimeGraph( descriptions );

        void Add( string name, string parent )
        {
            string[] inherited = parent == null ? [name] : [name, $"{parent}-{architecture}"];

            descriptions.Add( new RuntimeDescription( name, [parent ?? "any"] ) );
            descriptions.Add( new RuntimeDescription( $"{name}-{architecture}", inherited ) );
        }
    }
}
#endif
