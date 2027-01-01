---
layout: default
title: Extensions
nav_order: 7
description: "Add your own keywords and expressions to XS with a parser extension, shown with a complete repeat loop."
---
# Extensions

An extension adds your own syntax to XS, such as a keyword, an operator or a literal. It is a class that implements `IParseExtension`: it reads the new syntax, and returns the expression that the script runs.

## Steps

1. Create a custom Expression.
2. Create a parser Extension that defines the syntax for the custom Expression.
3. Register the Extension with the parser.
4. Use the Extension in your scripts.

The samples on this page use the namespaces `System.Linq.Expressions`, `Hyperbee.XS`, `Hyperbee.XS.Core` and `Parlot.Fluent`, and `using static Parlot.Fluent.Parsers;` for `Between` and `Terms`.

## Example: a `repeat` loop

The `RepeatExpression` executes a block of code a specified number of times, similar to a `for` loop.

### 1. Create a Custom Expression

```csharp
public class RepeatExpression : Expression
{
    public override ExpressionType NodeType => ExpressionType.Extension;
    public override Type Type => typeof( void );
    public override bool CanReduce => true;

    public Expression Count { get; }
    public Expression Body { get; }

    public RepeatExpression( Expression count, Expression body )
    {
        Count = count;
        Body = body;
    }

    public override Expression Reduce()
    {
        var loopVariable = Expression.Parameter( typeof( int ), "i" );
        var breakLabel = Expression.Label();

        return Expression.Block(
            new[] { loopVariable },
            Expression.Assign( loopVariable, Expression.Constant( 0 ) ),
            Expression.Loop(
                Expression.IfThenElse(
                    Expression.LessThan( loopVariable, Count ),
                    Expression.Block( Body, Expression.PostIncrementAssign( loopVariable ) ),
                    Expression.Break( breakLabel )
                ),
                breakLabel
            )
        );
    }
}
```

`CanReduce` has to be `true`, or the compiler does not call `Reduce`.

An expression that waits or yields in an `async` or `enumerable` block has to say so, because it changes where `goto` and `break` can go. Its parser returns it with `ctx.WithWait( expression, WaitKind.Await )`, or with `WaitKind.Yield`.

An expression that always ends its block, as `break` does in an `enumerable` block, is returned with `ctx.WithExit( expression )`. A statement after it then gets a [warning](warnings.html), and a script with a `return` can end there. For a loop, `ctx.WithExit( loop, condition, body, breakLabel )` does this only when the condition is the constant `true` and the body has no `break`. `ctx.AlwaysLeaves( expression )` says whether an expression, such as the body of a statement, always leaves.

An extension that is an operator, as `await` is, reads its operand with `binder.OperandParser`. `binder.ExpressionParser` also takes the operators after it. To write such an expression as XS text, use `writer.WriteOperand( expression )`, which adds the parentheses that it needs.

An extension that needs a value wraps its parser in `XsParsers.Value( expression )`. A call that returns nothing then gives a clear error with its place. When an extension refuses the value itself, `XsParsers.Located( parser )` gives the place where the value starts together with the value, so that the error can mark it. An extension that uses the type of a value calls `XsParsers.RequireType( value )` first. A lambda such as `x => x` then gives a clear error, because nothing gives `x` a type. An extension that declares a variable calls `ctx.AddDeclaration( name, variable )` right after it reads the name, so that an editor finds the declaration. An extension that reads the statements of a block itself passes them to `RestOfBlockExpression.Compose( ctx, statements )`, which gives the warnings and handles `using var`. When the block is a function of its own, as `async` is, `ctx.WithReturns( statements, create, valueType )` creates it. Each `return` in it then gets somewhere to go, and all of them one type.

#### Tuple Names

A script can give the values of a tuple names, as in `( id: 1, name: "a" )`. .NET doesn't keep them in the type, so an extension passes them on:

- `result.WithTupleNames( source )` gives an expression the names of the one it comes from. One of them can also be a collection or a task of the other, as with `await` and `foreach`.
- `XsParsers.DeclaredVariable( "in" )` reads a declaration such as `( int id, string name ) row` when `in` follows, and gives the variable. `XsParsers.TypedName` reads the same, but gives only the type and the name.
- `writer.WriteTypeOf( expression )` writes the type of an expression with its names, where `writer.WriteType( type )` leaves them out.
- `variable.HasTupleNamesOf( source )` says whether `var` would give a variable its names, so that a writer knows when to write the type.

### 2. Create a Parser Extension

An extension class includes logic to parse the `repeat` syntax and instantiate the custom `RepeatExpression`.

**Repeat Parser Extension:**

```csharp
public class RepeatParseExtension : IParseExtension
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "repeat";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (expression, statement) = binder;

        return Between(
            Terms.Char( '(' ),
            expression,
            Terms.Char( ')' )
        )
        .And( statement )
        .Then<Expression>( static parts =>
        {
            var (count, body) = parts;
            return new RepeatExpression( count, body );
        } );
    }
}
```

A block is a statement, so `statement` reads `{ ... }` with everything in it.

### 3. Register the Extension

```csharp
var config = new XsConfig { Extensions = [new RepeatParseExtension()] };
var parser = new XsParser( config );
```

### 4. Use the Extension

You can now use the `repeat` keyword in your scripts:

```xs
var x = 0;
repeat ( 5 ) {
    x++;
}
x; // 5
```
