---
layout: default
title: Anonymous objects
parent: Language
nav_order: 1
description: "Make objects with named values and no declared type in XS with new { ... }, and copy them with other values using with."
---

# Anonymous objects

`new { ... }` makes an object from names and values, without a type of its own to declare first:

```xs
var order = new { Id = 7, Total = 12.5 };
order.Id; // 7
```

A variable or a member needs no name, because the value takes its own:

```xs
var name = "abc";
var item = new { name, name.Length };
item.Length; // 3
```

They are useful in queries:

```xs
var numbers = new List<int> { 1, 2, 3 };

numbers
    .Select( x => new { x, IsOdd = x % 2 == 1 } )
    .GroupBy( n => n.IsOdd )
    .Select( g => new { g.Key, Sum = g.Sum( n => n.x ) } )
    .First()
    .Sum; // 4
```

## A copy with other values

`with` copies an object and gives some of the values anew. The first object stays as it is:

```xs
var order = new { Id = 7, Total = 12.5 };
var next = order with { Id = 8 };
next.Total; // 12.5
```

It works on anonymous objects only. A new value has to fit the type that the old one has.

## Rules

- **The values can't be changed** after the object is made.
- **`Equals` compares the values**, so `Distinct` and `GroupBy` work on them. `==` compares the objects themselves, as in C#.
- **`ToString()` shows the names and values**: `{ Id = 7, Total = 12.5 }`.
- **Two objects have the same type** when their names and the types of their values are the same, in the same order. Then one can be assigned to the variable of the other.
- **`null` needs a type**, as in `new { Name = null as string }`.

```xs
var a = new { Id = 1 };
var b = new { Id = 1 };
a.Equals( b ); // true
```

## Limits

The type has no name that a script can write. Use `var` for a variable, and leave out the type of a lambda's parameter. This also means:

- A [local function](local-functions.html) can give or take one only as an `object`. Use a [tuple with names](tuples.html) instead.
- `ToXS()` throws a `NotSupportedException` where the text would need the type's name and there is no other way to write it. That takes a type that only a host can make, such as a `Queue` of these objects.

## Hosts

- The type is a public generic type, so a host can read the values through reflection or `dynamic`, or serialize the object.
- `AnonymousTypes.IsAnonymous( type )` tells whether a type is one of these.
- A host that saves a script to an assembly sets `XsCompileOptions.AssemblyName` to the name of that assembly, and then calls `AnonymousTypes.Save( module, assemblyName )`. `xs compile` does this.
