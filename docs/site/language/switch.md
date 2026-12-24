---
layout: default
title: Switch Statements
parent: Language
nav_order: 16
---

# Switch

The `switch` statement evaluates an expression and executes the corresponding case block based on the value of the expression.

## Usage

```
var x = 42;
var result = switch (x) {
    case 1: "One";
    case 42: "The answer to life, the universe, and everything";
    default: "Other";
};
result;
```

A `switch` has a value when it has a `default` and every case ends with a value of the same type.

A case can also end with `break`, as in C#. Labels can share a case, and `continue` goes on with the loop around the `switch`.

```
var size = "";
switch (x) {
    case 1:
    case 2: size = "small"; break;
    default: size = "large"; break;
}
```

## Patterns

A `case` can test more than a value, and `when` adds a condition:

```
switch (value) {
    case int n when n > 10: result = "big"; break;
    case string { Length: 0 }: result = "empty"; break;
    case string text: result = text; break;
    case null: result = "nothing"; break;
}
```

`x switch { ... }` chooses a value, as in C#:

```
var size = x switch {
    < 0 => throw new ArgumentException( "negative" ),
    0 => "none",
    > 0 and < 10 => "small",
    var n when n % 2 == 0 => "even",
    _ => "large"
};
```

When no arm matches, it throws a `SwitchExpressionException`. The same patterns work after `is`. [Grammar](grammar.md#patterns) lists them all.
