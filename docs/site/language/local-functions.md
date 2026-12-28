---
layout: default
title: Local functions
parent: Language
nav_order: 15
---

# Local functions

A script can declare functions with a name. Write the type of the result, the name and the parameters:

```xs
int Twice( int x ) => x * 2;

string Describe( int x )
{
    if ( x > 9 ) return "big";
    return "small";
}

Describe( Twice( 5 ) ); // "big"
```

- A body after `=>` ends with a `;`. A body in braces needs none.
- `void` is for a function without a result.
- Every `return` converts its value to the type of the result, so a function that gives a `long` can `return 1;`.
- As in a script, the last statement of a block gives the value when no `return` is reached.
- A function that can end without a value is refused.

## Calling a function above its declaration

A function can be called above its declaration, but only below the [variables](#variables) that it uses. Two functions can call each other:

```xs
var result = Even( 10 );

bool Even( int n ) => n == 0 || Odd( n - 1 );
bool Odd( int n ) => n != 0 && Even( n - 1 );

result; // true
```

## Variables

A function sees the variables that are declared above it, and can change them:

```xs
var total = 0;

void Add( int x )
{
    total += x;
}

Add( 2 );
Add( 3 );
total; // 5
```

- **A variable that is declared below the function doesn't exist for it**, so declare the variable first.
- **A function can only be used below the variables that it uses**, because they have no value before that. This counts for the functions that it calls too, and for a use inside a lambda.

For example, this script is refused with "The function 'Next' is used above the variable 'start' that it needs.":

```text
var early = Next();
var start = 41;
int Next() => start + 1;
```

The same goes for the variable of a [`using` declaration](using-statement.md).

## Functions as values

A function can be given to a method or a variable that takes a delegate:

```xs
bool IsBig( int x ) => x > 1;

var numbers = new List<int> { 1, 2, 3 };
numbers.Where( IsBig ).Count(); // 2
```

The function is a variable that holds a delegate, such as a `Func<int, bool>`, and can't be assigned. `ToXS()` writes it that way.

## Functions in a case

A function can stand directly in a `case` of a `switch` statement. It belongs to that case, so the others don't see it.

## Limits

These are refused:

- type parameters, as in `T First<T>( List<T> list )`
- `ref`, `out`, `in` and `params` parameters
- default values for parameters
- two functions with the same name in one block
- `async` before the function. Return an [`async` block](async-await.md) instead:

```xs
Task<int> Load( int id ) => async {
    await Task.Delay( 1 );
    id * 2;
};

await Load( 21 ); // 42
```

A function that can be called from outside the script is not possible. Return a delegate instead.
