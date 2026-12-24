---
layout: default
title: Foreach
parent: Language
nav_order: 7
---

# Foreach Loop

The `foreach` loop is used to iterate over a collection and execute a block of code for each item.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
var list = new List<int> { 1, 2, 3 };
var sum = 0;
foreach ( var item in list ) {
    sum += item;
}
sum; // 6
```

The collection can be an array, a string, or anything that implements `IEnumerable`. The loop variable has the type of the items. It is `object` when the collection does not say what its items are, as with `ArrayList`, or implements more than one `IEnumerable<T>`.
