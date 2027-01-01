---
layout: default
title: Running Scripts
nav_order: 1
description: "Compile an XS script to a .NET delegate: inputs, your own types, LINQ, syntax errors, interrupting a script, and choosing a compiler."
---

# Running Scripts

`Compile` turns a script into a delegate. The last expression in the script is the result.

```csharp
var config = new XsConfig { Extensions = [.. XsExtensions.Extensions()] };
var parser = new XsParser( config );

var run = parser.Compile<Func<int>>( "1 + 2;" );
var result = run(); // 3
```

A compiled script can be run many times. Its variables start fresh on each run.

## Types that a script can use

A script can use the types in the assemblies that the parser references. The core library, LINQ and `Console` are always there:

```csharp
var countBig = parser.Compile<Func<List<int>, int>>( "numbers.Where( n => n > 1 ).Count();", "numbers" );
var big = countBig( [1, 2, 3] ); // 2
```

Pass any others to `TypeResolver.Create`, which is in the `Hyperbee.XS.Core` namespace:

```csharp
var resolver = TypeResolver.Create( typeof( Order ).Assembly, typeof( Queryable ).Assembly );
var ownTypes = new XsParser( new XsConfig( resolver ) { Extensions = [.. XsExtensions.Extensions()] } );
```

- **An input needs no reference.** A script can use the members of the values that it gets. It needs the reference to name their type, as in `new Order()`.
- **The first assembly with a type wins.** When two have a type with the same name, the script gets the one from the assembly that was added first. The core library, LINQ and `Console` come before the others, and packages come last. A namespace says which one is meant, as in `new Shop.Order()` or `using Shop;`.
- **A script can load a NuGet package** with the [`package`](language/package-directive.html) directive.
- **XS is not a sandbox.** A script can use every type in these assemblies, so don't run scripts from people you don't trust.

`XsExtensions.Extensions()` adds `for`, `foreach`, `while`, `using`, `async`, `await`, `enumerable`, `yield`, backtick strings, `package`, `inject`, `config` and `debug`. Without the extensions, a script has the core language only.

## Inputs

Name each parameter of the delegate, in order, and the script reads them as variables:

```csharp
var total = parser.Compile<Func<Order, int, decimal>>(
    "order.Price * order.Quantity;", "order", "times" );

var amount = total( order, 1 );
```

A script can assign to an input, but the caller does not see the change.

## Scripts that wait

To run a script without blocking a thread, put it in an `async` block, and compile it to a delegate that returns a `Task<T>`:

```csharp
var load = parser.Compile<Func<int, Task<int>>>(
    """
    async {
        await Task.Delay( 10 );
        id * 2;
    }
    """, "id" );

var loaded = await load( 21 ); // 42
```

An `await` outside an `async` block blocks the thread until the task is done. See [Async and await](language/async-await.html).

## Mistakes in a script

`Parse` and `Compile` throw a `SyntaxException` when a script has a mistake. Its message shows the line with a mark under the place, and `Line`, `Column` and `Offset` hold the place:

```csharp
try
{
    parser.Compile<Func<int>>( "try { 1; } catch ( int x ) { 2; }" );
}
catch ( SyntaxException ex )
{
    Console.WriteLine( ex.Message );
    // 'int' is not an exception, so a catch can't take it.
    // (1 20)
    // try { 1; } catch ( int x ) { 2; }
    //                    ^
}
```

The place is where the mistake is. In `new List<Foo>()`, it is the `Foo`, and in `area( 2, 3, 4 )`, it is the `4` when `area` takes two values. When you can fix a mistake in two places, it is usually the first of them. In `int size = "a";`, it is the `int`.

The message has types as a script writes them, such as `int?` or `Dictionary<string, int>`. When a name comes close to one that exists, the message suggests it: `"abc".Lenght` gives "Did you mean 'Length'?". The words can change between versions, so read the place from the properties and not from the text.

When .NET refuses an expression, such as `"a" - 1`, `InnerException` holds its error.

## Probable mistakes

Code that runs but looks wrong gives a warning, when you ask for them with `XsCompileOptions.Warnings`. See [Warnings](warnings.html).

## Interrupting a script

A host can stop a script that runs too long. This is off by default. Turn it on when you compile, and give the delegate one `CancellationToken` parameter:

