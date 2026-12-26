---
layout: default
title: Using Statement
parent: Language
nav_order: 30
---

# Using Statement

The `using` statement ensures that the resource is disposed of when the block of code is exited.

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
