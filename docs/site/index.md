---
layout: default
title: Overview
nav_order: 1
description: "XS is a lightweight, extensible scripting language for .NET expression trees, with async and await. Install, quick start, and when to use it."
---
# XS: a scripting language for .NET expression trees

Expression trees are powerful, and hard to write by hand. With XS you write a script, and get a standard expression tree that you can inspect, transform, compile to a delegate or save as an assembly. It supports `async` and `await`, you can extend the language with your own keywords and expressions, and it is a lightweight choice where Roslyn is too heavy.

- **Expression trees without the hand work.** A loop with an `if` takes nested calls such as `Expression.Loop`, `Expression.Condition` and `Expression.Label`. In XS you write the loop.
- **More than .NET's trees have.** `System.Linq.Expressions` has no `async`, `yield`, `foreach` or `using`. XS adds them as expressions that reduce to standard ones.
- **Your own language features.** An [extension](extensions.html) adds a keyword, an operator or a literal, and decides which expression it becomes.
- **Lightweight.** XS compiles a small script in about a millisecond, and loads no assembly for it. In the same [measurement](comparison.html), Roslyn scripting took about 140 ms and loaded one for each script.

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

A compiled script is an ordinary delegate. Compile it once, and call it as often as you like. `Parse` gives the [expression tree](expression-trees.html) instead. [Running Scripts](running-scripts.html) explains inputs, your own types, and errors.

The packages target `net11.0`, `net10.0` and `netstandard2.1`. A project on .NET 8 or 9 uses the `netstandard2.1` build.

---

## The language

In XS everything is an expression, as in the trees that it makes. So `if`, `switch`, `try` and blocks have a value:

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

- **You build expression trees**, and would rather write them as code.
- **You need `async`, `yield`, `foreach` or `using`** in an expression tree.
- **You want a language of your own** for rules, formulas or another domain, with your own keywords.
- **Your application runs logic that it gets at runtime**, and Roslyn is too heavy for it.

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
