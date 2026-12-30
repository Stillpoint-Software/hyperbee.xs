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

Expression trees let your application build code while it runs. The trouble is writing them. Microsoft's own [documentation](https://learn.microsoft.com/en-us/dotnet/csharp/advanced-topics/expression-trees/expression-trees-building) says that "the more complicated expression tree that you want to build, the more difficult the code is to manage and to read." A loop, a `switch` or a `try` soon becomes a page of nested factory calls.

XS takes that work away. You write the logic as a script, and XS builds the tree for you. It's a standard expression tree, so it runs as fast as one you build by hand, and you can still inspect it, change it or combine it with your own before you compile it.

XS also goes further than .NET's expression trees do. They have no `async` and `await`, `yield`, `foreach` or `using`. XS gives you all of them.

And when you need something that XS doesn't have, you can add it. `foreach`, `async` and `using` are themselves [extensions](https://stillpoint-software.github.io/hyperbee.xs/extensions.html), built with the same interface that you use to add your own keywords and expressions.

## When to use it

XS is a great fit when you want to:

- Generate expression trees without writing them by hand.
- Let your application run logic that arrives at runtime, such as business rules, formulas or workflows.
- Give your users a small language of their own, with keywords that match your domain.
- Use `async`, loops and exception handling in dynamic code, without bringing in a full compiler.

## XS and Roslyn

Roslyn is a full C# compiler. If you need to compile or analyze whole C# programs, it's the right tool. If you only need to run some logic at runtime, it's a lot to carry. Your application has to load the compiler, wait for it to warm up, and keep it in memory. Roslyn scripting also loads a new assembly for every script, and those assemblies stay in memory until your application exits.

XS is much lighter. It parses a script straight into an expression tree, and compiles the tree to a delegate. There's no C# compiler to start and no assembly for each script, and .NET can free a script's memory when you're done with it.

You also get things that Roslyn scripting doesn't offer. You can examine and change the expression tree of a script before it runs, and you can add your own syntax to the language.

See the [comparison page](https://stillpoint-software.github.io/hyperbee.xs/comparison.html) for more, including DynamicExpresso and Dynamic LINQ.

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

## VS Code

You can write and debug `.xs` files in VS Code. The extension completes your code and shows errors as you type. You can set breakpoints, also with a condition or a log message, step through a script, and watch any expression. See [XS in VS Code](https://stillpoint-software.github.io/hyperbee.xs/vscode.html) to install it and debug your first script.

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
