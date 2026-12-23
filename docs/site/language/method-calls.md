---
layout: default
title: Method Calls
parent: Language
nav_order: 12
---

# Method Calls

Method calls are used to invoke methods on objects. You can pass arguments to the method and receive a return value.

## Usage

```
var myObject = new MyClass();
var result = myObject.MyMethod(42, "Hitchhiker's Guide");
result;
```

## Out and ref

`out var` declares the variable that a method fills in. `out _` ignores it, and `ref` passes a variable that the method can change.

```
var number = int.TryParse( "42", out var n ) ? n : -1;
System.Threading.Interlocked.Increment( ref number );
number;
```

The type arguments of a generic method are inferred from its arguments. Name them when the arguments don't show them, as in `list.OfType<string>()`.
