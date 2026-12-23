---
layout: default
title: Type System
parent: Language
nav_order: 19
---

# Type System

## **Primitive Types**

| Type      | Suffix | Example              |
| --------- | ------ | -------------------- |
| `int`     | none or `n` | `var x = 42` or `var x = 42n` |
| `float`   | `f`    | `var pi = 3.14f`     |
| `double`  | `d`    | `var e = 2.718d`     |
| `long`    | `l`    | `var big = 10000l`   |
| `string`  | N/A    | `var name = "hello"` |
| `char`    | N/A    | `var c = 'x'`        |
| `bool`    | N/A    | `var flag = true`    |
| `null`    | N/A    | `var value = null`   |

A fractional number needs its `f` or `d` suffix: `1.5` alone is a syntax error. `null` has type
`object`, so `var value = null` declares an `object`.

## **No Implicit Conversion**

XS does not promote numeric types. Both operands of an arithmetic or comparison operator must
already have the same type, so `1.5d * 2` and `1 + 2l` fail with "The binary operator ... is not
defined". Give both operands one type with a suffix or a cast:

```
var a = 1.5d * 2d;
var b = 1.5d * (2 as double);
var c = (1 as long) + 2l;
```

Joining text is the exception. When either side of `+` is a `string`, the other can be any value,
so `"total: " + 5` works.

The same holds elsewhere:

1. Null-coalescing (`??`) has the type of its left operand. `var x = null; x ?? 5;` is an
   `object`.
2. Conditional expressions (`if-else`) take their type from the `if` branch, and the `else`
   branch must have the same type. `if ( c ) 1; else 2l;` fails.
