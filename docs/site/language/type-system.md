---
layout: default
title: Type system
parent: Language
nav_order: 2
description: "The built-in types of XS, their literal suffixes, nullable types, and implicit conversions."
---

# Type System

XS uses the types of .NET, and every expression has one. Expression trees need each conversion written out. XS adds the safe ones, such as `int` to `long`, for you.

## Primitive Types

| Type | Suffix | Example |
|---|---|---|
| `int` | none or `n` | `var x = 42`, `var x = 0xFF` |
| `uint` | `u` | `var x = 42u` |
| `long` | `l` | `var big = 10000l` |
| `ulong` | `ul` | `var big = 10000ul` |
| `double` | none or `d` | `var e = 2.718` |
| `float` | `f` | `var pi = 3.14f` |
| `decimal` | `m` | `var price = 12.50m` |
| `byte`, `sbyte`, `short`, `ushort` | none | `byte b = 5` |
| `nint`, `nuint` | none | `nint n = 5` |
| `string` | N/A | `var name = "hello"` |
| `char` | N/A | `var c = 'x'` |
| `bool` | N/A | `var flag = true` |

Add `?` for the nullable form of a value type: `int? x = null;`.

`null` takes the type its place asks for, so `string s = null;` is a `string`. On its own it is an
`object`, and `var value = null` declares an `object`.

## Implicit Conversion

XS converts values where C# does, by the same rules:

```xs
var a = 1 + 2l;              // long
var b = 12.50m * 2;          // decimal
var c = 1.5 * 2;             // double
long big = 5;                // a declared type converts its value
var root = Math.Sqrt( 4 );   // and so does a parameter
```

- **Operators** use the larger of the two types. `byte`, `sbyte`, `short`, `ushort` and `char`
  calculate as `int`, so `b + b` is an `int` when `b` is a `byte`. `b += 1` and `b++` keep the type.
- **A calculation with constants** counts as its result beside a `uint` or a `ulong`, so `u + ( 1 + 2 )` is a `uint`
  when `u` is one.
- **A conversion that can lose data** has to be written out: `(int) 1.5` or `1.5 as int`.
- **A type with conversion operators** also takes a number that first has to become the number of its operator. When
  `Money` has a conversion from `decimal`, `(Money) 1` works. Without a cast, both steps have to be ones that need no
  cast: `Money m = 1;` works when the conversion from `decimal` is implicit, and `Money m = 1.5;` doesn't. The same
  goes for arguments, for results and for the operators of `Money`, as in `price + 1`. Beside a number, a type without a
  fitting operator counts as the number that it converts to without a cast.
- **A call that works without this extra step never uses it.** With `Pay( double )` and `Pay( Money )`, `Pay( 1 )` is
  for the `double`.
- **`nint` and `nuint`** are the names of `IntPtr` and `UIntPtr`. An `int` goes to a `nint`, and a `nint` to a `long`,
  without a cast. They calculate as a `long` and a `ulong`, and `n * 2` is a `nint` again. They have the size of the
  process: in a 32-bit one, they calculate as an `int` and a `uint`. A file from `xs compile` keeps the size of the process
  that made it. A type of your application with one of these names comes before the built-in one.
- **`decimal` does not mix** with `float` or `double`. Convert one side.
- **A nullable operand** makes the result nullable. `null` on either side of an arithmetic operator
  gives `null`.
- **Choices**, `x ? 1 : 2.5`, `x ?? 5` and `if ( x ) 1; else 2.5;`, take the common type of both
  sides.
- **Text** joins with anything. When either side of `+` is a `string`, the other can be any value.

`!` needs a `bool`. Write `~` for the bitwise complement of a number.
