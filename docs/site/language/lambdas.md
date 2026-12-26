---
layout: default
title: Lambdas
parent: Language
nav_order: 12
---

# Lambdas

Lambdas are anonymous functions that can be used to create inline functions. They are useful for short, simple functions.

## Usage

```xs
var add = ( int x, int y ) => x + y;
var result = add( 42, 10 );
result; // 52
```

A lambda with several statements has a block for its body. `return` leaves the lambda, not the script. The statement still needs its `;` after the `}`.

```xs
var describe = ( int x ) => {
    if ( x > 9 ) return "big";
    "small";
};
describe( 42 ); // "big"
```

The types of the parameters can be left out where the lambda is given to a method, or to a variable that has a delegate type:

```xs
var numbers = new List<int> { 1, 2, 3 };
var big = numbers.Where( x => x > 1 ).Select( x => x * 10 );
Func<int, int> next = x => x + 1;
Func<int, int, int> sum = ( x, y ) => x + y;
```

The result takes the type that the delegate returns, so the two sides of a `? :` or the arms of a `switch` can differ:

```xs
Func<int, object> describe = x => x > 9 ? "big" : x;
describe( 5 ); // 5
```

In a body with a block, every `return` has to give the same type. Convert the value, as in `return ( object ) x;`. A body that can end without a value is refused when a `return` gives one.

`new Func<int, int>( x => x + 1 )` gives a lambda its type too.

`var f = x => x;` is refused, because nothing says what `x` is. Write `( int x ) => x`.

To give a function a name, and to call it above its declaration, use a [local function](local-functions.md).
