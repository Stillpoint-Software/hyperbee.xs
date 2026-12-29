---
layout: default
title: While
parent: Language
nav_order: 34
description: "Repeat a block in XS while a condition is true."
---

# While Loop

The `while` loop is used to repeat a block of code while a specified condition is true.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
var x = 0;
while ( x < 42 ) {
    x++;
}
x; // 42
```
