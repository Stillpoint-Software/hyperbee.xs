---
layout: default
title: Yield
parent: Language
nav_order: 35
description: "Make a sequence in XS with an enumerable block and yield."
---

# Yield

The `yield` within an `enumerable` block allows you to return a value from a function and then continue execution. The `break` keyword can be used to exit the block early. An `enumerable` block needs at least one `yield`, and a `yield` needs an `enumerable` block around it. The items take the type of the first one, and `return` can't be used in the block.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
var items = enumerable {
    yield 1;
    yield 2;
    break;
    yield 3;
};
items.Count(); // 2
```