```csharp
var run = parser.Compile<Func<Order, CancellationToken, decimal>>(
    script, ["order", "cancel"], new XsCompileOptions { Interruptible = true } );

using var source = new CancellationTokenSource( TimeSpan.FromSeconds( 5 ) );
var amount = run( order, source.Token ); // throws OperationCanceledException after 5 seconds
```

The script checks the token on every pass of a loop, on entry to every function, and at every `goto` and `catch`. `finally` blocks still run, and a script cannot catch the interrupt and carry on.

- **Calls into other .NET code** are not interrupted. The script can pass the token on, for example `Task.Delay( 1000, cancel )`.
- **Cost:** each check takes about a nanosecond. Loops that do real work barely notice. A loop that does almost nothing can take twice as long.
- **Hostile scripts:** an interrupt stops a script that runs too long. It does not limit what a script can do or how much memory it uses.

An extension that repeats code of its own calls `context.WithInterruptCheck( body )` on the part it repeats.

## Using another compiler

`ParseLambda` takes the same arguments and returns the lambda expression, so you can inspect it or compile it yourself:

```csharp
var lambda = parser.ParseLambda<Func<int, int>>( "x + 1;", ["x"] );
var run = HyperbeeCompiler.Compile( lambda ); // Hyperbee.Expressions.Compiler
```

The `Hyperbee.XS` package brings `Hyperbee.Expressions.Compiler` with it.

.NET can also run the lambda in its interpreter, with `lambda.Compile( preferInterpretation: true )`. A script that runs once starts faster there. The interpreter passes a copy to a `ref` parameter, which breaks `Interlocked`, and it can miss an exception in a `catch` with a `when`. A method that changes a struct inside another one, as in `order.Price.Round()`, changes a copy. It also runs a lambda when a script uses a member of its delegate, such as `f.GetType()`, and runs only the last lambda of a combined delegate. So a script that uses one of these compiles itself when it first runs, also in the interpreter, and gives the right result. The interpreter can't run most scripts with a span, or with a `goto` into a loop.

In the tree, such a script is one expression that reduces to the rest. A visitor sees everything in it as usual.

## Where .NET can't compile code

Some apps can't compile code while they run, such as one that is published with Native AOT. `parser.Compile` then uses .NET's interpreter. `HyperbeeCompiler` throws a `PlatformNotSupportedException` there.

The limits below come from .NET's interpreter and from what .NET allows in such an app, not from XS. In an app that can compile, all of this works.

**`Interlocked` and `Volatile` are refused** with a syntax error. They have to change the variable itself, and the interpreter gives a method with a `ref` parameter only a copy. The change would come back after the call, so the changes of other threads would be lost. `LazyInitializer`, `ImmutableInterlocked` and the methods of `Thread` that take a `ref` are refused for the same reason. Three ways work there instead:

- **A class of the app** that holds the value. It is compiled with the app, so it can use `Interlocked`, and the script only gets the object:

  ```csharp
  public class Counter
  {
      private int _value;

      public int Increment() => Interlocked.Increment( ref _value );
      public int Value => Volatile.Read( ref _value );
  }
  ```

  The script calls `counter.Increment();`. It has to be a class, because a struct can be copied again.
- **`lock` in the script.** Put it around every read and every write of the shared value:

  ```xs
  var gate = new object();
  var total = 0;
  var tasks = Enumerable.Range( 0, 100 ).Select( i => Task.Run( () => { lock ( gate ) { total += i; } } ) );
  Task.WaitAll( tasks.ToArray() );
  total; // 4950
  ```

- **.NET's thread-safe collections**, such as `ConcurrentQueue<T>` and `ConcurrentDictionary<TKey, TValue>`.

**A method of your own with a `ref` parameter** gets a copy too. The script sees the change after the call. It doesn't see it while the method runs, or when the method throws an exception. Don't use `Interlocked` on that parameter in the method, because it would change the copy.

**These need a compiler**, and end with an error, mostly "Dynamic code generation is not supported on this platform.":

- `async` and `enumerable` blocks
- anonymous objects
- functions of the script with a `ref`, `out` or `in` parameter, and functions or lambdas with more than 16 parameters
- most scripts with a span, and a `goto` into a loop

## Cancelling a parse

`Parse` accepts a `CancellationToken`, and `XsCompileOptions.ParseCancellation` does the same for `Compile`. It also cancels a package download that the script asked for.
