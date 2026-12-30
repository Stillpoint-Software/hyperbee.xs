---
layout: default
title: Members and indexers
parent: Language
nav_order: 11
description: "Read and set members and items in XS, with null checks, a[^1] from the end, and ranges such as a[1..3]."
---

# Members and Indexers

A script reads and sets the fields, properties and items of any .NET object. It can check for `null` with `a?.b`, count from the end with `a[^1]`, and take a part with `a[1..3]`.

## Members

`.` reads or sets a field or a property. A static member is read from its type.

```xs
var builder = new System.Text.StringBuilder();
builder.Capacity = 100;
builder.Capacity += 20;
builder.Capacity++;

var circle = 2 * Math.PI;
builder.Capacity; // 121
```

## Indexers

`[ ]` reads or sets an element of an array, or an item of a type with an indexer. An array or an indexer can take several arguments.

```xs
var numbers = new int[] { 1, 2, 3 };
numbers[0] = 10;
numbers[1]++;

var ages = new Dictionary<string, int>();
ages["Ann"] = 30;

var grid = new int[2, 2];
grid[0, 1] = 5;

numbers[0] + numbers[1] + ages["Ann"] + grid[0, 1]; // 48
```

## Null checks

`?.` and `?[ ]` give `null` when the value before them is `null`, and skip the rest of the chain:

```xs
string name = null;
List<int> list = null;
var length = name?.ToUpper().Length; // null
var first = list?[0];                // null
```

## From the end, and parts

`^1` is the last item, `^2` the one before it. `a[1..3]` is the part from item 1 up to item 3, without item 3. Either side of `..` can be left out.

```xs
var numbers = new int[] { 1, 2, 3, 4, 5 };
var last = numbers[^1];         // 5
numbers[^1] = 50;
numbers[^2]++;

var middle = numbers[1..3];     // 2, 3
var tail = numbers[^2..];       // 5, 50
var word = "hello"[1..^1];      // "ell"
last + middle.Length + tail.Length + word.Length; // 12
```

- **It works on** arrays, text, lists and every type that C# takes: one with `Length` or `Count` and an indexer for an `int`, or with a `Slice` method for a part.
- **A part of a [span](lists.html#spans) is a span**, so it copies nothing.
- **A part of an array is a new array.** A part of a `List` is a new list.
- **They are values too.** `var end = ^1;` is a `System.Index`, and `var part = 1..3;` a `System.Range`.
- **`ref` and `out`** take an item from the end, as in `ref a[^1]`. What comes before the `[`, and the number after `^`, have to be a variable or a constant.
