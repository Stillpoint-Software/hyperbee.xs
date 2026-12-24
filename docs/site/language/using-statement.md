---
layout: default
title: Using Statement
parent: Language
nav_order: 21
---

# Using Statement

The `using` statement ensures that the resource is disposed of when the block of code is exited. 

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```
using (var resource = new Resource()) {
    resource.DoSomething();
}
```

`using var` needs no block of its own. It closes the resource when the block around it ends, or when the script does:

```
using var resource = new Resource();
resource.DoSomething();
```
