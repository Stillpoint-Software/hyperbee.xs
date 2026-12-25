---
layout: default
title: Debugging
nav_order: 3
---

# Debugging

XS supports debug expressions (breakpoints), and statement debugging.

Debug expressions are used to set breakpoints directly into your scripts. They can be used to conditionally or unconditionally debug your code.
You can also enable statement debugging in the XS configuration to enable statement debugging. In this case, the debugger will be called for every statement in the script.

The line and column that the debugger receives are where the statement, or the `debug()` call, starts. Statements include `return`, `throw`, `break`, `continue`, and `goto`. A label is not a statement of its own.

A script asks the debugger before every statement whether it stops there. It collects the variables only for a stop, so a statement without a stop uses no memory for the debugger.

## Breakpoints

`debug` requires the `Hyperbee.XS.Extensions` package. The `xs` command line tool and the notebook kernel do not include it.

```xs
var x = 42;
debug( x == 42 ); // Conditional debug breakpoint
debug();          // Unconditional debug breakpoint
```

## Example Usage 1

This example sets up the debugger to break on every `debug()` call in the script. In both examples, `parser` is an `XsParser` with the extensions, and `script` is the text of the script.

### Debug Breakpoint Calls
```xs
var x = 42;
debug( x == 42 ); // Conditional debug breakpoint
debug();          // Unconditional debug breakpoint
x;
```

### `XsDebugger` Setup

```csharp
var debugger = new XsDebugger()
{
    BreakMode = BreakMode.Call,  // DEBUG ON `debug()` CALLS
    Handler = x =>
    {
        Console.WriteLine( $"Debugging at Line: {x.Line}, Column: {x.Column} - {x.SourceLine}" );

        foreach ( var kvp in x.Variables )
        {
            Console.WriteLine( $"Variable {kvp.Key} = {kvp.Value}" );
        }
    }
};

var expression = parser.Parse( script, debugger );

var lambda = Expression.Lambda<Func<int>>( expression );
var compiled = lambda.Compile();
var result = compiled();
```

## Example Usage 2

This example sets up the debugger to break on every statement in the script.

### Debug Statement Stepping
```xs
var results = new List<int>( 5 );

var c = 0;
if ( 1 + 1 == 2 ) {
    c = if ( true ) {
        42;
    } else {
        0;
    };
} else {
    c = 1;
}
results.Add( c );

results;
```

### `XsDebugger` Setup

```csharp
var debugger = new XsDebugger()
{
    BreakMode = BreakMode.Statements, // DEBUG STATEMENTS
    Handler = x =>
    {
        Console.WriteLine( $"Debugging at Line: {x.Line}, Column: {x.Column} - {x.SourceLine}" );

        foreach ( var kvp in x.Variables )
        {
            Console.WriteLine( $"Variable {kvp.Key} = {kvp.Value}" );
        }
    }
};

var expression = parser.Parse( script, debugger );

var lambda = Expression.Lambda<Func<List<int>>>( expression );
var compiled = lambda.Compile();
var result = compiled();
```
