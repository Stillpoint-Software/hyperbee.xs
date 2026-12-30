---
layout: default
title: Overview
nav_order: 1
description: "XS is a lightweight, extensible scripting language for .NET expression trees, with async and await. Install, quick start, and when to use it."
---
# XS: a scripting language for .NET expression trees

Expression trees are powerful, and hard to write by hand. With XS you write a script, and get a standard expression tree that you can inspect, transform, compile to a delegate or save as an assembly. It supports `async` and `await`, you can extend the language with your own keywords and expressions, and it is a lightweight choice where Roslyn is too heavy.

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

## Write and debug in VS Code

The [VS Code extension](vscode.html) completes your code, shows errors as you type, and runs a script when you press F5. You can set breakpoints, step through the script, and watch any expression.

[![A script stopped at a breakpoint in VS Code, with its variables and watches](images/vscode-debug.png)](vscode.html)

---

## Why XS

Expression trees let your application build code while it runs. The trouble is writing them. Microsoft's own [documentation](https://learn.microsoft.com/en-us/dotnet/csharp/advanced-topics/expression-trees/expression-trees-building) says that "the more complicated expression tree that you want to build, the more difficult the code is to manage and to read." A loop, a `switch` or a `try` soon becomes a page of nested factory calls.

XS takes that work away. You write the logic as a script, and XS builds the tree for you. It's a standard expression tree, so it runs as fast as one you build by hand, and you can still inspect it, change it or combine it with your own before you compile it.

XS also goes further than .NET's expression trees do. They have no `async` and `await`, `yield`, `foreach` or `using`. XS gives you all of them.

And when you need something that XS doesn't have, you can add it. `foreach`, `async` and `using` are themselves [extensions](extensions.html), built with the same interface that you use to add your own keywords and expressions.

---

## When to use it

XS is a great fit when you want to:

- Generate expression trees without writing them by hand.
- Let your application run logic that arrives at runtime, such as business rules, formulas or workflows.
- Give your users a small language of their own, with keywords that match your domain.
- Use `async`, loops and exception handling in dynamic code, without bringing in a full compiler.

---

## XS and Roslyn

Roslyn is a full C# compiler. If you need to compile or analyze whole C# programs, it's the right tool. If you only need to run some logic at runtime, it's a lot to carry. Your application has to load the compiler, wait for it to warm up, and keep it in memory. Roslyn scripting also loads a new assembly for every script, and those assemblies stay in memory until your application exits.

XS is much lighter. It parses a script straight into an expression tree, and compiles the tree to a delegate. There's no C# compiler to start and no assembly for each script, and .NET can free a script's memory when you're done with it.

You also get things that Roslyn scripting doesn't offer. You can examine and change the expression tree of a script before it runs, and you can add your own syntax to the language.

See the [comparison page](comparison.html) for more, including DynamicExpresso and Dynamic LINQ.

---

## Documentation

| Topic | Description |
|-------|-------------|
| [Comparison](comparison.html) | XS, Roslyn scripting, DynamicExpresso and Dynamic LINQ |
| [Language](language/language.html) | Every feature of the language, with samples |
| [Grammar](language/grammar.html) | The exact syntax, precedence, keywords and limits |
| [Examples](examples.html) | Longer scripts |
| [VS Code](vscode.html) | Installing the extension, and writing and debugging `.xs` files |
| [Running Scripts](running-scripts.html) | Inputs, your own types, `async` scripts, errors, interrupts and compilers |
| [Expression Trees](expression-trees.html) | `Parse`, `ToExpressionString()` and `ToXS()` |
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
