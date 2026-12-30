---
layout: default
title: Async and await
parent: Language
nav_order: 29
description: "Write asynchronous code in XS with async blocks and await, including Task<T> and ValueTask results."
---

# Async/Await

An `async { ... }` block runs asynchronous code and gives a `Task`. Inside it, `await` waits for a task without blocking the thread. .NET's expression trees have no `async`, so XS makes an expression that reduces to a state machine.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
async {
    await Task.Delay( 100 );
    // code to execute after the delay
}
```

A `return` ends the async block, and its value is the result of the block's task. It does not end the script around it. Without a `return`, the result is the value of the last statement. When the values have different types, the block gives the one that all the others convert to, as a [lambda](lambdas.html) does.

```xs
var task = async {
    await Task.Delay( 100 );
    if ( true ) {
        return 1;
    }
    0;
};

await task; // 1
```

Where a `Task<T>` is expected, each value converts to its `T`:

```xs
Func<Task<double>> one = () => async { return 1; }; // 1.0
Task<object> any = async { return "a"; };
```

Where a `ValueTask` or a `ValueTask<T>` is expected, the block becomes one:

```xs
ValueTask<int> Load( int id ) => async { await Task.Delay( 1 ); id * 10; };

await Load( 4 ); // 40
```

`async { }` gives a `Task` that is done.

## Await outside an async block

An `await` that is not in an `async` block blocks the thread until the task is done, and then gives its result. That is handy in a prompt or a test. In an application, put the whole script in an `async` block, so that the host gets a `Task` to await. [Running scripts](../running-scripts.html#scripts-that-wait) shows how.

## What await applies to

`await` applies to what comes directly after it, as `-` does. An operator after that works with the result. Use parentheses to wait for the whole expression:

```xs
var add = ( int a, int b ) => async { await Task.Delay( 1 ); a + b; };

await add( 1, 2 ) + 10; // 13
await ( true ? add( 1, 2 ) : add( 3, 4 ) ); // 3
```

`await` can't be used in the `when` of a `catch` in an async block. See [Try-Catch-Finally](try-catch-finally.html#when) for the way around it.
