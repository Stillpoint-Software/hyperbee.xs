---
layout: default
title: Language
has_children: true
nav_order: 1
description: "The XS language for expression trees: every feature, with the page that explains it and what it looks like."
---

# Language

XS is a language for writing expression trees. Each construct becomes an expression, and a script becomes one tree. These are the main rules:

- **A script is a list of statements**, and its value is that of the last one. It needs no class or method around it.
- **Everything is an expression.** `if`, `switch`, `try` and blocks can stand where a value can, as in `var x = if ( a ) { 1; } else { 2; };`.
- **A script can't declare a class.** It uses .NET types, [tuples](tuples.html) and [anonymous objects](anonymous-objects.html).
- **The language can grow.** .NET's expression trees have no `async`, `await`, `yield`, `for`, `foreach`, `while` or `using`. The `Hyperbee.XS.Extensions` package adds them, and backtick strings. You can add [your own](../extensions.html).

For the exact syntax, including operator precedence and every keyword, see [Grammar](grammar.html).

## Values and types

| Page | What it covers |
|---|---|
| [Variables](variables.html) | `var x = 42;`, `int? y = null;`, `const int k = 5;` |
| [Type system](type-system.html) | built-in types, suffixes and conversions |
| [Literals and comments](literals.html) | `0xFF`, `1_000`, `12.50m`, `"""raw"""`, `@"C:\temp"` |
| [String interpolation](string-interpolation.html) | `$"{price:F2}"`, and backtick strings |
| [Tuples](tuples.html) | `( id: 1, name: "Ann" )`, `var ( a, b ) = t;`, `( a, b ) = ( b, a );` |
| [Lists](lists.html) | `[1, 2, .. more]`, `int[] a = [1, 2];` |
| [Anonymous objects](anonymous-objects.html) | `new { Id = 7 }`, `order with { Id = 8 }` |
| [Objects and arrays](objects-and-arrays.html) | `new Order { Lines = { line } }`, `new int[2, 3]` |
| [Generics](generics.html) | `new List<int>()`, `list.OfType<string>()` |

## Operators

| Page | What it covers |
|---|---|
| [Operators](operators.html) | arithmetic, `**`, `checked`, `unchecked`, `>>>`, `??`, `x!` and precedence |
| [Members and indexers](members-and-indexers.html) | `a?.b`, `a[^1]`, `a[1..3]` |
| [Casting](casting.html) | `(int) x`, `x as int`, `x as? int`, `x is int` |
| [Typeof, nameof, sizeof and default](type-operators.html) | `sizeof( int )`, `nameof( List<int> )`, `default` |

## Control flow

| Page | What it covers |
|---|---|
| [Blocks and scope](blocks-and-scope.html) | where a statement ends, `{ ... }` as a value, `return` |
| [Conditionals](conditionals.html) | `if`, also as a value, and `? :` |
| [Switch](switch.html) | `switch ( x ) { ... }` and `x switch { ... }` |
| [Pattern matching](pattern-matching.html) | `x is > 5 and < 10`, `{ Length: 3 }`, `( 0, var y )`, `[1, .. var rest]` |
| [For](for.html) | `for ( var i = 0; i < 5; i++ )` |
| [Foreach](foreach.html) | `foreach ( var ( key, value ) in ages )` |
| [While](while.html) | `while ( x < 5 )` |
| [Loop and do](loop.html) | `loop { ... }`, `do { ... } while ( x < 5 );` |
| [Goto](goto.html) | `goto done;` |
| [Try, catch and finally](try-catch-finally.html) | `catch ( FormatException ex ) when ( ... )` |
| [Using](using-statement.html) | `using var stream = ...;` |
| [Lock](lock.html) | `lock ( gate ) { ... }` |

## Functions

| Page | What it covers |
|---|---|
| [Lambdas](lambdas.html) | `x => x + 1`, `( ref int x ) => { x++; }`, lambdas for `IQueryable` |
| [Local functions](local-functions.html) | `int Add( int x, int y = 1 ) => x + y;` |
| [Method calls](method-calls.html) | `f( y: 2, x: 1 )`, `out var n`, `ref x` |
| [Async and await](async-await.html) | `async { await task; }` |
| [Yield](yield.html) | `enumerable { yield 1; }` |

## Directives and the host

| Page | What it covers |
|---|---|
| [Using directive](using-directive.html) | `using System.Text;` |
| [Package](package-directive.html) | `package Humanizer.Core;` |
| [Source](source-directive.html) | `source "https://...";` |
| [Inject](inject.html) | `inject<IService>` |
| [Config](config.html) | `config<int>::port.number` |

To pause a script while it runs, see [Debugging](../debugging.html). For code that runs but is probably a mistake, see [Warnings](../warnings.html).
