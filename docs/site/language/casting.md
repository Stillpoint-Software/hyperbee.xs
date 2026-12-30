---
layout: default
title: Casting
parent: Language
nav_order: 12
description: "Convert and test types in XS with casts, as, as? and is."
---

# Casting

XS converts a value with `(int) x`, `x as int` or `x as? int`, and tests its type with `x is int`. `as` fails when it can't convert, and `as?` gives `null`. This is not what `as` does in C#, where it gives `null`.

## Usage

```xs
var value = 42L;
var cast = (int) value;
var same = value as int;
var isInt = value is int;
var safeCast = value as? int;
```

`is` can also name the value it finds, or test it further:

```xs
object value = 42L;
if ( value is long n and > 10 ) { n; }
```

See [Pattern Matching](pattern-matching.html) for every pattern.

`as` converts, and fails when it can't, the way `(int) value` does. `as?` gives `null` instead. Both take a tuple type too, as in `value as ( int id, string name )`.
