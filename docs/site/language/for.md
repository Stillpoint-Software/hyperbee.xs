---
layout: default
title: For
parent: Language
nav_order: 18
description: "Loop with for in XS, with several variables, break and continue, and lambdas that use the loop variable."
---

# For Loop

`for` repeats a block with a variable, a condition and a step. .NET's expression trees have no `for`, so XS makes an expression that reduces to an `Expression.Loop`.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
var sum = 0;
for ( var i = 0; i < 5; i++ ) {
    sum += i;
}
sum; // 10
```

The last part can hold several expressions. `break` leaves the loop, and `continue` goes on with the next pass.

```xs
var text = "";
for ( int i = 0, j = 10; i < j; i++, j-- ) {
    if ( i == 1 ) continue;
    if ( i == 4 ) break;
    text += $"{i}-{j} ";
}
text; // "0-10 2-8 3-7 "
```

Any of the three parts can be left out. Without a condition, the loop repeats until something leaves it:

```xs
var i = 0;
for ( ; ; ) {
    i++;
    if ( i == 42 ) break;
}
i; // 42
```

## Lambdas in the loop

All passes of a `for` loop share its variable. A lambda that uses the variable sees the value it has when the lambda runs. Give the lambda a variable of the body to keep the value of a pass:

```xs
var shared = new List<Func<int>>();
var kept = new List<Func<int>>();
for ( var i = 0; i < 3; i++ ) {
    var copy = i;
    shared.Add( () => i );
    kept.Add( () => copy );
}
shared[0]() * 10 + kept[0](); // 30
```

Each pass of a [`foreach`](foreach.html) loop has a variable of its own.
