---
layout: default
title: Async-Await
parent: Language
nav_order: 2
---

# Async/Await

Async blocks are used to write asynchronous code. They allow you to await tasks without blocking the main thread.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```
async {
    await Task.Delay(1000);
    // code to execute after delay
}
```

A `return` ends the async block, and its value is the result of the block's task. It does not end the script around it. Without a `return`, the result is the value of the last statement.

```
var task = async {
    await Task.Delay(1000);
    if (true) {
        return 1;
    }
    0;
};

await task; // 1
```
