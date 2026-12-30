---
layout: default
title: Literals and comments
parent: Language
nav_order: 3
description: "Number, character, string and other literals in XS, and comments."
---

# Literals and Comments

A literal is a value written in the script, such as `42`, `'x'` or `"text"`. It becomes an `Expression.Constant`. Comments leave nothing in the tree.

## Numbers

```xs
var count = 42;
var million = 1_000_000;
var mask = 0xFF;
var bits = 0b1010;
var ratio = 2.5;
var tiny = 1e-3;
var price = 12.50m;
```

A suffix chooses the type. [Type System](type-system.html) lists them. Without one, a number with a decimal point or an exponent is a `double`, and a whole number is an `int`, or a larger type when it doesn't fit.

## Characters and strings

```xs
var letter = 'x';
var text = "a \"quoted\" word,\tand a tab";
var path = @"C:\temp";
var raw = """He said "hello".""";
```

- **`"..."`** takes escapes, such as `\n`, `\t`, `\"` and `\u0041`.
- **`@"..."`** takes no escapes. Write `""` for a quote.
- **`"""..."""`** takes no escapes, and can hold quotes. Use more quotes around it to hold three in a row.
- **`$"..."`** and backtick strings hold values. See [String Interpolation](string-interpolation.html).

## Other literals

`true`, `false` and `null`. `null` takes the type its place asks for, and is an `object` on its own.

```xs
var done = true;
string name = null;
```

## Comments

```xs
// up to the end of the line
var x = /* between two tokens */ 42;
/* over
   several lines */
x;
```

Block comments don't nest.
