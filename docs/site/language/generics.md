---
layout: default
title: Generics
parent: Language
nav_order: 9
description: "Use generic .NET types and methods in XS, with inferred or named type arguments."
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

The values that a method gathers with `params T[]` say what `T` is, so they need the same type.

When a method has a generic form and a plain one, a call takes the one whose parameters fit the arguments best. With the same parameters, that is the plain one:

```xs
string.Concat( new List<int> { 1, 2 } ); // "12", from Concat<T>( IEnumerable<T> ), not Concat( object )
```
