# Hyperbee.XS.Interactive: XS in Polyglot Notebooks

[XS](https://github.com/Stillpoint-Software/hyperbee.xs) is a scripting language for .NET expression trees. You write a script, and get a standard
expression tree (`System.Linq.Expressions`) that you can inspect, transform, compile to a delegate or save as an assembly.
This package runs XS cells in [Polyglot Notebooks](https://code.visualstudio.com/docs/languages/polyglot) and other .NET Interactive hosts.

Install it in a C# cell:

```
#r "nuget:Hyperbee.XS"
#r "nuget:Hyperbee.XS.Extensions"
#r "nuget:Hyperbee.XS.Interactive"
```

Then write XS in a cell of its own:

```
#!xs

var primes = [2, 3, 5];
display( primes.Sum() );
```

- `#!xs-show` shows the expression tree of a cell, and doesn't run it.
- `#!share` shares variables between C# and XS cells.
- `package Some.Package;` loads a NuGet package.

See the [documentation](https://stillpoint-software.github.io/hyperbee.xs/interactive.html) and the [language reference](https://stillpoint-software.github.io/hyperbee.xs/language/language.html).

## Target frameworks

`net11.0` and `net10.0`.

## Credits

- [.NET Interactive](https://github.com/dotnet/interactive) for creating easy to use polyglot notebooks. :heart:

## Contributing

We welcome contributions! Please see our [Contributing Guide](https://github.com/Stillpoint-Software/.github/blob/main/.github/CONTRIBUTING.md)
for more details.
