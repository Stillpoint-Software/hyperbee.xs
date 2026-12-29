---
layout: default
title: Language
has_children: true
nav_order: 1
description: "The XS language: every feature, with the page that explains it and what it looks like."
---

# Language

XS follows C#, so most C# statements and expressions work as they are. These are the main rules:

- **A script is a list of statements**, and its value is that of the last one. It needs no class or method around it.
- **Everything has a value.** `if`, `switch`, `try` and blocks can stand where a value can, as in `var x = if ( a ) { 1; } else { 2; };`.
- **A script can't declare a class.** It uses .NET types, [tuples](tuples.md) and [anonymous objects](anonymous-objects.md).
- **Some features are extensions.** `for`, `foreach`, `while`, `using`, `async`, `await`, `yield` and backtick strings need the `Hyperbee.XS.Extensions` package.

For the exact syntax, including operator precedence and every keyword, see [Grammar](grammar.md).

## Values and types

| Page | What it covers |
|---|---|
| [Variables](variables.md) | `var x = 42;`, `int? y = null;`, `const int k = 5;` |
| [Type system](type-system.md) | built-in types, suffixes and conversions |
| [Literals and comments](literals.md) | `0xFF`, `1_000`, `12.50m`, `"""raw"""`, `@"C:\temp"` |
| [String interpolation](string-interpolation.md) | `$"{price:F2}"`, and backtick strings |
| [Tuples](tuples.md) | `( id: 1, name: "Ann" )`, `var ( a, b ) = t;`, `( a, b ) = ( b, a );` |
| [Lists](lists.md) | `[1, 2, .. more]`, `int[] a = [1, 2];` |
| [Anonymous objects](anonymous-objects.md) | `new { Id = 7 }`, `order with { Id = 8 }` |
| [Objects and arrays](objects-and-arrays.md) | `new Order { Lines = { line } }`, `new int[2, 3]` |
| [Generics](generics.md) | `new List<int>()`, `list.OfType<string>()` |

## Operators

| Page | What it covers |
|---|---|
| [Operators](operators.md) | arithmetic, `**`, `checked`, `unchecked`, `>>>`, `??`, `x!` and precedence |
| [Members and indexers](members-and-indexers.md) | `a?.b`, `a[^1]`, `a[1..3]` |
| [Casting](casting.md) | `(int) x`, `x as int`, `x as? int`, `x is int` |
| [Typeof, nameof, sizeof and default](type-operators.md) | `sizeof( int )`, `nameof( List<int> )`, `default` |

## Control flow

| Page | What it covers |
|---|---|
| [Blocks and scope](blocks-and-scope.md) | where a statement ends, `{ ... }` as a value, `return` |
| [Conditionals](conditionals.md) | `if`, also as a value, and `? :` |
| [Switch](switch.md) | `switch ( x ) { ... }` and `x switch { ... }` |
| [Pattern matching](pattern-matching.md) | `x is > 5 and < 10`, `{ Length: 3 }`, `( 0, var y )`, `[1, .. var rest]` |
| [For](for.md) | `for ( var i = 0; i < 5; i++ )` |
| [Foreach](foreach.md) | `foreach ( var ( key, value ) in ages )` |
| [While](while.md) | `while ( x < 5 )` |
| [Loop and do](loop.md) | `loop { ... }`, `do { ... } while ( x < 5 );` |
| [Goto](goto.md) | `goto done;` |
| [Try, catch and finally](try-catch-finally.md) | `catch ( FormatException ex ) when ( ... )` |
| [Using](using-statement.md) | `using var stream = ...;` |
| [Lock](lock.md) | `lock ( gate ) { ... }` |

## Functions

| Page | What it covers |
|---|---|
| [Lambdas](lambdas.md) | `x => x + 1`, `( ref int x ) => { x++; }`, lambdas for `IQueryable` |
| [Local functions](local-functions.md) | `int Add( int x, int y = 1 ) => x + y;` |
| [Method calls](method-calls.md) | `f( y: 2, x: 1 )`, `out var n`, `ref x` |
| [Async and await](async-await.md) | `async { await task; }` |
| [Yield](yield.md) | `enumerable { yield 1; }` |

## Directives and the host

| Page | What it covers |
|---|---|
| [Using directive](using-directive.md) | `using System.Text;` |
| [Package](package-directive.md) | `package Humanizer.Core;` |
| [Source](source-directive.md) | `source "https://...";` |
| [Inject](inject.md) | `inject<IService>` |
| [Config](config.md) | `config<int>::port.number` |

To pause a script while it runs, see [Debugging](../debugging.md). For code that runs but is probably a mistake, see [Warnings](../warnings.md).
