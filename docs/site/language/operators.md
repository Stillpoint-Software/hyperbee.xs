---
layout: default
title: Operators
parent: Language
nav_order: 10
description: "Every XS operator: arithmetic, checked and unchecked overflow, comparison, bitwise, null checks, assignment and precedence."
---

# Operators

An operator becomes the expression of the same meaning, such as `Expression.Add` for `+` and `Expression.Power` for `**`. `?` and `!?` test for true and false. [Precedence](#precedence) is at the end of this page.

## Unary Operators

```xs
var x = 5;
var isNegative = -x;
var same = +x;                 // Gives a byte, a short or a char as an int
var isNot = !( x == 5 );
var isTrue = ?( x == 5 );
var isFalse = !?( x == 5 );
var flipped = ~x;              // Bitwise complement
var whole = (int) 5.9;         // Cast
```

## Binary Operators

```xs
var x = 7;
var y = 2;
var sum = x + y;       // Addition
var text = "n = " + x; // Joins text when either side is a string
var diff = x - y;      // Subtraction
var product = x * y;   // Multiplication
var quotient = x / y;  // Division
var remainder = x % y; // Modulo
var power = x ** y;    // Exponentiation
```

`**` works on numbers, and gives the right number or an error:

- **Whole numbers** are worked out exactly, and the result has the type of the left side. A type smaller than `int` gives an `int`.
- **A result that doesn't fit** is an error: `100000 ** 2` is too large for an `int`. Start with a larger type, as in `100000L ** 2`, or with a `double`, as in `100000.0 ** 2`.
- **A negative exponent** needs a `double` or a `decimal` on the left. `2 ** -1` is an error, and `2.0 ** -1` is `0.5`.
- **A `double` or `float` on either side** gives a `double` or `float`: `2 ** 0.5` is `1.414...`.
- **A `decimal`** is multiplied by itself, so it keeps up to 28 digits, and it needs a whole number as the exponent. It can't be used with a `double`, as in other calculations. For a root, convert it first: `(double) price ** 0.5`.

The error is a syntax error when both sides are constants. With a variable, the script throws an `OverflowException` or an `ArithmeticException` when it runs.

`x **= y` needs a result that fits `x`, so `x **= 0.5` is refused when `x` is an `int`.

### Results that don't fit

A whole number that gets too large or too small for its type wraps around without an error. This applies to `+`, `-`, `*`, `++`, `--` and the compound assignments such as `+=`, also when both sides are constants:

```xs
100000 * 100000;          // 1410065408, because 10000000000 doesn't fit an int
100000L * 100000;         // 10000000000

var count = int.MaxValue;
count++;                  // count is now int.MinValue
```

Use a `long`, `double` or `decimal` when a result can get large. One of them on either side is enough. A `decimal` that gets too large is an error, and a `double` gives infinity.

A cast wraps around too: `(byte) 300` is `44`. A cast from a `decimal` gives an error.

`**` is different: it never wraps around, and gives an error.

`checked` turns a result that doesn't fit into an `OverflowException`, and `unchecked` turns that off again. Both take a value in parentheses or a block:

```xs
var count = int.MaxValue;
var text = "fits";
try { count = checked( count + 1 ); } catch ( OverflowException ) { text = "too large"; }

checked {
    var small = (byte) 200;        // casts are checked too
    count = unchecked( count + 1 );
}
text; // "too large"
```

- **It counts for what is written inside it**, also in lambdas. A function that is called there keeps its own rules.
- **It has no effect** on a `float` or `double`, on shifts, or on `**`.

### Division by zero

A whole number or a `decimal` can't be divided by zero. `1 / 0` is a syntax error when both sides are constants, and so is a result that never fits, as in `int.MinValue / -1` or `decimal.MaxValue + 1`. With a variable, it throws when it runs. A `float` or `double` gives infinity or `NaN` instead:

```xs
1.0 / 0 == double.PositiveInfinity; // true
```

## Comparison Operators

```xs
var x = 7;
var y = 2;
var isEqual = x == y;           // Equality
var isNotEqual = x != y;        // Inequality
var isGreater = x > y;          // Greater than
var isLess = x < y;             // Less than
var isGreaterOrEqual = x >= y;  // Greater than or equal
var isLessOrEqual = x <= y;     // Less than or equal
```

Two structs whose type has no `==` of its own are equal when their `Equals` says so, which by default compares what they
hold. Two objects of a class without an `==` are equal when they are the same object.

```xs
var p = new KeyValuePair<int, string>( 1, "a" );
var q = new KeyValuePair<int, string>( 1, "a" );
var isSame = p == q;           // true
```

## Logical Operators

```xs
var a = true;
var b = false;
var andResult = a && b;        // Logical AND
var orResult = a || b;         // Logical OR
var notResult = !a;            // Logical NOT
```

## Bitwise Operators

```xs
var x = 6;
var y = 3;
var xorResult = x ^ y;       // Bitwise XOR
var andResult = x & y;       // Bitwise AND
var orResult = x | y;        // Bitwise OR
var leftShift = x << y;      // Left Shift
var rightShift = x >> y;     // Right Shift
var unsigned = -8 >>> 28;    // Right Shift that fills up with zeros, 15 here
```

## Prefix and Postfix Operators

```xs
var x = 5;
var a = new int[] { 1 };
var postinc = x++;           // Post-increment
var postdec = x--;           // Post-decrement
var preinc = ++x;            // Pre-increment
var predec = --x;            // Pre-decrement

a[0]++;                      // An array element, indexer, field or property works too
```

## Null Checks

```xs
string a = null;
var b = "none";
string s = null;
List<int> list = null;
var result = a ?? b;           // 'a' if not null, otherwise 'b'
var length = s?.Length;        // null if 's' is null, and the rest is skipped
var first = list?[0];
```

`p == null` works for every nullable value, also when its type has no `==` of its own:

```xs
KeyValuePair<string, int>? p = null;
var isMissing = p == null;     // true
```

## From the end, and parts

```xs
var numbers = new int[] { 1, 2, 3, 4 };
var last = numbers[^1];        // 4
var part = numbers[1..3];      // 2, 3
```

See [Members and Indexers](members-and-indexers.html).

## Not null

`s!` says that `s` is not `null`. XS doesn't warn about `null`, so it changes nothing.

```xs
string s = "text";
s!.Length; // 4
```

## Choices

```xs
var x = 42;
var size = x > 9 ? "big" : "small";
```

## Assignment Operators

```xs
var y = 3;
var s = "text";
int? z = null;
var x = 10;     // Simple assignment
x += 5;         // Addition assignment
s += "more";    // Appends text to a string
x -= 3;         // Subtraction assignment
x *= 2;         // Multiplication assignment
x /= 4;         // Division assignment
x %= 3;         // Modulo assignment
x **= 2;        // Exponentiation assignment
z ??= y;        // Null-coalescing assignment

x ^= y;         // XOR assignment
x &= y;         // AND assignment
x |= y;         // OR assignment
x <<= 1;        // Left shift assignment
x >>= 1;        // Right shift assignment
x >>>= 1;       // Right shift assignment that fills up with zeros
```

## After a block

If a statement ends with a `}`, an operator right after it is an error. Use parentheses for one expression, or a `;` for two statements:

```xs
var x = 5;
if ( x > 1 ) { x = 3; };
-x; // -3
```

As part of a value, an operator takes all of an `if`, `switch` or `try`:

```xs
var x = 5;
var y = if ( x > 1 ) { 10; } else { 20; } + 100;
y; // 110
```

See [Blocks and Scope](blocks-and-scope.html#where-a-statement-ends).

## Precedence

From the tightest to the loosest:

| Level | Operators | Associativity |
|---|---|---|
| 1 | `.` `?.` `[]` `?[]` call, postfix `++` `--` `!` | left |
| 2 | `as` `as?` | left |
| 3 | prefix `++` `--`, `?` `!?` `!` `-` `+` `~` `^`, `(T)` | prefix |
| 4 | `..`, then `x switch { ... }`, then `**` | none, left, right |
| 5 | `*` `/` `%` | left |
| 6 | `+` `-` | left |
| 7 | `<<` `>>` `>>>` | left |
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

Watch two levels if you know C#. `**` binds tighter than `*`. `as` binds tighter than the unary
operators, so `-x as int` is `-(x as int)`.
