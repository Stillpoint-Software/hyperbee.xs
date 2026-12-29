---
layout: default
title: Debugging
nav_order: 3
description: "Debug XS scripts from the host: breakpoints and the places for them, stepping by statement, changing variables, and following function calls."
---

# Debugging

This page is about debugging from your own application. To debug an `.xs` file in an editor, see [VS Code](vscode.html).

XS supports debug expressions (breakpoints), and statement debugging.

Debug expressions are used to set breakpoints directly into your scripts. They can be used to conditionally or unconditionally debug your code.
With `BreakMode.Statements`, the debugger is called for every statement in the script.

The line and column that the debugger receives are where the statement, or the `debug()` call, starts. Statements include `return`, `throw`, `break`, `continue`, and `goto`. A label is not a statement of its own.

A script that is parsed with a debugger asks it before every statement whether it stops there. It collects the variables only for a stop, so a statement without a stop uses no memory for the debugger. A script that is parsed without a debugger has no stop points, and no cost.

## Breakpoints

`debug` requires the `Hyperbee.XS.Extensions` package. The `xs` command line tool and the notebook kernel do not include it.

```xs
var x = 42;
debug( x == 42 ); // Conditional debug breakpoint
debug();          // Unconditional debug breakpoint
```

## Turn It On and Off

The script reads `BreakMode`, `Breakpoints` and `FunctionHandler` while it runs, so the host can change them at any time, also in the handler and also after the script is compiled.

| `BreakMode`  | The script stops at |
|--------------|---------------------|
| `None`       | nothing |
| `Call`       | `debug()`, which is the default |
| `Statements` | every statement, and at `debug()` also when `Breakpoints` limits the statements |

`Breakpoints` limits the stops to lines, or to columns of a line. `null` means no limit. To change the breakpoints while a script runs, set a new list. In `BreakMode.Statements` a script stops at a `debug()` that no breakpoint is on, and it stops there once, also when both count.

```csharp
var debugger = new XsDebugger { Handler = stop => Console.WriteLine( stop.SourceLine ) };

debugger.BreakMode = BreakMode.Statements;
debugger.Breakpoints = [new XsDebugger.Breakpoint( 3 )];
```

The condition of `debug( condition )` runs only where the script would stop.

### Decide at Each Statement

`StopCondition` is asked at each statement that has no breakpoint, in `BreakMode.Statements`. The script stops there when it returns `true`. It runs before the variables are collected, so a host can use it to step over code that runs long.

```csharp
debugger.Breakpoints = [];
debugger.StopCondition = frame => frame.Depth == 0; // steps through the script, and not into its functions
```

## Find Where a Script Can Stop

A breakpoint on a blank line, or on the second line of a statement, never stops the script. `Locations` gets each place where a parsed script can stop, so a host can move the breakpoint to the next one.

```csharp
var locations = new HashSet<DebugLocation>();
var debugger = new XsDebugger { Locations = locations };

parser.Parse( script, debugger );

var line = locations.Where( location => location.Line >= 3 ).Min( location => location.Line );
```

## Use the Variables

`Variables` has the values, and `VariableDefinitions` has the variables as the script declares them. A host can put those in a `ParseScope` to parse an expression that uses them, for example to show the value of `x + 1`.

## Change a Variable

`SetVariable` changes a variable while the script is stopped. The script goes on with the new value.

```csharp
var debugger = new XsDebugger
{
    Handler = stop =>
    {
        if ( stop.Variables.ContainsKey( "x" ) )
            stop.SetVariable( "x", 42 );
    }
};
```

The value must have the type of the variable, so an `int` variable takes `42` and not `42L`. `SetVariable` throws an `ArgumentException` for another type, for a name that isn't there, and for a `const` or `using` variable. It throws an `InvalidOperationException` after the handler has returned.

A `Span<T>` and a `ReadOnlySpan<T>` can't be stored in an object, so `Variables` leaves them out.

## Follow the Calls

`FunctionHandler` is called when a function of the script starts and when it ends, also when it ends with an exception. It works in every `BreakMode`.

```csharp
var debugger = new XsDebugger
{
    FunctionHandler = call =>
        Console.WriteLine( $"{new string( ' ', call.Depth * 2 )}{call.Kind} {call.Name} (line {call.Line})" )
};
```

For this script, it writes:

```xs
var twice = ( int x ) => x * 2;
var next = ( int x ) => twice( x ) + 1;
next( 5 );
```

```
  Enter next (line 2)
    Enter twice (line 1)
    Exit twice (line 1)
  Exit next (line 2)
```

`Name` is the variable that the function was assigned to first, and `null` for a function without one, such as an argument. An `async` function ends when it returns its task, so what it does after an `await` comes after its `Exit`.

## Show the Call Stack

With `TrackCalls`, a stop has a `Frame`. It says which function the script is in, and `Caller` is the function that made the call, at the statement with the call. `Id` stays the same during one call.

```csharp
var debugger = new XsDebugger
{
    TrackCalls = true,
    BreakMode = BreakMode.Statements,
    Handler = stop =>
    {
        for ( var frame = stop.Frame; frame != null; frame = frame.Caller )
            Console.WriteLine( $"{frame.Name ?? "script"} (line {frame.Line})" );
    }
};
```

The frame follows async code, so it is right after an `await` too, and for tasks that run side by side. Each statement takes a little time and memory for it. `CurrentFrame` gives the frame while the script is not stopped.

A function without a block, such as `x => x + 1`, has no statement to stop at. Its line is where it starts. Code in an `enumerable` block runs in the frame of the code that reads it.

## Name the Script

A host that runs more than one script with a debugger can name each of them. The stop and the function call report the name, and a breakpoint can count for one script only.

```csharp
debugger.Breakpoints = [new XsDebugger.Breakpoint( 3 ) { ScriptName = "prices.xs" }];

var run = parser.Compile<Func<int>>( script, [], new XsCompileOptions
{
    Debugger = debugger,
    ScriptName = "prices.xs"
} );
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
