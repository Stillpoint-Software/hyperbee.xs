---
layout: default
title: Pattern matching
parent: Language
nav_order: 17
description: "Pattern matching in XS: type, relational, property, tuple and list patterns, with is, case and switch expressions."
---

# Pattern Matching

A pattern tests a value, and can name what it finds. Patterns follow `is`, follow `case` in a [`switch`](switch.html), and start each arm of a `switch` expression.

## Usage

```xs
object value = "Don't panic";
var length = value is string text ? text.Length : 0;
length; // 11
```

## Patterns

| Pattern | Matches | Example |
|---|---|---|
| Constant | a value equal to a literal, an enum member or a `const` | `x is 42` |
| `null` | `null` | `x is null` |
| Type | a value of that type, which it can name | `x is string text` |
| Relational | a value on one side of a constant | `x is >= 10` |
| Property | an object whose members match | `x is { Length: > 3 }` |
| Positional | a [tuple](tuples.html), or a type with `Deconstruct`, whose values match | `x is ( 1, var y )` |
| List | a [list](lists.html#testing-a-list) whose items match | `x is [1, .., var last]` |
| `var` | anything, and names it | `var n when n > 1 => n` |
| `_` | anything, in a `switch` expression | `_ => "other"` |
| `not` `and` `or` | combinations of these | `x is not null` |

`{ }` matches anything but `null`. Parentheses group patterns.

```xs
var x = 42;
var isDigit = x is >= 0 and <= 9;
var isRound = x is 10 or 20 or 30;
var isOther = x is not ( 1 or 2 );

object value = "Marvin";
value is string { Length: > 3 and < 10 } name ? name : "none"; // "Marvin"
```

## Tuples

Patterns in parentheses with a `,` test the values of a tuple one by one. `var ( a, b )` names all of them:

```xs
var point = ( x: 3, y: 0 );
point switch {
    ( 0, 0 ) => "origin",
    ( var x, 0 ) => `on the x axis at {x}`,
    var ( x, y ) => `at {x}, {y}`
}; // "on the x axis at 3"
```

This also tests several values at once:

```xs
var isMember = true;
var total = 120;
( isMember, total ) switch {
    ( true, > 100 ) => 20,
    ( true, _ ) or ( _, > 100 ) => 10,
    _ => 0
}; // 20
```

- **A type can stand before the parentheses**, as in `value is Point( > 0, _ ) p`. The type needs a `Deconstruct` method with that many values, or has to be a tuple.
- **An `object` matches any tuple** with that many values that match.
- **A name before a value is only checked**, as in `( x: 3, y: _ )`. It has to be the name of the value in that place.
- **A tuple type can't follow `is`.** `value is ( int, string )` tests that the two values are an `int` and a `string`.

## Guards

A `case` or an arm that can never run is a syntax error. Either no value matches it, as in `> 5 and < 3`, or the ones before it take everything that it matches. Those count together, so `_` after `true` and `false` is one, and so is `{ Length: 7 }` after `{ Length: > 5 }`.

A `default` that is never reached, and an `is` that always gives the same answer, are accepted. They give a [warning](../warnings.html).

`double.NaN` matches `NaN`, although `x == double.NaN` is never `true`.

`when` adds a condition to a `case` or an arm:

```xs
object value = 42;
value switch {
    int n when n % 2 == 0 => "even",
    int => "odd",
    null => "nothing",
    _ => "not a number"
};
```

## Where a variable can be used

In an `if` or a statement, a variable that a pattern declares stays in scope after it. In the condition of a loop, it belongs to the loop. Where the pattern did not match, the variable has the default of its type.

See [Grammar](grammar.html#patterns) for the exact syntax.
