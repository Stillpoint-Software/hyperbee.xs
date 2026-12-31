---
layout: default
title: Method calls
parent: Language
nav_order: 28
description: "Call .NET methods from XS with named, out and ref arguments."
---

# Method Calls

A script can call any .NET method, and the call becomes an `Expression.Call`. Arguments go by place or by name, and can be `out` or `ref`.

## Usage

```xs
var title = "Hitchhiker's Guide";
var result = title.Substring( 0, 10 ).ToUpper();
result; // "HITCHHIKER"
```

A static method is called on its type:

```xs
Math.Max( 42, 10 );
```

## Arguments with a name

An argument can name its parameter. Then its place doesn't matter, and the parameters in between keep their defaults.

```xs
var title = "Hitchhiker's Guide";
var part = title.Substring( length: 5, startIndex: 0 );
var date = new DateTime( day: 3, month: 2, year: 2001 );
int Area( int width, int height ) => width * height;
Area( height: 2, width: part.Length ); // 10
```

- **The arguments run in the order in which you write them**, also when the parameters have another order.
- **An argument without a name** can follow one with a name only while all of them stand in their own places.
- **A lambda's own parameter names** aren't part of its type. A `Func` calls them `arg1`, `arg2` and so on, or `arg` when there is one, so `f( arg2: 1, arg1: 2 )`.
- **Your own functions** can have [default values](local-functions.html#default-values-for-parameters) for their parameters, and a call can leave those out.

## Out and ref

`out var` declares the variable that a method fills in. `out _` ignores it, and `ref` passes a variable that the method can change.

```xs
var number = int.TryParse( "42", out var n ) ? n : -1;
System.Threading.Interlocked.Increment( ref number );
number; // 43
```

In an app that can't compile code while it runs, .NET's interpreter can't give `Interlocked` the variable itself, so the script is refused. See [what to use instead](../running-scripts.html#where-net-cant-compile-code).

Your own functions can have `ref`, `out` and `in` parameters too. See [Local functions](local-functions.html#parameters-that-give-a-value-back).

The type arguments of a generic method are inferred from its arguments. See [Generics](generics.html).
