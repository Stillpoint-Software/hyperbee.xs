# Hyperbee.XS.Cli: the xs command line tool

[XS](https://github.com/Stillpoint-Software/hyperbee.xs) is a scripting language for .NET expression trees. You write a script, and get a standard
expression tree (`System.Linq.Expressions`) that you can inspect, transform, compile to a delegate or save as an assembly.
The `xs` tool runs scripts, compiles them to assemblies, and has an interactive prompt.

```
dotnet tool install -g Hyperbee.XS.Cli
```

It needs .NET 10 or later.

## Run a script

```
xs run script "2 ** 5 + 10;"
Result: 42
```

Or run a file:

```
xs run file ./script.xs
```

`-s` shows the C# that builds the expression tree, and doesn't run the script:

```
xs run script "if ( true ) 1 + 1; else 0;" -s
Result:
using System;
using System.Collections.Generic;
using System.Linq.Expressions;

var expression = Expression.Condition(
  Expression.Constant(true),
  Expression.Add(
    Expression.Constant(1),
    Expression.Constant(1)
  ),
  Expression.Constant(0),
  typeof(Int32)
);
```

## Compile a file to an assembly

```
xs compile ./script.xs -o "output.dll"
```

## Use the prompt

`run` runs what you typed, `print` shows the variables, and `exit` leaves. Later commands can use the variables of earlier ones.

```
xs repl
> var x = 2;
> var y = 5;
> x + y;
> run
Result:
7
```

`run`, `compile` and `repl` take `-r` for references, `-p` for NuGet packages and `-e` for extensions. See the
[documentation](https://stillpoint-software.github.io/hyperbee.xs/cli/cli.html) and the [language reference](https://stillpoint-software.github.io/hyperbee.xs/language/language.html).

## Credits

- [Spectre.Console](https://spectreconsole.net/) for the beautiful console and command line tools. :heart:

## Contributing

We welcome contributions! Please see our [Contributing Guide](https://github.com/Stillpoint-Software/.github/blob/main/.github/CONTRIBUTING.md)
for more details.
