---
layout: default
title: Using statement
parent: Language
nav_order: 24
description: "Dispose of a resource at the end of a block in XS with using."
---

# Using Statement

`using` disposes of a resource when its block ends, also when an exception ends it. .NET's expression trees have no `using`, so XS makes an expression that reduces to a try and finally.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
using ( var stream = new System.IO.MemoryStream() ) {
    stream.WriteByte( 42 );
}
```

`using var` needs no block of its own. It closes the resource when the block around it ends, or when the script does:

```xs
using var stream = new System.IO.MemoryStream();
stream.WriteByte( 42 );
stream.Length; // 1
```
