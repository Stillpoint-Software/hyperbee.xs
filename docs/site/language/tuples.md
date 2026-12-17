---
layout: default
title: Tuples
parent: Language
nav_order: 18
---

# Tuples

XS has no tuple syntax. `( a, b )` is a syntax error, because parentheses only group a single
expression. Use the .NET tuple types instead: they hold several values in one variable, which is
useful for returning more than one value or grouping related values.

## Usage

Create a tuple with `Tuple.Create`, or construct `Tuple<...>` or `ValueTuple<...>` with `new`:

```
var tuple = Tuple.Create( 42, "Hitchhiker's Guide", true );
var pair = new ValueTuple<int, string>( 42, "Hitchhiker's Guide" );
```

Read the elements through the `Item1`, `Item2`, ... properties:

```
var tuple = new Tuple<int, string, bool>( 42, "Hitchhiker's Guide", true );
var first = tuple.Item1;  // 42
var second = tuple.Item2; // "Hitchhiker's Guide"
var third = tuple.Item3;  // true
```

There is no deconstruction. `var ( a, b ) = tuple;` does not parse; read each `Item` instead.
