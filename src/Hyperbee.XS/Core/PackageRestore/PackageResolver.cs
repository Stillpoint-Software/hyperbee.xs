#if !NETSTANDARD
using System.Security.Cryptography;
using NuGet.Common;
using NuGet.Configuration;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Packaging.Signing;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;
using NuGet.Versioning;

namespace Hyperbee.XS.Core;

/// <summary>
/// Chooses the versions of a package and everything it depends on, and installs them in
/// the global packages folder.
/// </summary>
/// <remarks>
/// The version choice and the lock check are XS's own. NuGet's restore keeps the version
/// nearest the root even when a deeper package needs a newer one, and its locked mode
/// compares the hash saved at install time rather than the files. Downloading, extraction,
/// hashing and the framework rules come from the NuGet client libraries.
/// </remarks>
internal sealed class PackageResolver : IDisposable
{
    private const int MaxPasses = 100;

    private readonly VersionFolderPathResolver _folders;
    private readonly PackageAssetSelector _assets;
    private readonly ILogger _logger;
    private readonly List<(PackageSource Source, SourceRepository Repository)> _sources;

    // Version lists are always read fresh, so a package published a moment ago is found.
    // A published package never changes, so its download may come from NuGet's HTTP cache.
    private readonly SourceCacheContext _versionCache = new() { NoCache = true };
    private readonly SourceCacheContext _packageCache = new();

    private readonly Dictionary<string, List<Candidate>> _candidates = new( StringComparer.OrdinalIgnoreCase );
    private readonly Dictionary<PackageIdentity, IReadOnlyList<PackageDependency>> _dependencies = [];

    private sealed record Candidate( NuGetVersion Version, PackageSource Source, SourceRepository Repository );
    private sealed record Request( string RequestedBy, VersionRange Range );

    public PackageResolver( string packagesFolder, IEnumerable<PackageSource> sources, ILogger logger )
    {
        _folders = new VersionFolderPathResolver( packagesFolder );
        _sources = [.. sources.Select( source => (source, Repository.Factory.GetCoreV3( source )) )];
        _logger = logger ?? NullLogger.Instance;
        _assets = PackageAssetSelector.Current;
    }

    public void Dispose()
    {
        _versionCache.Dispose();
        _packageCache.Dispose();
    }

    // Restore

    public async Task<List<ResolvedPackage>> RestoreAsync( string packageId, string version, CancellationToken cancellation )
    {
        var rootVersion = version is null or "latest"
            ? await GetLatestVersionAsync( packageId, cancellation ).ConfigureAwait( false )
            : NuGetVersion.Parse( version );

        var chosen = await ResolveAsync( packageId, new VersionRange( rootVersion, true, rootVersion, true ), cancellation )
            .ConfigureAwait( false );

        var packages = new List<ResolvedPackage>();

        foreach ( var (id, candidate) in chosen )
        {
            packages.Add( await InstallAsync( new PackageIdentity( id, candidate.Version ), candidate, cancellation ).ConfigureAwait( false ) );
        }

        return packages;
    }

    /// <summary>
    /// Installs exactly the locked packages, and refuses one that is missing or changed, or
    /// a lock that leaves out a dependency.
    /// </summary>
    public async Task<List<ResolvedPackage>> RestoreLockedAsync( IReadOnlyCollection<LockedPackage> locked, CancellationToken cancellation )
    {
        // Check the whole lock before anything is downloaded.

        var identities = new Dictionary<string, PackageIdentity>( StringComparer.OrdinalIgnoreCase );

        foreach ( var package in locked )
        {
            if ( !NuGetVersion.TryParse( package.Version, out var version ) )
                throw new InvalidOperationException( $"A locked restore needs an exact version for {package.Id}, not '{package.Version ?? "(none)"}'." );

            if ( string.IsNullOrWhiteSpace( package.ContentHash ) )
                throw new InvalidOperationException( $"A locked restore needs a content hash for {package.Id} {package.Version}." );

            if ( !identities.TryAdd( package.Id, new PackageIdentity( package.Id, version ) ) )
                throw new InvalidOperationException( $"{package.Id} is in the lock more than once." );
        }

        var packages = new List<ResolvedPackage>();

        foreach ( var package in locked )
        {
            var identity = identities[package.Id];
            Candidate candidate = null;

            if ( !IsInstalled( identity ) )
            {
                var candidates = await GetCandidatesAsync( identity.Id, cancellation ).ConfigureAwait( false );

                candidate = candidates.FirstOrDefault( x => x.Version == identity.Version )
                    ?? throw new InvalidOperationException( $"Failed to fetch package: {identity.Id} {identity.Version} is locked but was not found in {DescribeSources()}." );
            }

            var resolved = await InstallAsync( identity, candidate, cancellation ).ConfigureAwait( false );

            Verify( identity, package.ContentHash, identities, cancellation );
            packages.Add( resolved );
        }

        return packages;
    }

