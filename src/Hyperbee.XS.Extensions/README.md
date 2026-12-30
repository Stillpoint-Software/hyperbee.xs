# Hyperbee.XS.Extensions: the standard extensions of XS

[XS](https://github.com/Stillpoint-Software/hyperbee.xs) is a scripting language for .NET expression trees. You write a script, and get a standard
expression tree (`System.Linq.Expressions`) that you can inspect, transform, compile to a delegate or save as an assembly.
This package adds what .NET's expression trees don't have: `async` and `await`, `yield`, `foreach`, `for`, `while`, `using` and more.

```
dotnet add package Hyperbee.XS
dotnet add package Hyperbee.XS.Extensions
```

```csharp
using Hyperbee.XS;
using Hyperbee.Xs.Extensions;

var config = new XsConfig { Extensions = [.. XsExtensions.Extensions()] };
var parser = new XsParser( config );

var run = parser.Compile<Func<int[], int>>(
    """
    var sum = 0;
    foreach ( var number in numbers ) {
        sum += number;
    }
    sum;
    """, "numbers" );

var sum = run( [1, 2, 3] ); // 6
```

## What it adds

| Syntax | Page |
| ------ | ---- |
| `async { ... }` and `await` | [Async-Await](https://stillpoint-software.github.io/hyperbee.xs/language/async-await.html) |
| `enumerable { ... }`, `yield` and its `break` | [Yield](https://stillpoint-software.github.io/hyperbee.xs/language/yield.html) |
| `for` | [For](https://stillpoint-software.github.io/hyperbee.xs/language/for.html) |
| `foreach` | [Foreach](https://stillpoint-software.github.io/hyperbee.xs/language/foreach.html) |
| `while` | [While](https://stillpoint-software.github.io/hyperbee.xs/language/while.html) |
| `using ( ... )` and `using var` | [Using](https://stillpoint-software.github.io/hyperbee.xs/language/using-statement.html) |
| Backtick strings | [String Interpolation](https://stillpoint-software.github.io/hyperbee.xs/language/string-interpolation.html) |
| `package`, for NuGet packages | [Package](https://stillpoint-software.github.io/hyperbee.xs/language/package-directive.html) |
| `inject`, for services from an `IServiceProvider` | [Inject](https://stillpoint-software.github.io/hyperbee.xs/language/inject.html) |
| `config`, for values from an `IConfiguration` | [Config](https://stillpoint-software.github.io/hyperbee.xs/language/config.html) |
| `debug();` | [Debugging](https://stillpoint-software.github.io/hyperbee.xs/debugging.html) |

`PackageSourceParseExtension`, for [`source`](https://stillpoint-software.github.io/hyperbee.xs/language/source-directive.html), is in the package but not in
`XsExtensions.Extensions()`. Update this package together with `Hyperbee.XS`.

To add syntax of your own, see [Extensions](https://stillpoint-software.github.io/hyperbee.xs/extensions.html).

## Target frameworks

`net11.0`, `net10.0` and `netstandard2.1`. A project on .NET 8 or 9 uses the `netstandard2.1` build, which has no `package` directive.

## Contributing

We welcome contributions! Please see our [Contributing Guide](https://github.com/Stillpoint-Software/.github/blob/main/.github/CONTRIBUTING.md)
for more details.
