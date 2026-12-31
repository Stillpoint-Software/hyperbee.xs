using System.Reflection;
#if !NETSTANDARD
using System.Runtime.Loader;
#endif
using Hyperbee.XS.Internal;
#if !NETSTANDARD
using NuGet.Common;
using NuGet.Configuration;
using NuGet.Packaging;
#endif

namespace Hyperbee.XS.Core;

public class ReferenceManager
{
    public const string DefaultNuGetSource = "https://api.nuget.org/v3/index.json";

#if !NETSTANDARD
    private readonly string _globalPackagesFolder;
    private readonly List<PackageSource> _nugetSources = [new( DefaultNuGetSource )];
#else
    private readonly List<string> _nugetSources = [DefaultNuGetSource];
#endif
    private readonly PackageLoadContext _assemblyLoadContext = new();

    // The first assembly that has a type gives it to the script, so all of these keep their order

    // Host assemblies that a package depends on.
    private readonly OrderedSet<Assembly> _sharedAssemblies = [];

    private readonly OrderedSet<Assembly> _assemblyReferences =
    [
        typeof(string).Assembly,
        typeof(Enumerable).Assembly,

        // Without it, "Console" is Internal.Console of the core library, which only writes text
        typeof(Console).Assembly
    ];

    public static ReferenceManager Create( params Assembly[] references )
    {
        var referenceManager = new ReferenceManager();
        referenceManager.AddReference( references );
        return referenceManager;
    }

    public ReferenceManager()
    {
#if !NETSTANDARD
        var settings = Settings.LoadDefaultSettings( null );
        _globalPackagesFolder = SettingsUtility.GetGlobalPackagesFolder( settings );
#endif
    }

#if !NETSTANDARD
    internal ReferenceManager( string globalPackagesFolder, IEnumerable<PackageSource> sources )
    {
        _globalPackagesFolder = globalPackagesFolder;
        _nugetSources = [.. sources];
    }
#endif

    public IEnumerable<Assembly> PackageAssemblies => _assemblyLoadContext.Assemblies;
    public IEnumerable<Assembly> ReferenceAssemblies => _assemblyReferences;
    public IEnumerable<Assembly> Assemblies => _assemblyReferences.Concat( _assemblyLoadContext.Assemblies ).Concat( _sharedAssemblies );

    public void AddSource( string source )
    {
        AddSources( (IEnumerable<string>) [source] );
    }

#if !NETSTANDARD
    /// <summary>
    /// Adds a source that needs more than an address, such as one with credentials.
    /// </summary>
    public void AddSource( PackageSource source )
    {
        ThrowIf.Null( source );

        // Assume newly added sources should be used first
        _nugetSources.Insert( 0, source );
    }
#endif

    public void AddSources( IEnumerable<string> sources )
    {
        // Assume newly added sources should be used first
#if !NETSTANDARD
        _nugetSources.InsertRange( 0, sources.Select( source => new PackageSource( source ) ) );
#else
        _nugetSources.InsertRange( 0, sources );
#endif
    }

    public void AddSources( params string[] sources )
    {
        AddSources( (IEnumerable<string>) sources );
    }

    public ReferenceManager AddReference( Assembly assembly )
    {
        _assemblyReferences.Add( assembly );
        return this;
    }

    public ReferenceManager AddReference( IEnumerable<Assembly> assemblies )
    {
        _assemblyReferences.AddRange( assemblies );
        return this;
    }

    public ReferenceManager AddReference( params Assembly[] assemblies )
    {
        if ( assemblies == null || assemblies.Length == 0 )
            return this;

        _assemblyReferences.AddRange( assemblies );

        return this;
    }

    public Assembly LoadFromAssemblyPath( string assemblyPath )
    {
        // Get the assembly name from the path
        var assemblyName = AssemblyName.GetAssemblyName( assemblyPath );

        // Check if the assembly with the same name and version is already loaded
        var referenceAssembly = ReferenceAssemblies //_assemblyLoadContext.
            .FirstOrDefault( a => a.GetName().Name == assemblyName.Name && a.GetName().Version == assemblyName.Version );

        if ( referenceAssembly != null )
        {
            _assemblyLoadContext.LoadFromAssemblyPath( referenceAssembly.Location );
            return referenceAssembly;
        }

        return _assemblyLoadContext.LoadFromAssemblyPath( assemblyPath );
    }

    // Everything from here to the end of the NuGet region is compiled out of the
    // netstandard2.1 asset. NuGet.Configuration, NuGet.Protocol and NuGet.Packaging
    // ship lib/net472 and lib/net8.0 only, with no netstandard asset at any version,
    // so a netstandard2.1 build cannot reference them at all. The netstandard2.1
    // ReferenceManager therefore keeps assembly registration and path loading, which
    // is what Hyperbee.Templating's XS provider uses, and drops NuGet package
    // acquisition. Downlevel consumers that need `package` directives can reference
    // the net10.0 or net11.0 asset instead.
#if !NETSTANDARD