    public PackageAssets GetAssets( ResolvedPackage package )
    {
        using var reader = new PackageArchiveReader( _folders.GetPackageFilePath( package.Id, NuGetVersion.Parse( package.Version ) ) );
        return _assets.SelectAssets( package.Path, reader.GetFiles() );
    }

    // Version selection

    // Walks the graph with the current choices, then moves each package to the lowest
    // version that satisfies everyone who asks for it. Repeats until no choice moves.
    private async Task<List<(string Id, Candidate Candidate)>> ResolveAsync( string packageId, VersionRange range, CancellationToken cancellation )
    {
        var chosen = new Dictionary<string, Candidate>( StringComparer.OrdinalIgnoreCase );

        for ( var pass = 0; pass < MaxPasses; pass++ )
        {
            var order = new List<string> { packageId };
            var requests = new Dictionary<string, List<Request>>( StringComparer.OrdinalIgnoreCase )
            {
                [packageId] = [new Request( null, range )]
            };

            for ( var i = 0; i < order.Count; i++ ) // order grows as dependencies are found
            {
                var id = order[i];

                if ( !chosen.TryGetValue( id, out var candidate ) )
                {
                    var first = requests[id][..1];

                    candidate = await SelectAsync( id, first, cancellation ).ConfigureAwait( false )
                        ?? throw await CreateUnresolvedExceptionAsync( id, first, cancellation ).ConfigureAwait( false );

                    chosen[id] = candidate;
                }

                foreach ( var dependency in await GetDependenciesAsync( id, candidate, cancellation ).ConfigureAwait( false ) )
                {
                    if ( !requests.TryGetValue( dependency.Id, out var list ) )
                    {
                        requests[dependency.Id] = list = [];
                        order.Add( dependency.Id );
                    }

                    list.Add( new Request( $"{id} {candidate.Version}", dependency.VersionRange ) );
                }
            }

            var moved = false;
            string unresolved = null;

            foreach ( var id in order )
            {
                var candidate = await SelectAsync( id, requests[id], cancellation ).ConfigureAwait( false );

                if ( candidate == null )
                {
                    // Another package that has yet to move may settle this, so it is not an error yet.
                    unresolved ??= id;
                }
                else if ( candidate.Version != chosen[id].Version )
                {
                    chosen[id] = candidate;
                    moved = true;
                }
            }

            if ( moved )
                continue;

            if ( unresolved != null )
                throw await CreateUnresolvedExceptionAsync( unresolved, requests[unresolved], cancellation ).ConfigureAwait( false );

            return [.. order.Select( id => (id, chosen[id]) )];
        }

        throw new InvalidOperationException( $"Failed to resolve package: the dependencies of {packageId} do not settle on one set of versions." );
    }

    private async Task<Candidate> SelectAsync( string packageId, List<Request> requests, CancellationToken cancellation )
    {
        var candidates = await GetCandidatesAsync( packageId, cancellation ).ConfigureAwait( false );
        var prerelease = requests.Any( x => x.Range.MinVersion?.IsPrerelease == true );

        // The sort is stable, so the first source that has the version supplies it.
        return candidates
            .Where( x => requests.All( request => request.Range.Satisfies( x.Version ) ) )
            .OrderBy( x => x.Version.IsPrerelease && !prerelease ) // a stable version when there is one
            .ThenBy( x => x.Version )
            .FirstOrDefault();
    }

