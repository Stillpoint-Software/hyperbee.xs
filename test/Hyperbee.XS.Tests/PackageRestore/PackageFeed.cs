using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NuGet.Common;
using NuGet.Frameworks;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Packaging.Signing;
using NuGet.Versioning;

namespace Hyperbee.XS.Tests.PackageRestore;

/// <summary>
/// A folder of packages built on the spot, so the package tests need no network.
/// </summary>
internal sealed class PackageFeed
{
    private static readonly MetadataReference[] FrameworkReferences =
    [
        .. ((string) AppContext.GetData( "TRUSTED_PLATFORM_ASSEMBLIES" )!)
            .Split( System.IO.Path.PathSeparator )
            .Where( path => System.IO.Path.GetFileName( path ).StartsWith( "System.", StringComparison.Ordinal ) || System.IO.Path.GetFileName( path ) == "netstandard.dll" )
            .Select( path => MetadataReference.CreateFromFile( path ) )
    ];

    public string Path { get; }

    public PackageFeed( string path )
    {
        Path = Directory.CreateDirectory( path ).FullName;
    }

    public string GetArchivePath( string id, string version ) => System.IO.Path.Combine( Path, $"{id}.{version}.nupkg" );

    /// <summary>
    /// Signs a package of the feed with a certificate that is made for it.
    /// </summary>
    public async Task SignAsync( string id, string version, CancellationToken cancellation )
    {
        using var key = RSA.Create( 2048 );

        var request = new CertificateRequest( "CN=tests", key, System.Security.Cryptography.HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1 );
        request.CertificateExtensions.Add( new X509EnhancedKeyUsageExtension( [new Oid( "1.3.6.1.5.5.7.3.3" )], false ) ); // signs code

        using var certificate = request.CreateSelfSigned( DateTimeOffset.UtcNow.AddDays( -1 ), DateTimeOffset.UtcNow.AddDays( 1 ) );

        var archive = GetArchivePath( id, version );
        var signed = archive + ".signed";

        using ( var signing = new AuthorSignPackageRequest( new X509Certificate2( certificate ), NuGet.Common.HashAlgorithmName.SHA256 ) )
        using ( var options = SigningOptions.CreateFromFilePaths( archive, signed, overwrite: true, new X509SignatureProvider( null ), NullLogger.Instance ) )
            await SigningUtility.SignAsync( options, signing, cancellation );

        File.Move( signed, archive, overwrite: true );
    }

    /// <summary>
    /// Adds a package with one assembly, named for the package, in lib/netstandard2.0.
    /// </summary>
    public PackageFeed Add( string id, string version, params string[] dependencies )
        => Add( id, version, new() { [$"lib/netstandard2.0/{id}.dll"] = Compile( id, version ) }, dependencies );

    /// <summary>
    /// Adds a package with the given files. Dependencies are written "Id range" and may be
    /// prefixed with the framework they are for: "net8.0:Id range".
    /// </summary>
    public PackageFeed Add( string id, string version, Dictionary<string, byte[]> files, params string[] dependencies )
    {
        var builder = new PackageBuilder { Id = id, Version = NuGetVersion.Parse( version ), Description = id };
        builder.Authors.Add( "tests" );

        foreach ( var group in dependencies.Select( Parse ).GroupBy( x => x.Framework ) )
            builder.DependencyGroups.Add( new PackageDependencyGroup( NuGetFramework.Parse( group.Key ), group.Select( x => x.Dependency ) ) );

        foreach ( var (path, content) in files )
            builder.Files.Add( new MemoryFile( path, content ) );

        using var stream = File.Create( GetArchivePath( id, version ) );
        builder.Save( stream );

        return this;

        static (string Framework, PackageDependency Dependency) Parse( string text )
        {
            var framework = "netstandard2.0";
            var separator = text.IndexOf( ':' );

            if ( separator > 0 )
                (framework, text) = (text[..separator], text[(separator + 1)..]);

            var parts = text.Split( ' ', 2 );
            return (framework, new PackageDependency( parts[0], VersionRange.Parse( parts[1] ) ));
        }
    }

    /// <summary>
    /// Writes an entry into a package that is already in the feed.
    /// </summary>
    public void AddEntry( string id, string version, string entryName, string content )
    {
        using var archive = ZipFile.Open( GetArchivePath( id, version ), ZipArchiveMode.Update );
        using var writer = new StreamWriter( archive.CreateEntry( entryName ).Open() );
        writer.Write( content );
    }

    /// <summary>
    /// Compiles an assembly. With no source it holds one class, named for the assembly.
    /// </summary>
    public static byte[] Compile( string name, string version = "1.0.0", string source = null, params byte[][] references )
    {
        source ??= $"public static class {name.Replace( '.', '_' )}Type {{ public static string Version => \"{version}\"; }}";

        var compilation = CSharpCompilation.Create(
            name,
            [
                CSharpSyntaxTree.ParseText( source ),
                CSharpSyntaxTree.ParseText( $"[assembly: System.Reflection.AssemblyVersion( \"{NuGetVersion.Parse( version ).Version}\" )]" )
            ],
            [.. FrameworkReferences, .. references.Select( x => MetadataReference.CreateFromImage( x ) )],
            new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary )
        );

        using var stream = new MemoryStream();
        var result = compilation.Emit( stream );

        if ( !result.Success )
            throw new InvalidOperationException( string.Join( '\n', result.Diagnostics ) );

        return stream.ToArray();
    }

    private sealed class MemoryFile( string path, byte[] content ) : IPackageFile
    {
        public string Path { get; } = path;
        public string EffectivePath { get; } = path;
        public NuGetFramework NuGetFramework => NuGetFramework.AnyFramework;
        public System.Runtime.Versioning.FrameworkName TargetFramework => null;
        public DateTimeOffset LastWriteTime { get; } = new( 2020, 1, 1, 0, 0, 0, TimeSpan.Zero );
        public Stream GetStream() => new MemoryStream( content );
    }
}
