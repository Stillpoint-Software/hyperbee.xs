# XS: a scripting language for .NET expression trees

Expression trees are powerful, and hard to write by hand. With XS you write a script, and get a standard expression tree that you can inspect, transform, compile to a delegate or save as an assembly. It supports `async` and `await`, you can extend the language with your own keywords and expressions, and it is a lightweight choice where Roslyn is too heavy.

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

A compiled script is an ordinary delegate. Compile it once, and call it as often as you like. `Parse` gives the [expression tree](#working-with-expression-trees) instead.

Targets `net11.0`, `net10.0` and `netstandard2.1`. A project on .NET 8 or 9 uses the `netstandard2.1` build. MIT licensed.

[Documentation](https://stillpoint-software.github.io/hyperbee.xs/) ·
[Language reference](https://stillpoint-software.github.io/hyperbee.xs/language/language.html) ·
[Examples](https://stillpoint-software.github.io/hyperbee.xs/examples.html)

## Why XS

- **Expression trees without the hand work.** A loop with an `if` takes nested calls such as `Expression.Loop`, `Expression.Condition` and `Expression.Label`. In XS you write the loop.
- **More than .NET's trees have.** `System.Linq.Expressions` has no `async`, `yield`, `foreach` or `using`. XS adds them as expressions that reduce to standard ones.
- **Your own language features.** An [extension](https://stillpoint-software.github.io/hyperbee.xs/extensions.html) adds a keyword, an operator or a literal, and decides which expression it becomes.
- **Lightweight.** XS compiles a small script in about a millisecond, and loads no assembly for it. In the same [measurement](https://stillpoint-software.github.io/hyperbee.xs/comparison.html), Roslyn scripting took about 140 ms and loaded one for each script.

## When to use it

**Use XS when:**

- You build expression trees, and would rather write them as code.
- You need `async`, `yield`, `foreach` or `using` in an expression tree.
- You want a language of your own for rules, formulas or another domain, with your own keywords.
- Your application runs logic that it gets at runtime, and Roslyn is too heavy for it.

**Use something else when:**

- **Scripts need all of C#, or declare classes.** Use Roslyn scripting (`Microsoft.CodeAnalysis.CSharp.Scripting`).
- **You only evaluate single expressions.** [DynamicExpresso](https://github.com/dynamicexpresso/DynamicExpresso) starts faster and is smaller.
- **You build LINQ queries from text.** `System.Linq.Dynamic.Core` is made for that.
- **You run code from people you don't trust.** XS is not a sandbox. A script can use every type in the assemblies that you reference.

## Compared with other libraries

|                                         | XS                      | Roslyn scripting 5.13.0 | DynamicExpresso 2.19.6 | Dynamic LINQ 1.8.2 |
| --------------------------------------- | ----------------------- | ----------------------- | ---------------------- | ------------------ |
| **Expressions and lambdas**             | Yes                     | Yes                     | Yes                    | Yes                |
| **Variables, loops, `try`**             | Yes                     | Yes                     | No                     | No                 |
| **Pattern matching, tuples, `await`**   | Yes                     | Yes                     | No                     | No                 |
| **Class declarations**                  | No                      | Yes                     | No                     | No                 |
| **Gives an expression tree**            | Yes                     | No                      | Yes                    | Yes                |
| **Compile a script with a loop**        | 0.9 ms                  | 140 ms                  | --                     | --                 |
| **Assemblies loaded for each script**   | None                    | One                     | None                   | None               |

Measured on 2026-12-28 on .NET 10. The [comparison page](https://stillpoint-software.github.io/hyperbee.xs/comparison.html) has the scripts, the first-run
times and the method.

## Working with expression trees

`Parse` gives the expression tree of a script. `ToXS()` and `ToExpressionString()` turn a tree back into text:

```csharp
using Hyperbee.XS.Core.Writer;

var expression = parser.Parse( "1 + 2 * 3;" );

var script = expression.ToXS();             // 1 + 2 * 3;
var code = expression.ToExpressionString(); // C# that builds the tree with Expression.Add( ... )
```

`Compile` uses .NET's own expression compiler. To use the faster
[Hyperbee.Expressions.Compiler](https://github.com/Stillpoint-Software/hyperbee.expressions.compiler),
which comes with `Hyperbee.XS`, compile the lambda instead:

```csharp
using Hyperbee.Expressions.Compiler;

var lambda = parser.ParseLambda<Func<int, int>>( "x + 1;", ["x"] );
var next = HyperbeeCompiler.Compile( lambda );
```

See [Expression trees](https://stillpoint-software.github.io/hyperbee.xs/expression-trees.html).

## The language

In XS everything is an expression, as in the trees that it makes. So `if`, `switch`, `try` and blocks have a value. The syntax is familiar to .NET developers.

```xs
// tuples, with names, and taking them apart
var person = ( name: "Ada", age: 36 );
var ( name, age ) = person;

// lists, and parts of them
var primes = [2, 3, 5];
int[] more = [.. primes, 7];
var tail = more[^2..];

// functions with default values, and arguments with a name
int Total( int price, int count = 1 ) => price * count;
var total = Total( count: 2, price: 21 );

// patterns
var kind = more switch {
    [] => "empty",
    [2, .., var last] when last > 5 => $"up to {last}",
    _ => "other"
};

// anonymous objects and LINQ
var odd = primes
    .Select( x => new { Value = x, IsOdd = x % 2 == 1 } )
    .Where( x => x.IsOdd )
    .Count();

// if is an expression
var size = if ( total > 40 ) { "big"; } else { "small"; };

`{name}: {kind}, {odd} odd, {size}`; // "Ada: up to 7, 2 odd, big"
```

- **Control flow:** `if`, `switch`, `for`, `foreach`, `while`, `do`, `loop`, `goto`, `try`, `using`, `lock`.
- **Functions:** lambdas, and local functions with `ref`, `out` and `in` parameters and default values.
- **Values:** tuples, lists, anonymous objects, ranges, and initializers.
- **Patterns:** in `is`, `case` and `switch` expressions, for types, numbers, members, tuples and lists.
- **Async and iterators:** `async { ... }` blocks with `await`, and `enumerable { ... }` blocks with `yield`.
- **XS only:** `**` for powers, `as?`, `loop`, backtick strings, and `package` to load a NuGet package from a script.

The [language reference](https://stillpoint-software.github.io/hyperbee.xs/language/language.html) has a page for each feature. The
[grammar](https://stillpoint-software.github.io/hyperbee.xs/language/grammar.html) has the exact syntax.

## Using your own types

Pass the assemblies that scripts can use to `TypeResolver.Create`. The core library, LINQ and `Console` are always there:

```csharp
using Hyperbee.XS.Core; // TypeResolver

var ownTypes = new XsConfig( TypeResolver.Create( typeof( System.Net.Http.HttpClient ).Assembly ) )
{
    Extensions = [.. XsExtensions.Extensions()]
};
```

See [Running scripts](https://stillpoint-software.github.io/hyperbee.xs/running-scripts.html) for inputs, errors, and stopping a script that runs too long.

## Debugging and warnings

- **[Debugger](https://stillpoint-software.github.io/hyperbee.xs/debugging.html):** stop at `debug();`, at a line or at every statement, read and change variables, and follow calls.
- **[VS Code extension](https://stillpoint-software.github.io/hyperbee.xs/vscode.html):** write and debug `.xs` files, with errors as you type, completion, breakpoints and watches.
- **[Warnings](https://stillpoint-software.github.io/hyperbee.xs/warnings.html):** find code that runs but is probably a mistake.
- **Syntax errors** show the line, mark the place, and suggest a name that comes close.

## Packages

| Package | Use |
| ------- | --- |
| [`Hyperbee.XS`](https://www.nuget.org/packages/Hyperbee.XS) | The parser and the core language |
| [`Hyperbee.XS.Extensions`](https://www.nuget.org/packages/Hyperbee.XS.Extensions) | `for`, `foreach`, `while`, `using`, `async`, `await`, `yield`, backtick strings, `package`, `inject`, `config`, `debug` |
| [`Hyperbee.XS.Cli`](https://www.nuget.org/packages/Hyperbee.XS.Cli) | The `xs` tool: run a script, compile it to an assembly, or use the prompt |
| [`Hyperbee.XS.Interactive`](https://www.nuget.org/packages/Hyperbee.XS.Interactive) | XS cells in Polyglot Notebooks |
| [`Hyperbee.XS.Extensions.Lab`](https://www.nuget.org/packages/Hyperbee.XS.Extensions.Lab) | Sample extensions: `fetch`, `json` and `regex` |

## Documentation

- [Running scripts](https://stillpoint-software.github.io/hyperbee.xs/running-scripts.html)
- [Language reference](https://stillpoint-software.github.io/hyperbee.xs/language/language.html) and [grammar](https://stillpoint-software.github.io/hyperbee.xs/language/grammar.html)
- [Comparison with Roslyn scripting and others](https://stillpoint-software.github.io/hyperbee.xs/comparison.html)
- [Writing an extension](https://stillpoint-software.github.io/hyperbee.xs/extensions.html)
- [Command line tool](https://stillpoint-software.github.io/hyperbee.xs/cli/cli.html)
- [`llms.txt`](https://stillpoint-software.github.io/hyperbee.xs/llms.txt), an index of these pages for AI tools

Tests run every XS and C# sample in this README and on the documentation site.

## Credits

- [Parlot](https://github.com/sebastienros/parlot) for the fast .NET parser combinator. :heart:
- [Starlight](https://starlight.astro.build/) for the documentation theme.

## Contributing

We welcome contributions! Please see our [Contributing Guide](https://github.com/Stillpoint-Software/.github/blob/main/.github/CONTRIBUTING.md)
for more details. Building this repository requires the .NET 11 SDK.

## License

Licensed under the [MIT License](https://github.com/Stillpoint-Software/hyperbee.xs/blob/main/LICENSE).
