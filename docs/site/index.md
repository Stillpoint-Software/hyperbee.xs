---
layout: default
title: Overview
nav_order: 1
description: "XS is a C#-like scripting language for .NET that compiles scripts to delegates and expression trees at runtime. Install, quick start, and when to use it."
---
# XS: a C#-like scripting language for .NET

XS compiles scripts to .NET delegates at runtime. The syntax follows C#, and each script becomes a standard expression tree (`System.Linq.Expressions`), so your application can run it, inspect it, transform it or save it as an assembly.

Use it for rules, formulas, user-defined logic and domain-specific languages, without the size and compile time of a full C# compiler.

---

## Quick start

```
dotnet add package Hyperbee.XS
dotnet add package Hyperbee.XS.Extensions
```

```csharp
using Hyperbee.XS;
using Hyperbee.Xs.Extensions;

var config = new XsConfig { Extensions = [.. XsExtensions.Extensions()] };
var parser = new XsParser( config );

var getTotal = parser.Compile<Func<List<decimal>, decimal>>(
    """
    var total = 0m;

    foreach ( var price in prices ) {
        total += price switch {
            > 100m => price * 0.9m,
            _ => price
        };
    }

    total; // the last expression is the result
    """, "prices" );

var total = getTotal( [20m, 200m] ); // 200
```

A compiled script is an ordinary delegate. Compile it once, and call it as often as you like. [Running Scripts](running-scripts.html) explains inputs, your own types, and errors.

The packages target `net11.0`, `net10.0` and `netstandard2.1`. A project on .NET 8 or 9 uses the `netstandard2.1` build.

---

## The language

Most C# statements and expressions work as they are. `if`, `switch`, `try` and blocks also have a value:

```xs
int Total( int price, int count = 1 ) => price * count;

var items = [( name: "pen", price: 3 ), ( name: "book", price: 20 )];
var total = items.Sum( item => Total( item.price, count: 2 ) );
var size = if ( total > 40 ) { "big"; } else { "small"; };

`{items[^1].name}, {total}, {size}`; // "book, 46, big"
```

The [language reference](language/language.html) has a page for each feature.

---

## When to use it

- **Your application runs logic that it gets at runtime**, and one expression is not enough. XS has variables, loops, functions, `try`, `async` and pattern matching.
- **You compile many scripts.** XS compiles a small script in about a millisecond, and loads no assembly for it.
- **You build expression trees by hand**, and would rather write them as code.
- **You want your own keywords.** An [extension](extensions.html) adds syntax to the parser.

XS is not a sandbox, and a script can't declare a class. [Comparison](comparison.html) says when Roslyn scripting, DynamicExpresso or Dynamic LINQ fits better.

---

## Documentation

| Topic | Description |
|-------|-------------|
| [Comparison](comparison.html) | XS, Roslyn scripting, DynamicExpresso and Dynamic LINQ |
| [Language](language/language.html) | Every feature of the language, with samples |
| [Grammar](language/grammar.html) | The exact syntax, precedence, keywords and limits |
| [Examples](examples.html) | Longer scripts |
| [Running Scripts](running-scripts.html) | Inputs, your own types, `async` scripts, errors, interrupts and compilers |
| [Expression Trees](expression-trees.html) | `Parse`, `ToExpressionString()` and `ToXS()` |
| [VS Code](vscode.html) | Writing and debugging `.xs` files in the editor |
| [Debugging](debugging.html) | Debugging from your application: breakpoints, stepping, changing variables and following calls |
| [Warnings](warnings.html) | Code that runs but is probably a mistake |
| [Extensions](extensions.html) | Adding your own syntax |
| [Notebooks](interactive.html) | XS in Polyglot Notebooks |
| [Command line tool](cli/cli.html) | The `xs` tool: `run`, `compile` and `repl` |

---

## Credits

- [Parlot](https://github.com/sebastienros/parlot) for the fast .NET parser combinator.
- [Starlight](https://starlight.astro.build/) for the documentation theme.

## Contributing

We welcome contributions! Please see our [Contributing Guide](https://github.com/Stillpoint-Software/.github/blob/main/.github/CONTRIBUTING.md) for more details.
