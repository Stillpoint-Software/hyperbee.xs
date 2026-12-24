---
layout: default
title: Lambdas
parent: Language
nav_order: 10
---

# Lambdas

Lambdas are anonymous functions that can be used to create inline functions. They are useful for short, simple functions.

## Usage

```
var add = (int x, int y) => x + y;
var result = add(42, 10);
result;
```

The types of the parameters can be left out where the lambda is given to a method, or to a variable that has a delegate type:

```
var numbers = new List<int> { 1, 2, 3 };
var big = numbers.Where( x => x > 1 ).Select( x => x * 10 );
Func<int, int> next = x => x + 1;
Func<int, int, int> sum = ( x, y ) => x + y;
```

`var f = x => x;` is refused, because nothing says what `x` is. Write `( int x ) => x`.
