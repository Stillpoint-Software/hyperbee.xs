using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using NuGet.Configuration;
using NuGet.Versioning;
using Parlot.Fluent;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS.LanguageServer.Analysis;

/// <summary>
/// Reads a <c>package</c> line as the one of XS does, but only takes packages that are on this
/// computer. A script is parsed on every key press, and typing must never download anything.
/// </summary>
internal sealed class InstalledPackages : IParseExtension
{
    private static readonly string Folder = SettingsUtility.GetGlobalPackagesFolder( Settings.LoadDefaultSettings( null ) );

    private readonly HashSet<string> _loaded = new( StringComparer.OrdinalIgnoreCase );
    private readonly HashSet<string> _always = new( StringComparer.OrdinalIgnoreCase ); // those of the launch configuration
    private readonly HashSet<string> _requested = new( StringComparer.OrdinalIgnoreCase );
    private readonly List<Problem> _missing = [];
    private bool _isUsed;

    public ExtensionType Type => ExtensionType.Directive;

    public string Key => "package";

    /// <summary>
    /// A problem for each package of the last script that is not on this computer.
    /// </summary>
    public IReadOnlyList<Problem> Missing => _missing;

    /// <summary>
    /// True when a package was loaded after names were looked up, which can have been found missing then.
    /// </summary>
    public bool IsLate { get; private set; }

    /// <summary>
    /// True when packages are loaded that the last script does not name.
    /// </summary>
    public bool HasOthers => _loaded.Any( key => !_requested.Contains( key ) && !_always.Contains( key ) );

    /// <summary>
    /// Starts on a script.
    /// </summary>
    public void Start()
    {
        _requested.Clear();
        _missing.Clear();
        IsLate = false;
    }

    public void Finish() => _isUsed = true;

    /// <summary>
    /// Loads a package that no line of the script names, written as "Name" or "Name:1.2.3".
    /// </summary>
    /// <returns>Whether it is on this computer.</returns>
    public bool TryLoad( TypeResolver resolver, string package )
    {
        var parts = package.Split( ':', 2, StringSplitOptions.TrimEntries );
        var version = parts.Length == 2 ? parts[1].Trim( '"' ) : null;

        _always.Add( $"{parts[0]}:{version}" );
        return TryLoad( resolver, parts[0], version, CancellationToken.None );
    }

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        return Terms.NamespaceIdentifier()
            .And( OneOrDefault( Terms.Char( ':' ).SkipAnd( Terms.String() ) ) )
            .AndSkip( Terms.Char( ';' ) )
            .Then<Expression>( ( context, parts ) =>
            {
                var (name, versionText) = parts;
                var id = name.ToString()!;
                var version = versionText.Length == 0 ? null : versionText.ToString();

                if ( !TryLoad( ((XsContext) context).Resolver, id, version, context.CancellationToken ) )
                {
                    _missing.Add( new Problem( name.Offset, name.Offset + name.Length, ProblemSeverity.Warning,
                        $"The package {(version == null ? id : $"{id} {version}")} is not on this computer, so the rest of the script can't be checked. Run the script once to download it." ) );
                }

                return XsExpressionExtensions.Directive( $"package {id}" );
            } );
    }

    private bool TryLoad( TypeResolver resolver, string id, string? version, CancellationToken cancellation )
    {
        var key = $"{id}:{version}";
        _requested.Add( key );

        if ( _loaded.Contains( key ) )
            return true;

        if ( !IsInstalled( id, version ) )
            return false;

        try
        {
            // The folder of the installed packages is a source like any other, and as the only one it
            // leaves nothing to download from

            var assemblies = Task.Run( () => resolver.ReferenceManager.LoadPackageAsync( id, version, Folder, cancellation: cancellation ), cancellation ).GetAwaiter().GetResult();
            resolver.RegisterExtensionMethods( assemblies );
        }
        catch ( Exception exception ) when ( exception is not OperationCanceledException )
        {
            // One of the packages that it needs is missing, or can't be loaded with the others
            Console.Error.WriteLine( $"{key}: {exception.Message}" );
            return false;
        }

        _loaded.Add( key );
        IsLate = _isUsed;
        return true;
    }

    // NuGet looks through the whole folder before it finds that a package is not there

    private static bool IsInstalled( string id, string? version )
    {
        var path = Path.Combine( Folder, id.ToLowerInvariant() );

        return version is null or "latest"
            ? Directory.Exists( path )
            : NuGetVersion.TryParse( version, out var parsed ) && Directory.Exists( Path.Combine( path, parsed.ToNormalizedString().ToLowerInvariant() ) );
    }
}