    // "latest" comes from the first source that has the package. Taking the highest of all
    // sources would let anyone replace a private package by publishing a higher version of
    // the same name on a public feed.
    private async Task<NuGetVersion> GetLatestVersionAsync( string packageId, CancellationToken cancellation )
    {
        foreach ( var (_, repository) in _sources )
        {
            var resource = await repository.GetResourceAsync<PackageMetadataResource>( cancellation ).ConfigureAwait( false );

            var metadata = await resource.GetMetadataAsync(
                packageId,
                includePrerelease: false,
                includeUnlisted: false,
                _versionCache,
                _logger,
                cancellation
            ).ConfigureAwait( false );

            var latest = metadata.Select( x => x.Identity.Version ).Max();

            if ( latest != null )
                return latest;
        }

        throw new InvalidOperationException( $"Failed to fetch package: no stable version of {packageId} was found in {DescribeSources()}." );
    }

    private async Task<List<Candidate>> GetCandidatesAsync( string packageId, CancellationToken cancellation )
    {
        if ( _candidates.TryGetValue( packageId, out var candidates ) )
            return candidates;

        candidates = [];

        foreach ( var (source, repository) in _sources )
        {
            var resource = await repository.GetResourceAsync<FindPackageByIdResource>( cancellation ).ConfigureAwait( false );
            var versions = await resource.GetAllVersionsAsync( packageId, _versionCache, _logger, cancellation ).ConfigureAwait( false );

            candidates.AddRange( (versions ?? []).Select( version => new Candidate( version, source, repository ) ) );
        }

        return _candidates[packageId] = candidates;
    }

    private async Task<IReadOnlyList<PackageDependency>> GetDependenciesAsync( string packageId, Candidate candidate, CancellationToken cancellation )
    {
        var identity = new PackageIdentity( packageId, candidate.Version );

        if ( _dependencies.TryGetValue( identity, out var dependencies ) )
            return dependencies;

        var resource = await candidate.Repository.GetResourceAsync<FindPackageByIdResource>( cancellation ).ConfigureAwait( false );

        var info = await resource.GetDependencyInfoAsync( packageId, candidate.Version, _packageCache, _logger, cancellation ).ConfigureAwait( false )
            ?? throw new InvalidOperationException( $"Failed to fetch package: {packageId} {candidate.Version} is listed by {candidate.Source.Source} but could not be read." );

        return _dependencies[identity] = _assets.SelectDependencies( info.DependencyGroups );
    }

    private async Task<InvalidOperationException> CreateUnresolvedExceptionAsync( string packageId, List<Request> requests, CancellationToken cancellation )
    {
        var candidates = await GetCandidatesAsync( packageId, cancellation ).ConfigureAwait( false );
        var needs = string.Join( ", ", requests.Select( x => $"{x.RequestedBy ?? "the script"} needs {x.Range.PrettyPrint()}" ) );

        return new InvalidOperationException( candidates.Count == 0
            ? $"Failed to fetch package: {packageId} was not found in {DescribeSources()} ({needs})."
            : $"Failed to resolve package: no version of {packageId} satisfies every request ({needs})." );
    }

    private string DescribeSources() => string.Join( ", ", _sources.Select( x => x.Source.Source ) );

    // Installation

    // NuGet writes this file last, so a folder without it is a partial install.
    private bool IsInstalled( PackageIdentity identity )
        => File.Exists( _folders.GetNupkgMetadataPath( identity.Id, identity.Version ) );

