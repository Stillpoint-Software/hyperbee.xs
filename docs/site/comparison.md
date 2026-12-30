---
layout: default
title: Comparison
nav_order: 4
description: "How XS, the scripting language for expression trees, compares with Roslyn scripting, DynamicExpresso and System.Linq.Dynamic.Core: startup, memory, and what each one runs."
---

# Comparison with Roslyn scripting, DynamicExpresso and Dynamic LINQ

All four turn text into code that your application can run. XS is the one that gives you a whole scripting language, with loops, functions, `async` and your own keywords, and still hands you a standard expression tree.

---

## XS and Roslyn

Roslyn is a full C# compiler. If you need to compile or analyze whole C# programs, it's the right tool. If you only need to run some logic at runtime, it's a lot to carry. Your application has to load the compiler, wait for it to warm up, and keep it in memory. Roslyn scripting also loads a new assembly for every script, and those assemblies stay in memory until your application exits.

XS is much lighter. It parses a script straight into an expression tree, and compiles the tree to a delegate. There's no C# compiler to start and no assembly for each script, and .NET can free a script's memory when you're done with it.

You also get things that Roslyn scripting doesn't offer. You can examine and change the expression tree of a script before it runs, and you can add your own syntax to the language.

---

## XS, DynamicExpresso and Dynamic LINQ

[DynamicExpresso](https://github.com/dynamicexpresso/DynamicExpresso) evaluates a single C# expression, and `System.Linq.Dynamic.Core` builds LINQ queries from text. Like XS, both are small and work with expression trees. XS takes over where one expression isn't enough. It has variables, loops, exception handling, pattern matching, functions and `async`, and you can extend it.

---

## What each one runs

Checked on 2026-12-28 on .NET 10, with XS and its extensions, Roslyn scripting 5.13.0, DynamicExpresso 2.19.6 and Dynamic LINQ 1.8.2. `x` is an `int` input.

| Script | XS | Roslyn | DynamicExpresso | Dynamic LINQ |
|--------|----|--------|-----------------|--------------|
| `x > 1 ? 1 : 0` | Yes | Yes | Yes | Yes |
| `new int[] { 1, 2, 3 }.Where( v => v > 1 ).Count()` | Yes | Yes | Yes | Yes |
| `var` and `foreach` | Yes | Yes | No | No |
| `if ( x > 1 ) { y = 2; }` | Yes | Yes | No | No |
| `try` and `catch` | Yes | Yes | No | No |
| `x is > 5 and < 50` | Yes | Yes | No | No |
| `x switch { > 5 => 1, _ => 0 }` | Yes | Yes | No | No |
| `$"{x}!"` | Yes | Yes | No | No |
| `( x, 2 ).Item2` | Yes | Yes | No | No |
| `list.OfType<string>()` | Yes | Yes | No | No |
| `await` | Yes | Yes | No | No |
| `class A { ... }` | No | Yes | No | No |

DynamicExpresso needs `InterpreterOptions.LambdaExpressions` for the lambda.

---

## Startup and compile time

The first script in a process also pays for loading the library, and that is where a full compiler costs the most. This is the time to turn text into a delegate and call it once, on an Intel Core i9-9980HK:

| | XS | Roslyn | DynamicExpresso | Dynamic LINQ |
|-|----|--------|-----------------|--------------|
| `x * 2 + 1`, first in a new process | 0.3 s | 1.2 s | 0.04 s | 0.3 s |
| A `foreach` with an `if`, first in a new process | 0.6 s | 1.9 s | -- | -- |
| `x * 2 + 1`, after warmup | 0.3 ms | 140-210 ms | 0.4 ms | 0.4-0.5 ms |
| A `foreach` with an `if`, after warmup | 0.9 ms | 140 ms | -- | -- |
| Assemblies loaded for each script | None | One | None | None |

`--` means that the library doesn't run that script. The assemblies that Roslyn scripting loaded were still there after a garbage collection.

- **After warmup** is the median of seven rounds in one process, compiling the script again each time.
- **First in a new process** is the median of five processes. It includes loading the library, but not starting .NET.
- **These are rough figures** from one PC with other programs open, and not from BenchmarkDotNet. Repeated runs differed by up to a factor of two.

This is the script with the `foreach`:

```text
var total = 0; foreach ( var i in new int[] { 1, 2, 3 } ) { if ( i > 1 ) { total += i * x; } } return total;
```

---

## The same script in XS and Roslyn

```csharp
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis.CSharp.Scripting;

// XS: the inputs are parameters of a delegate
var parser = new XsParser( new XsConfig { Extensions = [.. XsExtensions.Extensions()] } );
var xs = parser.Compile<Func<int, int>>( "var y = x * 2; return y + 1;", "x" );
var a = xs( 20 ); // 41

// Roslyn: the inputs are members of an object. This one has a member with the name Value.
var roslyn = CSharpScript.Create<int>( "var y = Value * 2; return y + 1;", globalsType: typeof( StrongBox<int> ) ).CreateDelegate();
var b = await roslyn( new StrongBox<int>( 20 ) ); // 41
```

---

## What only XS has

- **Your own syntax.** An [extension](extensions.html) adds a keyword, an operator or a literal to the parser.
- **Everything has a value.** `if`, `switch`, `try` and blocks can stand where a value can.
- **Scripts from trees.** `ToXS()` writes an [expression tree](expression-trees.html) as a script.
- **A debugger for the host.** It can [stop at a line](debugging.html), change a variable and follow calls.
- **An interrupt.** A host can [stop a script](running-scripts.html#interrupting-a-script) that runs too long.

The [grammar](language/grammar.html#8-constraints-the-grammar-does-not-express) has the exact rules of the language.
