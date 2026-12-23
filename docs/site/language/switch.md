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