    // The extractor locks across processes, repairs a partial install, and refuses entries
    // that point outside the package folder.
    private async Task<ResolvedPackage> InstallAsync( PackageIdentity identity, Candidate candidate, CancellationToken cancellation )
    {
        if ( !IsInstalled( identity ) )
        {
            var resource = await candidate.Repository.GetResourceAsync<FindPackageByIdResource>( cancellation ).ConfigureAwait( false );

            var context = new PackageExtractionContext(
                PackageSaveMode.Defaultv3,
                XmlDocFileSaveMode.None,
                ClientPolicyContext.GetClientPolicy( NullSettings.Instance, _logger ),
                _logger
            );

            try
            {
                await PackageExtractor.InstallFromSourceAsync(
                    candidate.Source.Source,
                    identity,
                    CopyPackageAsync,
                    _folders,
                    context,
                    cancellation
                ).ConfigureAwait( false );
            }
            catch ( SignatureException exception )
            {
                // NuGet's exception has the reasons apart, and no message

                var reasons = (exception.Results ?? []).SelectMany( result => result.Issues )
                    .Where( issue => issue.Level == LogLevel.Error )
                    .Select( issue => $" {issue.Code}: {issue.Message}" )
                    .Distinct();

                throw new InvalidOperationException( $"Failed to install package: NuGet refuses the signature of {identity.Id} {identity.Version}.{string.Concat( reasons )}", exception );
            }

            async Task CopyPackageAsync( Stream destination )
            {
                var copied = await resource.CopyNupkgToStreamAsync(
                    identity.Id,
                    identity.Version,
                    destination,
                    _packageCache,
                    _logger,
                    cancellation
                ).ConfigureAwait( false );

                if ( !copied )
                    throw new InvalidOperationException( $"Failed to fetch package: {identity.Id} {identity.Version} could not be downloaded from {candidate.Source.Source}." );
            }
        }

        var metadata = NupkgMetadataFileFormat.Read( _folders.GetNupkgMetadataPath( identity.Id, identity.Version ) );

        return new ResolvedPackage(
            identity.Id,
            identity.Version.ToNormalizedString(),
            metadata.Source,
            metadata.ContentHash,
            GetFileHash( _folders.GetPackageFilePath( identity.Id, identity.Version ) ),
            _folders.GetInstallPath( identity.Id, identity.Version )
        );
    }

    // Verification

    // Hashes the archive again instead of trusting the hash saved beside it, then checks
    // that the files about to be loaded are the ones in that archive.
    private void Verify( PackageIdentity identity, string contentHash, Dictionary<string, PackageIdentity> locked, CancellationToken cancellation )
    {
        var archivePath = _folders.GetPackageFilePath( identity.Id, identity.Version );
        var packageFolder = _folders.GetInstallPath( identity.Id, identity.Version );

        using var reader = new PackageArchiveReader( archivePath );

        if ( reader.GetContentHash( cancellation, () => GetFileHash( archivePath ) ) != contentHash )
            throw new InvalidOperationException( $"{identity.Id} {identity.Version} does not match its locked hash." );

        foreach ( var path in _assets.SelectAssets( packageFolder, reader.GetFiles() ).All )
        {
            var entry = Path.GetRelativePath( packageFolder, path ).Replace( '\\', '/' );

            using var expected = reader.GetStream( entry );
            using var actual = File.Exists( path ) ? File.OpenRead( path ) : Stream.Null;

            if ( !SHA256.HashData( expected ).AsSpan().SequenceEqual( SHA256.HashData( actual ) ) )
                throw new InvalidOperationException( $"{identity.Id} {identity.Version} was changed after it was installed: {entry}." );
        }

        foreach ( var dependency in _assets.SelectDependencies( reader.GetPackageDependencies() ) )
        {
            if ( !locked.TryGetValue( dependency.Id, out var match ) )
                throw new InvalidOperationException( $"The lock is incomplete: {identity.Id} {identity.Version} needs {dependency.Id}." );

            if ( !dependency.VersionRange.Satisfies( match.Version ) )
                throw new InvalidOperationException( $"The lock is inconsistent: {identity.Id} {identity.Version} needs {dependency.Id} {dependency.VersionRange.PrettyPrint()}, not {match.Version}." );
        }
    }

    private static string GetFileHash( string path )
    {
        using var stream = File.OpenRead( path );
        return Convert.ToBase64String( SHA512.HashData( stream ) );
    }
}
#endif
