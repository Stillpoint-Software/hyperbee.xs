---
layout: default
title: Conditionals
parent: Language
nav_order: 5
---

# Conditionals

The `if` statement is used to perform different actions based on different test conditions.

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

When a statement starts with `if`, it ends at its last `}`. To go on with its value, put the `if` in parentheses:

```xs
var x = 42;
( if ( x == 42 ) { 1; } else { 2; } ) + 10; // 11
```

The branches need a common type for the `if` to have a value. A branch that throws needs none. For a short choice, use `? :`:

```xs
var x = 42;
var size = x > 9 ? "big" : "small";
```
