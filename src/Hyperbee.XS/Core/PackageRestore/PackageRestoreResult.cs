#if !NETSTANDARD
using System.Reflection;

namespace Hyperbee.XS.Core;

/// <summary>
/// A package chosen by a restore.
/// </summary>
/// <param name="Id">The package id.</param>
/// <param name="Version">The exact, normalized version.</param>
/// <param name="Source">The source the package was installed from.</param>
/// <param name="ContentHash">
/// The base64 SHA-512 NuGet writes to packages.lock.json. It leaves out the package
/// signature, so it is the same whether or not a feed has countersigned the package.
/// </param>
/// <param name="PackageHash">The base64 SHA-512 of the .nupkg file, signature included.</param>
/// <param name="Path">The folder the package is installed in.</param>
public sealed record ResolvedPackage( string Id, string Version, string Source, string ContentHash, string PackageHash, string Path );

/// <summary>
/// A package a locked restore must reproduce.
/// </summary>
/// <param name="Id">The package id.</param>
/// <param name="Version">The exact version. Floating versions and ranges are refused.</param>
/// <param name="ContentHash">The <see cref="ResolvedPackage.ContentHash"/> recorded when the package was locked.</param>
public sealed record LockedPackage( string Id, string Version, string ContentHash );

/// <summary>
/// The packages a restore chose and the assemblies it loaded from them.
/// </summary>
/// <param name="Packages">The requested package first, then every package it depends on.</param>
/// <param name="Assemblies">
/// The assemblies scripts can now use, in the order of <paramref name="Packages"/>. An
/// assembly the host already supplies at the same or a newer version is the host's own.
/// </param>
public sealed record PackageRestoreResult( IReadOnlyList<ResolvedPackage> Packages, IReadOnlyList<Assembly> Assemblies );
#endif
