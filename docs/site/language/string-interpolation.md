---
layout: default
title: String Interpolation
parent: Language
nav_order: 25
description: "Put values in text in XS with interpolated strings and backtick strings, with widths and formats."
---

<!-- {% raw %} -->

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

A backtick string follows the same rules, and can hold quotes without an escape:

```xs
var value = 42;
var answer = `The answer to life, the universe, and everything is {value}.`;
var next = `After "{value}" comes {value + 1,5:D3}.`;
```

In both forms, write a brace in the text twice: `{{` and `}}`. In a backtick string, `` \` `` is a backtick.

A format that the type of the value does not have, such as `$"{5:Q}"`, is a syntax error. Text, a `bool` and any type that is not `IFormattable`, such as a list, have no formats, so a format on one is a syntax error. This also finds JSON with single braces, as in `` `{ "k": 1 }` ``. Write `` `{{ "k": 1 }}` ``.

<!-- {% endraw %} -->
