---
layout: default
title: Tuples
parent: Language
nav_order: 24
---

# Tuples

A tuple holds two to seven values in one, which is useful for returning more than one value or
grouping related values. It works as in C#, and is a .NET `ValueTuple`.

## Usage

Write the values in parentheses, and read them through `Item1`, `Item2` and so on:

```xs
var person = ( "Ada", 36 );
person.Item2 += 1;
`{person.Item1} is {person.Item2}`; // "Ada is 37"
```

One value in parentheses is only a group: `( 5 )` is `5`.

A type is written the same way, wherever a type can stand:

```xs
( int, string ) first = ( 1, "a" );
var all = new List<( int, string )> { first, ( 2, "b" ) };
all[1].Item2; // "b"
```

Each value converts to the type it is given, as in `( long, object ) t = ( 1, "a" );`. `( int, int )?`
is a tuple that can be `null`.

## Taking a tuple apart

`var ( a, b )` declares a variable for each value:

```xs
var ( min, max ) = ( 1, 9 );
max - min; // 8
```

The places can also be typed variables, variables you have, members or elements. `_` ignores a value:

```xs
int a = 1, b = 2;
( a, b ) = ( b, a );                              // swaps them
( long c, _ ) = ( 5, "unused" );
var ( d, ( e, f ) ) = ( 10, ( 20, 30 ) );
a * 100 + b * 10 + c + d + e + f; // 275
```

The right side is worked out in full before anything is assigned.

This works for a `System.Tuple`, and for any type with a `Deconstruct` method, such as the
`KeyValuePair` of a dictionary:

```xs
var ages = new Dictionary<string, int> { { "Ada", 36 }, { "Alan", 41 } };
var total = 0;
foreach ( var ( name, age ) in ages ) {
    total += age;
}
total; // 77
```

A tuple that can be `null` has to be read first, as in `var ( a, b ) = t.Value;`.

## Comparing

`==` and `!=` compare value by value:

```xs
( 1, "a" ) == ( 1L, "a" ); // true
```

There is no `<` or `>`. `CompareTo` gives an order.
