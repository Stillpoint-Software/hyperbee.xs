---
layout: default
title: Expression Trees
nav_order: 4.5
description: "Turn an XS script into a .NET expression tree, and a tree into XS or C# text with ToXS() and ToExpressionString()."
---

# Expression Trees

Every XS script becomes a standard .NET expression tree. You can compile the tree, inspect it, put it in a larger one, or write it as text.

## From a script to a tree

`Parse` gives the tree of a script. `ParseLambda` gives a lambda with inputs, which you can compile yourself:

```csharp
var parser = new XsParser( new XsConfig { Extensions = [.. XsExtensions.Extensions()] } );

var body = parser.Parse( "1 + 2 * 3;" );                                 // Expression
var lambda = parser.ParseLambda<Func<int, int>>( "x + 1;", ["x"] );      // Expression<Func<int, int>>

var next = lambda.Compile();
var result = next( 41 ); // 42
```

A tree from `Parse` can be a part of one that you build:

```csharp
var doubled = Expression.Multiply( parser.Parse( "20 + 1;" ), Expression.Constant( 2 ) );
var answer = Expression.Lambda<Func<int>>( doubled ).Compile()(); // 42
```

Loops, `async` blocks and other parts of the extensions are expressions of their own. They reduce to standard ones when the tree is compiled.

## Which compiler to use

| Compiler | Call |
|----------|------|
| .NET's own | `lambda.Compile()`, or `parser.Compile<...>( ... )` |
| [Hyperbee.Expressions.Compiler](https://github.com/Stillpoint-Software/hyperbee.expressions.compiler) | `HyperbeeCompiler.Compile( lambda )` |

XS doesn't bring Hyperbee.Expressions.Compiler with it, so a host that uses it adds the package. Keep it up to date. See [the defects of older versions](language/grammar.md#9-known-defects).

## From a tree to C#

`ToExpressionString()` writes the C# that builds a tree. It and `ToXS()` are extension methods in `Hyperbee.XS.Core.Writer`:

```csharp
using Hyperbee.XS.Core.Writer;

var expression = parser.Parse( "1 + 2 * 3;" );
var code = expression.ToExpressionString();
```

The result starts with the `using` directives that it needs, and then has:

```csharp
var expression = Expression.Add(
    Expression.Constant( 1 ),
    Expression.Multiply(
        Expression.Constant( 2 ),
        Expression.Constant( 3 )
    )
);
```

The output compiles, and builds an expression that gives the same result. These have no text form:

- a constant that is an object with no C# literal, such as an open stream
- a dynamic expression
- an [anonymous object](language/anonymous-objects.md), because C# can't name its type

## From a tree to XS

`ToXS()` writes a tree as a script. The tree can come from anywhere, not only from XS:

```csharp
Expression<Func<int, int>> source = x => x > 9 ? x * 2 : 0;
var script = source.ToXS();
```

The script does the same as the tree, but white space, variable names and blocks may differ from the script that you started with. `ToXS()` throws a `NotSupportedException` when it finds no text for a value.

## An assembly from a script

`xs compile` saves a script as a .NET assembly. See [Compile](cli/compile.md).
