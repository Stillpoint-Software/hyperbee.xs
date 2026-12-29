---
layout: default
title: Try, catch and finally
parent: Language
nav_order: 23
description: "Handle exceptions in XS with try, catch, when and finally, and throw."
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

A `catch` can name the type of the exception, and a variable for it. Without a type, it takes every exception. `throw;` in a `catch` throws the same exception again.

```xs
var number = 0;
try {
    number = int.Parse( "towel" );
} catch {
    number = 42;
}
number; // 42
```

The type has to be an exception. `catch ( int x )` is a syntax error, because nothing can throw an `int`. So is a `catch` that can never run, because one before it already takes its exceptions:

```
try {
    int.Parse( "towel" );
} catch ( Exception ) {
    0;
} catch ( FormatException ) { // This catch never runs, because an earlier one takes every 'System.Exception'.
    1;
}
```

A `try` needs at least one `catch` or a `finally`, and `throw;` needs a `catch` around it.

## When

`when` adds a condition. If it is `false`, the `catch` is skipped and the next one is tried:

```xs
var message = "";
try {
    throw new ArgumentException( "No towel" );
} catch ( ArgumentException e ) when ( e.Message == "No tea" ) {
    message = "tea";
} catch ( ArgumentException e ) when ( e.Message == "No towel" ) {
    message = "towel";
}
message; // "towel"
```

In an `async` block, the condition can't use `await`, because .NET picks the `catch` before it leaves the `try`. Move the `await` into the body, and throw the exception again when it isn't for you:

```xs
await async {
    try {
        throw new Exception( "No towel" );
    } catch ( Exception e ) {
        if ( !( await Task.FromResult( e.Message == "No towel" ) ) ) {
            throw;
        }
        "towel";
    }
}; // "towel"
```

A `catch` after this one doesn't get the exception that `throw;` throws. Put its code in the same `catch`.

## Throw as a value

`throw` can also stand where a value is expected: after `??`, on one side of `? :`, as the body of a lambda, or in a `switch` arm. A part of an `if`, `switch` or `try` that throws needs no value either, as long as the other parts have one of the same type.

```xs
string input = "Arthur";
var name = input ?? throw new ArgumentException( "No name" );
```
