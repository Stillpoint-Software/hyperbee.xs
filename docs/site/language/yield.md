---
layout: default
title: Yield
parent: Language
nav_order: 31
---

# Yield

The `yield` within an `enumerable` block allows you to return a value from a function and then continue execution. The `break` keyword can be used to exit the block early. An `enumerable` block needs at least one `yield`.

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
