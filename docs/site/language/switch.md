---
layout: default
title: Switch
parent: Language
nav_order: 16
description: "Choose between cases in XS with switch statements and switch expressions, with patterns and when."
---

# Switch

`switch` chooses between cases, by value or by [pattern](pattern-matching.html). XS has the `switch` statement, which can also give a value, and the `x switch { ... }` expression of C#.

## Usage

```xs
var x = 42;
var result = switch ( x ) {
    case 1: "One";
    case 42: "The answer to life, the universe, and everything";
    default: "Other";
};
result;
```

A `switch` has a value when it has a `default` and every case ends with a value of the same type. A case that throws needs no value.

A case can also end with `break`, as in C#. Labels can share a case, and `continue` goes on with the loop around the `switch`.

```xs
var x = 2;
var size = "";
switch ( x ) {
    case 1:
    case 2:
        size = "small";
        break;
    default:
        size = "large";
        break;
}
size; // "small"
```

## Patterns

A `case` can test more than a value, and `when` adds a condition:

```xs
object value = 42;
var result = "";
switch ( value ) {
    case int n when n > 10:
        result = "big";
        break;
    case string { Length: 0 }:
        result = "empty";
        break;
    case string text:
        result = text;
        break;
    case null:
        result = "nothing";
        break;
}
result; // "big"
```

## Switch expressions

`x switch { ... }` chooses a value, as in C#:

```xs
var x = 12;
var size = x switch {
    < 0 => throw new ArgumentException( "negative" ),
    0 => "none",
    > 0 and < 10 => "small",
    var n when n % 2 == 0 => "even",
    _ => "large"
};
size; // "even"
```

When no arm matches, it throws a `SwitchExpressionException`. See [Pattern Matching](pattern-matching.html) for every pattern.
