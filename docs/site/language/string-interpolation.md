---
layout: default
title: String Interpolation
parent: Language
nav_order: 21
---

# String Interpolation

String interpolation is a way to construct strings by embedding expressions within string literals. XS has `$"..."` strings and backtick strings.

The backtick form requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
var price = 12.5;
var count = 3;
var line = $"{count,5} at {price:F2}"; // a width and a format, as in C#
var path = $@"C:\data\{count}";
```

A backtick string takes the names of variables, and nothing else in braces. Use `$"..."` for an expression, a width or a format.

```xs
var value = 42;
var answer = `The answer to life, the universe, and everything is {value}.`;
```
