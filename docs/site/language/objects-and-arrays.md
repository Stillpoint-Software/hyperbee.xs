---
layout: default
title: Objects and Arrays
parent: Language
nav_order: 19
---

# Objects and Arrays

`new` creates an object or an array.

## Objects

```xs
var date = new DateTime( 2026, 12, 24 );
var list = new List<int>();
date.Year; // 2026
```

An initializer sets members, sets keys, or adds items. One initializer does one of these. A member that can't be written is refused. The parentheses can be left out when there are no arguments.

```xs
var builder = new System.Text.StringBuilder { Capacity = 100 };
var list = new List<int> { 1, 2, 3 };
var ages = new Dictionary<string, int> { ["Ann"] = 30, ["Bob"] = 40 };
var pairs = new Dictionary<string, int> { { "Ann", 30 }, { "Bob", 40 } };
```

## Arrays

Give an array its size, or its elements:

```xs
var empty = new int[3];
var numbers = new int[] { 1, 2, 3 };
var inferred = new[] { 1, 2, 3 };
int[] declared = { 1, 2, 3 };
```

A constant size below zero, as in `new int[-1]`, is a syntax error.

An array can have several dimensions, or hold other arrays:

```xs
var grid = new int[2, 3];
grid[1, 2] = 42;

var jagged = new int[][] { new int[] { 1 }, new int[] { 2, 3 } };
jagged[1][0]; // 2
```

See [Members and Indexers](members-and-indexers.md) for how to read and change them.
