---
layout: default
title: Source
parent: Language
nav_order: 24
description: "Add a NuGet feed or a local folder for the package directive in an XS script."
---

# Source

The `source` directive adds a NuGet feed or a local folder that the [`package`](package-directive.html) directive searches.

It is in the `Hyperbee.XS.Extensions` package, but not in the set that `XsExtensions.Extensions()` returns. The notebook kernel includes it. Any other host adds it:

```csharp
var config = new XsConfig
{
    Extensions = [.. XsExtensions.Extensions(), new PackageSourceParseExtension()]
};
```

## Usage

```xs
source "https://api.nuget.org/v3/index.json";
package Humanizer.Core;
using Humanizer;

var number = 42;
number.ToWords();
```

Added sources are searched before nuget.org, newest first. For a feed that needs a login, a host adds it through `ReferenceManager`. See [Package](package-directive.html#sources).
