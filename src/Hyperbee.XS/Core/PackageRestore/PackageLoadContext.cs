#if !NETSTANDARD
using System.Reflection;
using System.Runtime.Loader;

namespace Hyperbee.XS.Core;

/// <summary>
/// Loads package assemblies, their satellite resources and their native libraries, sharing
/// the host's copy of an assembly when the host has one that is new enough.
/// </summary>
internal sealed class PackageLoadContext : AssemblyLoadContext
{
    // A package that extends XS must see the types XS itself uses, whatever version of
    // them it was built against.
    private static readonly HashSet<string> SharedAssemblies = new( StringComparer.OrdinalIgnoreCase )
    {
        "Hyperbee.XS",
        "Hyperbee.Expressions",
        "Hyperbee.Collections",
        "Parlot"
    };

    private static readonly AssemblyLoadContext Host = GetLoadContext( typeof( PackageLoadContext ).Assembly ) ?? Default;

    private readonly object _sync = new();
    private readonly Dictionary<string, string> _assemblyPaths = new( StringComparer.OrdinalIgnoreCase );
    private readonly Dictionary<string, string> _resourcePaths = new( StringComparer.OrdinalIgnoreCase );
    private readonly Dictionary<string, string> _nativePaths = new( StringComparer.OrdinalIgnoreCase );

    public PackageLoadContext() : base( "XS-Context", isCollectible: true ) { }

    /// <summary>
    /// Finds an assembly that the host does not have itself, but knows of, such as one of an application that
    /// it shows the types of. Null when there is none.
    /// </summary>
    public Func<AssemblyName, Assembly> FindAssembly { get; set; }

    /// <summary>
    /// Loads the assemblies of a restored set of packages.
    /// </summary>
    /// <returns>The assemblies in order, each from this context or from the host.</returns>
    public IReadOnlyList<Assembly> LoadPackages( IReadOnlyCollection<PackageAssets> packages )
    {
        lock ( _sync )
        {
            // Decide where every assembly comes from before loading any, so a conflict
            // leaves the context as it was.

            var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            var selected = new List<(string Name, string Path, Assembly Existing)>();

            foreach ( var path in packages.SelectMany( x => x.Assemblies ) )
            {
                if ( !TryGetAssemblyName( path, out var name ) || !seen.Add( name.Name! ) )
                    continue;

                var existing = FindByName( Assemblies, name.Name );

                if ( existing != null && existing.GetName().Version < name.Version )
                    throw new InvalidOperationException( $"{name.Name} {existing.GetName().Version} is already loaded, and this package needs {name.Version}. Load the package that needs the newer version first." );

                if ( existing == null && TryGetHostAssembly( name, out var host ) )
                    existing = host;

                selected.Add( (name.Name, path, existing) );
            }

            foreach ( var (name, path, existing) in selected )
            {
                if ( existing == null )
                    _assemblyPaths[name] = path;
            }

            foreach ( var path in packages.SelectMany( x => x.Resources ) )
            {
                var culture = Path.GetFileName( Path.GetDirectoryName( path ) );
                _resourcePaths.TryAdd( GetResourceKey( culture, Path.GetFileNameWithoutExtension( path ) ), path );
            }

            foreach ( var path in packages.SelectMany( x => x.NativeLibraries ) )
            {
                AddNativeLibrary( path );
            }

            return [.. selected.Select( x => x.Existing ?? LoadFromAssemblyPath( x.Path ) )];
        }
    }

    protected override Assembly Load( AssemblyName assemblyName )
    {
        lock ( _sync )
        {
            if ( !string.IsNullOrEmpty( assemblyName.CultureName ) )
            {
                return _resourcePaths.TryGetValue( GetResourceKey( assemblyName.CultureName, assemblyName.Name ), out var resourcePath )
                    ? LoadFromAssemblyPath( resourcePath )
                    : null;
            }

            if ( _assemblyPaths.TryGetValue( assemblyName.Name!, out var path ) )
                return LoadFromAssemblyPath( path );
        }

        return TryGetHostAssembly( assemblyName, out var host ) ? host : null;
    }

    protected override nint LoadUnmanagedDll( string unmanagedDllName )
    {
        lock ( _sync )
        {
            return _nativePaths.TryGetValue( unmanagedDllName, out var path )
                ? LoadUnmanagedDllFromPath( path )
                : 0;
        }
    }

    private bool TryGetHostAssembly( AssemblyName name, out Assembly assembly )
    {
        assembly = FindByName( Host.Assemblies, name.Name );

        if ( assembly == null )
        {
            try
            {
                assembly = Host.LoadFromAssemblyName( new AssemblyName( name.Name! ) );
            }
            catch ( Exception ex ) when ( ex is FileNotFoundException or FileLoadException or BadImageFormatException )
            {
                assembly = FindAssembly?.Invoke( name );
            }

            if ( assembly == null )
                return false;
        }

        if ( SharedAssemblies.Contains( name.Name! ) || name.Version == null || assembly.GetName().Version >= name.Version )
            return true;

        assembly = null;
        return false;
    }

    private static Assembly FindByName( IEnumerable<Assembly> assemblies, string name )
        => assemblies.FirstOrDefault( x => string.Equals( x.GetName().Name, name, StringComparison.OrdinalIgnoreCase ) );

    // DllImport may name a library with or without its prefix and extension.
    private void AddNativeLibrary( string path )
    {
        var name = Path.GetFileNameWithoutExtension( path );

        _nativePaths.TryAdd( Path.GetFileName( path ), path );
        _nativePaths.TryAdd( name, path );

        if ( name.StartsWith( "lib", StringComparison.Ordinal ) )
            _nativePaths.TryAdd( name[3..], path );
    }

    private static string GetResourceKey( string culture, string name ) => $"{culture}/{name}";

    // A lib folder can hold a native library, which has no assembly name.
    private static bool TryGetAssemblyName( string path, out AssemblyName name )
    {
        try
        {
            name = AssemblyName.GetAssemblyName( path );
            return true;
        }
        catch ( BadImageFormatException )
        {
            name = null;
            return false;
        }
    }
}
#endif
