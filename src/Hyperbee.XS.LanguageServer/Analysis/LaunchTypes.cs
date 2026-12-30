using System.Reflection;
using System.Text.Json.Nodes;
using Hyperbee.XS.DebugAdapter;
using Microsoft.Extensions.Configuration;

namespace Hyperbee.XS.LanguageServer.Analysis;

/// <summary>
/// What a launch configuration says about the types that a script can use.
/// </summary>
internal sealed record LaunchTypes
{
    public string Name { get; init; } = "";

    /// <summary>
    /// Where relative paths start.
    /// </summary>
    public string Folder { get; init; } = "";

    /// <summary>
    /// The assembly of the application whose services the script uses, or null.
    /// </summary>
    public string? Application { get; init; }
    public IReadOnlyList<string> References { get; init; } = [];
    public IReadOnlyList<string> Packages { get; init; } = [];
    public bool HasConfiguration { get; init; }

    public static LaunchTypes? Read( JsonNode? node )
    {
        return node is not JsonObject json ? null : new LaunchTypes
        {
            Name = (string?) json["name"] ?? "",
            Folder = (string) json["folder"]!,
            Application = (string?) json["application"],
            References = Texts( "references" ),
            Packages = Texts( "packages" ),
            HasConfiguration = (bool?) json["configuration"] ?? false
        };

        string[] Texts( string name ) => [.. (json[name] as JsonArray ?? []).Select( item => (string) item! )];
    }
}

/// <summary>
/// The assemblies of a launch configuration, as copies in memory. No code of them runs: not the method that sets up
/// the services either.
/// </summary>
internal sealed class LaunchAssemblies
{
    private static int _count;

    private readonly HostLoadContext _context;
    private readonly string[] _files;
    private readonly Dictionary<string, (DateTime, long)> _stamps;
    private Dictionary<string, (DateTime, long)>? _seen;

    public string ContextName => _context.Name!;
    public IReadOnlyList<Assembly> Assemblies { get; }

    /// <summary>
    /// Why some of the types are not known.
    /// </summary>
    public IReadOnlyList<string> Problems { get; }

    public LaunchAssemblies( LaunchTypes types )
    {
        var assemblies = new List<Assembly>();
        var problems = new List<string>();
        var application = types.Application == null ? null : Path.GetFullPath( types.Application, types.Folder );
        var references = types.References.Select( file => (Name: file, Path: Path.GetFullPath( file, types.Folder )) ).ToArray();

        _files = [.. references.Select( reference => reference.Path ).Prepend( application ).OfType<string>()];
        _stamps = ReadStamps(); // before the files are read, so that a change in between is seen
        _context = CreateContext( application, problems );

        if ( types.HasConfiguration || application != null )
            assemblies.Add( typeof( IConfiguration ).Assembly );

        if ( application != null )
        {
            Load( $"The application '{types.Application}'", application, " Build it first.", () => assemblies.AddRange( _context.AssembliesOf( _context.LoadApplication() ) ) );

            if ( _context.Problem is { } problem )
                problems.Add( problem );
        }

        foreach ( var (name, path) in references )
            Load( $"The reference '{name}'", path, "", () => assemblies.Add( _context.LoadReference( path ) ) );

        Assemblies = [.. assemblies.Distinct()];
        Problems = problems;

        void Load( string what, string path, string hint, Action load )
        {
            if ( !File.Exists( path ) )
            {
                problems.Add( $"{what} does not exist.{hint}" );
                return;
            }

            try
            {
                load();
            }
            catch ( RequestException exception )
            {
                problems.Add( exception.Message );
            }
            catch ( Exception exception ) when ( exception is IOException or BadImageFormatException or UnauthorizedAccessException or InvalidOperationException )
            {
                problems.Add( $"{what} can't be loaded. {exception.Message}" );
            }
        }
    }

    private static HostLoadContext CreateContext( string? application, List<string> problems )
    {
        var name = $"XS types {Interlocked.Increment( ref _count )}";

        try
        {
            return new HostLoadContext( File.Exists( application ) ? application : null, name, isCopy: true );
        }
        catch ( InvalidOperationException exception )
        {
            // The .deps.json of the application can't be read

            problems.Add( exception.Message );
            return new HostLoadContext( null, name, isCopy: true );
        }
    }

    /// <summary>
    /// Whether the files are other ones now. The first time says no, because a build can still be writing them.
    /// </summary>
    public bool HaveChanged()
    {
        var now = ReadStamps();
        var isStill = _seen != null && now.Count == _seen.Count && now.All( item => _seen.GetValueOrDefault( item.Key ) == item.Value );

        _seen = now;

        // A file that is gone will be built again

        return isStill && now.Any( item => _stamps.GetValueOrDefault( item.Key ) != item.Value );
    }

    /// <summary>
    /// The assembly of the application that a package can use too, so that both have the same types.
    /// </summary>
    public Assembly? FindForPackage( AssemblyName name )
    {
        try
        {
            return _context.FindForPackage( name );
        }
        catch ( Exception exception ) when ( exception is IOException or BadImageFormatException or UnauthorizedAccessException )
        {
            return null; // It is being built
        }
    }

    public void Unload() => _context.Unload();

    // All that a build writes beside the application, because the types of a project that it uses can change alone

    private Dictionary<string, (DateTime, long)> ReadStamps()
    {
        var stamps = new Dictionary<string, (DateTime, long)>();

        foreach ( var folder in _files.Select( file => Path.GetDirectoryName( file )! ).Distinct().Where( Directory.Exists ) )
        {
            try
            {
                foreach ( var file in new DirectoryInfo( folder ).EnumerateFiles( "*.dll" ) )
                    stamps[file.FullName] = (file.LastWriteTimeUtc, file.Length);
            }
            catch ( Exception exception ) when ( exception is IOException or UnauthorizedAccessException )
            {
                // It is being built
            }
        }

        return stamps;
    }
}
