---
layout: default
title: Members and Indexers
parent: Language
nav_order: 14
---

# Members and Indexers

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

To read from the end, use `x[x.Length - 1]`. To take a part, use `Skip` and `Take`.
