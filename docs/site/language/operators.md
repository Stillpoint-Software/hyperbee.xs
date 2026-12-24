---
layout: default
title: Operators
parent: Language
nav_order: 13
---

# Operators

## Unary Operators

```
var isNegative = -x;
var isNot = !x;
var isTrue = ?(1 == 1);
var isFalse = !?(true);
var flipped = ~x;              // Bitwise complement
var whole = (int) 5.9;         // Cast
```

## Binary Operators

```
var sum = x + y;       // Addition
var text = "n = " + x; // Joins text when either side is a string
var diff = x - y;      // Subtraction
var product = x * y;   // Multiplication
var quotient = x / y;  // Division
var remainder = x % y; // Modulo
var power = x ** y;    // Exponentiation
```

## Comparison Operators

```
var isEqual = x == y;           // Equality
var isNotEqual = x != y;        // Inequality
var isGreater = x > y;          // Greater than
var isLess = x < y;             // Less than
var isGreaterOrEqual = x >= y;  // Greater than or equal
var isLessOrEqual = x <= y;     // Less than or equal
```

## Logical Operators

```
var andResult = a && b;        // Logical AND
var orResult = a || b;         // Logical OR
var notResult = !a;            // Logical NOT
```

## Bitwise Operators

```
var xorResult = x ^ y;       // Bitwise XOR 
var andResult = x & y;       // Bitwise AND 
var orResult = x | y;        // Bitwise OR 
var leftShift = x << y;      // Left Shift 
var rightShift = x >> y;     // Right Shift
```

## Prefix and Postfix Operators

```
var postinc = x++;           // Post-increment
var postdec = x--;           // Post-decrement
var preinc = ++x;            // Pre-increment
var predec = --x;            // Pre-decrement

a[0]++;                      // An array element, indexer, field or property works too
```

## Null Checks

```
var result = a ?? b;           // 'a' if not null, otherwise 'b'
var length = s?.Length;        // null if 's' is null, and the rest is skipped
var first = list?[0];
```

## Choices

```
var size = x > 9 ? "big" : "small";
```

## Assignment Operators

```
var x = 10;     // Simple assignment
x += 5;         // Addition assignment
s += "more";    // Appends text to a string
x -= 3;         // Subtraction assignment
x *= 2;         // Multiplication assignment
x /= 4;         // Division assignment
x %= 3;         // Modulo assignment
x **= 2;        // Exponentiation assignment
x ??= y;        // Null-coalescing assignment

x ^= y;         // XOR assignment
x &= y;         // AND assignment
x |= y;         // OR assignment
x <<= 1;        // Left shift assignment
x >>= 1;        // Right shift assignment
```

## Precedence

Binary operators follow C# precedence. Tightest first:

| Level | Operators | Associativity |
|---|---|---|
| 1 | `.` `?.` `[]` `?[]` call, postfix `++` `--` | left |
| 2 | `as` `as?` | left |
| 3 | prefix `++` `--`, `?` `!?` `!` `-` `~`, `(T)` | prefix |
| 4 | `x switch { ... }`, then `**` | left, right |
| 5 | `*` `/` `%` | left |
| 6 | `+` `-` | left |
| 7 | `<<` `>>` | left |
| 8 | `<` `<=` `>` `>=` `is` | left |
| 9 | `==` `!=` | left |
| 10 | `&` | left |
| 11 | `^` | left |
| 12 | `\|` | left |
| 13 | `&&` | left |
| 14 | `\|\|` | left |
| 15 | `??` | right |
| 16 | `? :` | right |
| 17 | `=` and every compound assignment | right |

So `x == 1 + 2` is `x == (1 + 2)`, and `a < b && b < c` is `(a < b) && (b < c)`.

Two levels differ from C#. `**` has no C# counterpart. `as` binds tighter than the unary
operators, so `-x as int` is `-(x as int)`.

