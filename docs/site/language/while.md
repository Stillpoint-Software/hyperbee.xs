---
layout: default
title: While
parent: Language
nav_order: 20
description: "Repeat a block in XS while a condition is true."
---

# While Loop

`while` repeats a block as long as its condition is true. It checks the condition before each pass. .NET's expression trees have no `while`, so XS makes an expression that reduces to an `Expression.Loop`.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
var x = 0;
while ( x < 42 ) {
    x++;
}
x; // 42
```