    /// <summary>
    /// Gives packages the assemblies that the host does not have itself, but knows of. A package takes one when
    /// it is new enough, as it does with those of the host.
    /// </summary>
    internal ReferenceManager ShareWithPackages( Func<AssemblyName, Assembly> find )
    {
        _assemblyLoadContext.FindAssembly = find;
        return this;
    }

    /// <summary>
    /// Restores a package with everything it depends on, and loads their assemblies.
    /// </summary>
    /// <param name="packageId">The package id.</param>
    /// <param name="version">An exact version. Null or "latest" takes the newest stable version from the first source that has the package.</param>
    /// <param name="source">The only source to use. Null searches every added source, for the package and for each dependency.</param>
    /// <param name="logger">Receives NuGet's messages.</param>
    /// <param name="cancellation">Cancels the restore.</param>
    /// <returns>The assemblies of the package first, then those of its dependencies.</returns>
    public async Task<IEnumerable<Assembly>> LoadPackageAsync( string packageId, string version = default, string source = null, ILogger logger = default, CancellationToken cancellation = default )
    {
        var result = await RestorePackageAsync( packageId, version, source, logger, cancellation ).ConfigureAwait( false );
        return result.Assemblies;
    }

    /// <summary>
    /// Restores and loads a package as <see cref="LoadPackageAsync"/> does, and also returns
    /// the exact version and hashes of every package, which is what a lock file needs.
    /// </summary>
    public async Task<PackageRestoreResult> RestorePackageAsync( string packageId, string version = default, string source = null, ILogger logger = default, CancellationToken cancellation = default )
    {
        ThrowIf.Null( packageId );

        using var resolver = CreateResolver( source, logger );

        var packages = await resolver.RestoreAsync( packageId, version, cancellation ).ConfigureAwait( false );
        var result = LoadPackages( resolver, packages );

        if ( result.Assemblies.Count == 0 )
            throw new InvalidOperationException( $"Failed to fetch package: {packageId} and its dependencies have no assemblies for this runtime." );

        return result;
    }

    /// <summary>
    /// Restores and loads exactly the packages in a lock.
    /// </summary>
    /// <remarks>
    /// Refuses a missing or floating version, a package whose content does not match its
    /// hash, an installed file that differs from the package it came from, and a lock that
    /// leaves out a dependency. Nothing is loaded unless every package passes.
    /// </remarks>
    /// <param name="packages">Every package to restore, dependencies included.</param>
    /// <param name="source">The only source to use. Null searches every added source.</param>
    /// <param name="logger">Receives NuGet's messages.</param>
    /// <param name="cancellation">Cancels the restore.</param>
    public async Task<PackageRestoreResult> RestoreLockedAsync( IEnumerable<LockedPackage> packages, string source = null, ILogger logger = default, CancellationToken cancellation = default )
    {
        ThrowIf.Null( packages );

        using var resolver = CreateResolver( source, logger );

        var restored = await resolver.RestoreLockedAsync( [.. packages], cancellation ).ConfigureAwait( false );
        return LoadPackages( resolver, restored );
    }

    private PackageResolver CreateResolver( string source, ILogger logger )
    {
        // A named source may be one that was added with credentials.
        var sources = source == null
            ? _nugetSources
            : [_nugetSources.Find( x => x.Source == source ) ?? new PackageSource( source )];

        return new PackageResolver( _globalPackagesFolder, sources, logger );
    }

    private PackageRestoreResult LoadPackages( PackageResolver resolver, IReadOnlyList<ResolvedPackage> packages )
    {
        var assemblies = _assemblyLoadContext.LoadPackages( [.. packages.Select( resolver.GetAssets )] );

        // An assembly the host supplies is not in the load context, so it is kept here for
        // scripts to resolve types from.
        foreach ( var assembly in assemblies )
        {
            if ( AssemblyLoadContext.GetLoadContext( assembly ) != _assemblyLoadContext )
                _sharedAssemblies.Add( assembly );
        }

        return new PackageRestoreResult( packages, assemblies );
    }

#else

    /// <summary>
    /// Stands in for <c>AssemblyLoadContext</c>, which netstandard2.1 does not carry.
    /// </summary>
    /// <remarks>
    /// The netstandard2.1 contract exposes no usable <c>System.Runtime.Loader</c>: the
    /// named, collectible constructor, the <c>Assemblies</c> property and the
    /// <c>Load</c> override all arrived with .NET Core 3.0 and are not part of the
    /// standard. This shim keeps the two members ReferenceManager actually calls,
    /// backed by <see cref="Assembly.LoadFrom(string)"/> into the default context.
    /// Scripts loaded through the netstandard2.1 asset are therefore not isolated and
    /// not collectible. That is acceptable here because the netstandard2.1 asset also
    /// has no NuGet package acquisition, so the only assemblies it loads are ones the
    /// host handed it by path.
    /// </remarks>
    private class PackageLoadContext
    {
        private readonly List<Assembly> _assemblies = [];

        public IEnumerable<Assembly> Assemblies => _assemblies;

        public Assembly LoadFromAssemblyPath( string assemblyPath )
        {
            var assembly = Assembly.LoadFrom( assemblyPath );

            if ( !_assemblies.Contains( assembly ) )
                _assemblies.Add( assembly );

            return assembly;
        }
    }

#endif
}
