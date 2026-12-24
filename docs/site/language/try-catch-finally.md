---
layout: default
title: Try-Catch-Finally
parent: Language
nav_order: 23
---

# Try-Catch-Finally

The `try` block contains code that may throw an exception. The `catch` block contains code that handles the exception if one is thrown.
The `finally` block contains code that is always executed after the `try` block, regardless of whether an exception was thrown.

## Usage

```xs
var message = "";
try {
    throw new InvalidOperationException( "An error occurred" );
} catch ( ArgumentException ) {
    message = "Bad argument";
} catch ( Exception e ) {
    message = e.Message;
} finally {
    message += ".";
}
message; // "An error occurred."
```

A `catch` names the type of the exception. The variable is optional. `throw;` in a `catch` throws the same exception again.

## Throw as a value

`throw` can also stand where a value is expected: after `??`, on one side of `? :`, as the body of a lambda, or in a `switch` arm.

```xs
string input = "Arthur";
var name = input ?? throw new ArgumentException( "No name" );
```
