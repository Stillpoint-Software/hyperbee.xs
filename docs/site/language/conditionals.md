---
layout: default
title: Conditionals
parent: Language
nav_order: 15
description: "Use if and else in XS, as a statement and as an expression with a value."
---

# Conditionals

`if` runs one of two branches, and has the value of the branch that ran. `if` and `? :` both become an `Expression.Condition`.

## Usage

```xs
var x = 42;
if ( x == 42 ) {
    x = 0;
} else {
    x++;
}
```

An `if` is also an expression, and its value is that of the branch that ran. It needs a `;` when it is only part of a statement, as here:

```xs
var x = 42;
var result = if ( x == 42 ) {
    "The answer to everything.";
} else {
    "Just a number.";
};
result;
```

When a statement starts with `if`, an operator after its last `}` is an error, because it could also start a new statement. To go on with the value of the `if`, put it in parentheses:

```xs
var x = 42;
( if ( x == 42 ) { 1; } else { 2; } ) + 10; // 11
```

The branches need a common type for the `if` to have a value. A branch that throws needs none. For a short choice, use `? :`:

```xs
var x = 42;
var size = x > 9 ? "big" : "small";
```
