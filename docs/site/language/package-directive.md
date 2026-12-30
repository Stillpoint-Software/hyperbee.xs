---
layout: default
title: Package
parent: Language
nav_order: 32
description: "Download and use a NuGet package from an XS script with the package directive, and restore a locked set."
---

# Package

The `package` directive downloads a NuGet package, with everything it depends on, so that your code can use its types and methods.

This construct requires the `Hyperbee.XS.Extensions` package. It is not available in the `netstandard2.1` build.

## Usage

```xs
package Humanizer.Core:"2.14.1";
using Humanizer;

var number = 123;
number.ToWords();
```

The version is optional. Without one, or with `"latest"`, XS takes the newest stable version:

```xs
package Humanizer.Core;
```

## What gets loaded

- **Dependencies** are restored and loaded too, and scripts can use their types. Each package gets the lowest version that every package in the set accepts. If no version suits them all, the directive fails and names the packages that disagree.
- **Files** are chosen by NuGet's own rules for the running version of .NET and the platform, including native libraries.
- **Assemblies the host already has** are shared when the host's version is the same or newer.
- **Assemblies stay loaded.** If a later package needs a newer version of an assembly that a script already loaded, the directive fails.

Packages are installed in NuGet's global packages folder, which other .NET tools share.

On Linux, when NuGet's signature check is on, a package with an old certificate can be refused. `Humanizer.Core` 2.14.1 is one. The check is on when `DOTNET_NUGET_SIGNATURE_VERIFICATION` is `true`, and the error says why NuGet refuses the package.

## Sources

Packages come from nuget.org unless the script or the host adds a source. A script adds one with the [`source`](source-directive.html) directive, where the host allows it. Added sources are searched first, newest first, and a package's dependencies can come from any of them. For an unversioned package, the newest version is taken from the first source that has the package, even if a later source has a higher one.

A host adds sources through `ReferenceManager`, including ones that need a login:

```csharp
referenceManager.AddSource( new PackageSource( "https://feed.example.com/v3/index.json", "example" )
{
    Credentials = new PackageSourceCredential( "example", user, token, isPasswordClearText: true, validAuthenticationTypesText: null )
} );
```

XS does not read the sources in `nuget.config`.

## Restoring the same packages every time

A host can record exactly what was restored, then insist on it later:

```csharp
var result = await referenceManager.RestorePackageAsync( "Humanizer.Core", "2.14.1" );
var locked = result.Packages.Select( x => new LockedPackage( x.Id, x.Version, x.ContentHash ) );

// later, usually in another process
await otherManager.RestoreLockedAsync( locked );
```

`RestoreLockedAsync` checks every package before it loads any of them. It refuses a version that is not exact, content that does not match its hash, an installed file that was changed, and a lock that leaves out a dependency.
