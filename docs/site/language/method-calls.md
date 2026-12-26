---
layout: default
title: Method Calls
parent: Language
nav_order: 17
---

# Method Calls

Method calls are used to invoke methods on objects. You can pass arguments to the method and receive a return value.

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

## Out and ref

`out var` declares the variable that a method fills in. `out _` ignores it, and `ref` passes a variable that the method can change.

```xs
var number = int.TryParse( "42", out var n ) ? n : -1;
System.Threading.Interlocked.Increment( ref number );
number; // 43
```

The type arguments of a generic method are inferred from its arguments. See [Generics](generics.md).
