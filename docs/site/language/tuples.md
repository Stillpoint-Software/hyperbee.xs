---
layout: default
title: Tuples
parent: Language
nav_order: 24
---

# Tuples

A tuple holds several values in one variable, which is useful for returning more than one value or
grouping related values. XS uses the .NET tuple types. Parentheses only group an expression, so
`( a, b )` is not a tuple.

## Usage

Create a tuple with `Tuple.Create`, or construct `Tuple<...>` or `ValueTuple<...>` with `new`:

```xs
var tuple = Tuple.Create( 42, "Hitchhiker's Guide", true );
var pair = new ValueTuple<int, string>( 42, "Hitchhiker's Guide" );
```

Read the elements through the `Item1`, `Item2`, ... members:

```xs
var tuple = new Tuple<int, string, bool>( 42, "Hitchhiker's Guide", true );
var first = tuple.Item1;  // 42
var second = tuple.Item2; // "Hitchhiker's Guide"
var third = tuple.Item3;  // true
```
