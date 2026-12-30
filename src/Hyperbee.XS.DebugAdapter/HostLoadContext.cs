#nullable disable // the language server has it on

using System.Reflection;
using System.Runtime.Loader;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Loads an application of the user, with what it depends on, next to the adapter. What both have comes
/// from the adapter, because the script and the application pass each other such objects. The language server
/// uses this file too, to know the types.
/// </summary>
/// <param name="path">The application, or null when there are only references.</param>
/// <param name="name">A name for the context.</param>
/// <param name="isCopy">Whether to read the files into memory, so that they can be written, and the context can be unloaded.</param>
internal sealed class HostLoadContext( string path, string name = "XS application", bool isCopy = false ) : AssemblyLoadContext( name, isCopy )
{
    private readonly AssemblyDependencyResolver _resolver = path == null ? null : new( path );
    private readonly HashSet<string> _folders = []; // of references

    /// <summary>
    /// Why an assembly could not be loaded, which .NET reports as a missing file, or null.
    /// </summary>
    public string Problem { get; private set; }

    /// <summary>
    /// Loads the assembly of the application.
    /// </summary>
    /// <exception cref="RequestException">It needs a newer .NET.</exception>
    public Assembly LoadApplication()
    {
        var application = LoadFile( path );
        var needed = application.GetReferencedAssemblies().FirstOrDefault( name => name.Name == "System.Runtime" )?.Version?.Major;

        return needed > Environment.Version.Major
            ? throw new RequestException( $"'{Path.GetFileName( path )}' is built for .NET {needed}, and the {(IsCollectible ? "editor" : "debugger")} runs on .NET {Environment.Version.Major}. Install the .NET {needed} runtime, or build the application for .NET {Environment.Version.Major}." )
            : application;
    }

    /// <summary>
    /// The assembly of a file, when the application has one with that name.
    /// </summary>
    public Assembly Find( string file )
    {
        var name = AssemblyName.GetAssemblyName( file );

        return Assemblies.FirstOrDefault( assembly => assembly.GetName().Name == name.Name )
            ?? (_resolver?.ResolveAssemblyToPath( name ) == null ? null : LoadFromAssemblyName( name ));
    }

    /// <summary>
    /// Loads a reference, which finds what it needs in its own folder.
    /// </summary>
    public Assembly LoadReference( string file )
    {
        _folders.Add( Path.GetDirectoryName( file ) );
        return Find( file ) ?? LoadFile( file );
    }

    /// <summary>
    /// The assemblies whose types a script can name: the application, and the ones that it uses itself.
    /// </summary>
    public IEnumerable<Assembly> AssembliesOf( Assembly application )
    {
        yield return application;

        foreach ( var name in application.GetReferencedAssemblies() )
        {
            Assembly assembly;

            try
            {
                assembly = LoadFromAssemblyName( name );
            }
            catch ( Exception exception ) when ( exception is IOException or BadImageFormatException )
            {
                continue; // The application didn't need it either, up to here
            }

            // The System assemblies of .NET itself are known without this, and packages can have such names too

            if ( !name.Name!.StartsWith( "System.", StringComparison.Ordinal ) || Path.GetDirectoryName( assembly.Location ) != Path.GetDirectoryName( typeof( object ).Assembly.Location ) )
                yield return assembly;
        }
    }

    /// <summary>
    /// Gives the packages of the script the assemblies of the application, so that both use the same types. XS takes an
    /// assembly from the adapter when that has it in the same or a newer version, and .NET asks here when it does not.
    /// </summary>
    public void ShareWithPackages() => Default.Resolving += ( _, name ) => FindForPackage( name );

    /// <summary>
    /// The assembly of the application with a name, or null when it has none.
    /// </summary>
    public Assembly FindForPackage( AssemblyName name )
    {
        if ( !string.IsNullOrEmpty( name.CultureName ) )
            return null;

        return Assemblies.FirstOrDefault( assembly => assembly.GetName().Name == name.Name )
            ?? LoadFile( _resolver?.ResolveAssemblyToPath( name ) );
    }

    protected override Assembly Load( AssemblyName name )
    {
        if ( !string.IsNullOrEmpty( name.CultureName ) )
            return LoadFile( _resolver?.ResolveAssemblyToPath( name ) );

        var shared = FindShared( name.Name );

        if ( shared != null && (name.Version == null || shared.GetName().Version >= name.Version) )
            return shared;

        if ( shared != null && IsExchanged( name.Name ) )
        {
            Problem ??= $"The application uses {name.Name} {name.Version}, and the {(IsCollectible ? "editor" : "debugger")} has {shared.GetName().Version}. Use that version or an older one, or a newer version of the extension.";
            throw new FileLoadException( Problem );
        }

        return LoadFile( _resolver?.ResolveAssemblyToPath( name ) ?? FindInFolders( name.Name ) ?? FindInFrameworks( name.Name ) );
    }

    protected override nint LoadUnmanagedDll( string name ) =>
        _resolver?.ResolveUnmanagedDllToPath( name ) is { } file ? LoadUnmanagedDllFromPath( file ) : 0;

    private Assembly LoadFile( string file )
    {
        if ( file == null )
            return null;

        if ( !IsCollectible )
            return LoadFromAssemblyPath( file );

        using var content = new MemoryStream( File.ReadAllBytes( file ) );
        return LoadFromStream( content );
    }

    private string FindInFolders( string name ) => _folders.Select( folder => Path.Combine( folder, $"{name}.dll" ) ).FirstOrDefault( File.Exists );

    private static Assembly FindShared( string name )
    {
        try
        {
            var assembly = Default.LoadFromAssemblyName( new AssemblyName( name ) );
            return GetLoadContext( assembly ) == Default ? assembly : null; // and not one that came from the application
        }
        catch ( Exception exception ) when ( exception is IOException or BadImageFormatException )
        {
            return null;
        }
    }

    // A second copy of these would have other types with the same names

    private static bool IsExchanged( string name ) =>
        name.StartsWith( "Hyperbee.", StringComparison.OrdinalIgnoreCase ) || name.StartsWith( "Microsoft.Extensions.", StringComparison.OrdinalIgnoreCase );

    // ASP.NET Core and Windows Desktop are parts of the .NET installation, and the adapter starts without them.
    // They are in shared/<name>/<version>, next to the runtime.

    private static string FindInFrameworks( string name )
    {
        var runtime = new DirectoryInfo( Path.GetDirectoryName( typeof( object ).Assembly.Location )! );

        if ( runtime.Parent?.Parent is not { } shared )
            return null;

        return shared.EnumerateDirectories()
            .Where( framework => framework.Name != runtime.Parent.Name )
            .Select( framework => framework.EnumerateDirectories()
                .Select( folder => (folder.FullName, Version: Version.TryParse( folder.Name.Split( '-' )[0], out var version ) ? version : new Version( 0, 0 )) )
                .Where( folder => folder.Version.Major == Environment.Version.Major )
                .OrderByDescending( folder => folder.Version )
                .Select( folder => Path.Combine( folder.FullName, $"{name}.dll" ) )
                .FirstOrDefault() )
            .FirstOrDefault( File.Exists );
    }
}
