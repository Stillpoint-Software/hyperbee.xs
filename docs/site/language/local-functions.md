---
layout: default
title: Local functions
parent: Language
nav_order: 15
description: "Declare named functions in XS, with ref, out and in parameters, default values, and recursion."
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

The same goes for the variable of a [`using` declaration](using-statement.html).

## Functions as values

A function can be given to a method or a variable that takes a delegate:

```xs
bool IsBig( int x ) => x > 1;

var numbers = new List<int> { 1, 2, 3 };
numbers.Where( IsBig ).Count(); // 2
```

The function is a variable that holds a delegate, such as a `Func<int, bool>`, and can't be assigned. `ToXS()` writes it that way.

## Parameters that give a value back

`ref`, `out` and `in` work as in C#, and are written in the call too:

```xs
bool TryHalf( int x, out int half )
{
    half = x / 2;
    return x % 2 == 0;
}

void Swap( ref int a, ref int b ) => ( a, b ) = ( b, a );

var isEven = TryHalf( 84, out var a );
var b = 1;
Swap( ref a, ref b );
b; // 42
```

- **`ref`** passes a variable that the function can change.
- **`out`** gives a value back. It has the default of its type until the function sets it.
- **`in`** passes a variable without a copy, and the function can't change it. The call doesn't need the word.

A lambda takes them too, as in `( ref int x ) => x++`. A lambda, a function or a block that runs later can't use such
a parameter of the function around it. Copy it to a variable first.

## Default values for parameters

A call can leave out a parameter that has a default value:

```xs
int Total( int price, int count = 1, int discount = 0 ) => price * count - discount;

Total( 40 );              // 40
Total( 20, 2 );           // 40
Total( 45, discount: 3 ); // 42
```

- **The value has to be a constant**, such as a number, a text, `null`, `default` or an enum value.
- **A function is read before the statements of its block.** So a `const` can be a default value only when a block around that one declares it.
- **Every parameter after it** needs a default value too. `ref`, `out` and `in` parameters can't have one.
- **Only a call by the function's name** can leave a parameter out. A delegate that holds the function needs every value, as in C#.

A lambda can't have default values.

## Functions in a case

A function can stand directly in a `case` of a `switch` statement. It belongs to that case, so the others don't see it.

```xs
var x = 20;
var result = 0;
switch ( x ) {
    case > 10:
        int Half( int n ) => n / 2;
        result = Half( x );
        break;
    default:
        break;
}
result; // 10
```

## Limits

These are refused:

- type parameters, as in `T First<T>( List<T> list )`
- `params` parameters
- two functions with the same name in one block
- `async` before the function. Return an [`async` block](async-await.html) instead:

```xs
Task<int> Load( int id ) => async {
    await Task.Delay( 1 );
    id * 2;
};

await Load( 21 ); // 42
```

A function that can be called from outside the script is not possible. Return a delegate instead.
