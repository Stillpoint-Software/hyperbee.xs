---
layout: default
title: Typeof, nameof, sizeof and default
parent: Language
nav_order: 13
description: "Use typeof, nameof, sizeof and default in XS."
---

# Typeof, Nameof, Sizeof and Default

`typeof`, `nameof`, `sizeof` and `default` work as in C#. `sizeof` also takes structs that C# allows only in `unsafe` code.

## Typeof

`typeof` gives the `Type` of a type name:

```xs
var type = typeof( List<int> );
type.IsGenericType; // true
```

## Nameof

`nameof` gives the name of a variable, a type or a member as a `string`:

```xs
var answer = 42;
nameof( answer ) + " " + nameof( Math.PI ); // "answer PI"
```

A generic type gives its name without the type arguments:

```xs
nameof( List<int> ); // "List"
```

## Sizeof

`sizeof` gives how many bytes a value takes:

```xs
sizeof( int ) + sizeof( decimal ); // 20
```

It takes a number, a `bool`, a `char`, an enum, and any other struct that holds only such values. C# takes other structs only in `unsafe` code.

## Default

`default` gives the default value of a type: zero, `false`, or `null`. The type goes in parentheses:

```xs
var number = default( int );   // 0
var name = default( string );  // null
```

Leave the type out where the place gives it one:

```xs
int number = default; // 0
Math.Max( 5, default ); // 5
number == default; // true
```

`var x = default;` is refused, because nothing says which type it is.
