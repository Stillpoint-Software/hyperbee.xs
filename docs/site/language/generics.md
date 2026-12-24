---
layout: default
title: Generics
parent: Language
nav_order: 8
---

# Generics

A script can use any generic .NET type or method. Write the type arguments in angle brackets.

## Generic types

```xs
var list = new List<int> { 1, 2, 39 };
var names = new Dictionary<string, List<int>>();
names["answer"] = list;
names["answer"].Count; // 3
```

## Generic methods

The type arguments of a method are inferred from its arguments. Name them when the arguments don't show them:

```xs
var items = new List<object> { 1, "two", 3 };
var doubled = new List<int> { 1, 2 }.Select( x => x * 2 ).ToList();
items.OfType<string>().First(); // "two"
```
