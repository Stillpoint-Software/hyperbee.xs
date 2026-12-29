---
layout: default
title: Warnings
nav_order: 9
description: "Warnings for XS code that runs but is probably a mistake, such as code that never runs, and how a host reads them."
---

# Warnings

A warning points at code that runs, but is probably a mistake. The script still runs, with the same result.

## Get the Warnings

Give `Warnings` a list. `Compile`, `ParseLambda` and `Parse` add to it, in the order of the script:

```csharp
var warnings = new List<XsWarning>();

var run = parser.Compile<Func<int>>( "var x = 1; x == 2; x;", [], new XsCompileOptions { Warnings = warnings } );

foreach ( var warning in warnings )
    Console.WriteLine( warning ); // (1 12) This statement does nothing, because its value isn't used.
```

Each warning has a `Message`, a `Line`, a `Column` and the `SourceLine`. Without a list, XS doesn't look for them.

The `xs` command line tool, its interactive session and the notebook kernels always show them.

## What Gives a Warning

### Code that never runs

The statement after a `return`, `break`, `continue`, `goto` or `throw` can't run. Neither can one after an `if` or a `switch` that always leaves, or after a loop that never ends by itself, such as `loop` or `while ( true )` without a `break`.

```xs
var total = 0;
return total;
total = 5; // This statement never runs, because the one before it always jumps away or throws.
```

Only the first such statement gets a warning. A statement with a label gets none, because a `goto` may jump to it.

### Statements that do nothing

```xs
var x = 1;
x == 2; // This statement does nothing, because its value isn't used.
x;
```

The last expression of a script, block or lambda is its result, so it gets no warning. Neither does a statement with a call, a `new`, an assignment or an `await` in it.

### Checks that always give the same answer

```xs
var x = 5;
var isText = x is string; // This check is always false, because no value of type 'int' matches it.
var isSmall = x is < 9 or >= 9; // This check is always true, because every value of type 'int' matches it.
var isMissing = x == null; // This check is always false, because a value of type 'int' is never null.
```

### A `default` that is never reached

```xs
var ready = true;
switch ( ready ) {
    case true: "go";
    case false: "wait";
    default: "never"; // This default never runs, because the cases before it take every value.
}
```

A `case` that never runs is a syntax error, and not a warning. See [Pattern Matching](language/pattern-matching.html).

### A name in a tuple that is ignored

Values go by their place, so a name that differs from the one in that place has no effect:

```xs
( int x, int y ) p = ( y: 1, x: 2 ); // The name 'y' is ignored, because this value is 'x' where the tuple goes. The values go by their place.
p.x; // 1
```

A name is also ignored where the value has none, as in `( int, int ) p = ( x: 1, y: 2 );`. The same goes for an argument of a call and for what a lambda returns:

```xs
int Area( ( int width, int height ) size ) => size.width * size.height;
Area( ( height: 2, width: 3 ) ); // The name 'height' is ignored, because this value is 'width' where the tuple goes. The values go by their place.
```

Only the first such name in a tuple gets a warning. See [Tuples](language/tuples.html#names).

### Dividing a variable by zero

```xs
var x = 5;
try {
    x / 0; // This always divides by zero.
} catch ( DivideByZeroException ) {
    0;
}
```

With a constant on both sides, as in `1 / 0`, it is a syntax error. A `float` or `double` can be divided by zero, so it gets neither.
