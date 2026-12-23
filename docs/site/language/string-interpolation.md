---
layout: default
title: String Interpolation
parent: Language
nav_order: 15
---

# String Interpolation

String interpolation is a way to construct strings by embedding expressions within string literals. XS has the `$"..."` strings of C#, and backtick strings.

The backtick form requires the `Hyperbee.XS.Extensions` package.

## Usage

```
var value = 42;
var myString = `The answer to life, the universe, and everything is {value}.`;
```

```
var price = 12.5;
var line = $"{price:F2} for {value,5}";    // a format and a width, as in C#
var path = $@"C:\data\{value}";
```
