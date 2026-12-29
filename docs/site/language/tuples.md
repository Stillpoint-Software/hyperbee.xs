---
layout: default
title: Tuples
parent: Language
nav_order: 28
description: "Group values in XS tuples, with names, take them apart, swap variables, and compare them."
---

# Tuples

A tuple holds two or more values in one, which is useful for returning more than one value or
grouping related values. It works as in C#, and is a .NET `ValueTuple`.

## Usage

Write the values in parentheses, and read them through `Item1`, `Item2` and so on:

```xs
var person = ( "Ada", 36 );
person.Item2 += 1;
`{person.Item1} is {person.Item2}`; // "Ada is 37"
```

A value that is a function can be called through its name, as in `t.Item1( 2 )`.

There is no limit to the number of values. .NET keeps the ones after the seventh in a tuple of their own,
called `Rest`, but a script doesn't need to know: `Item8` is the eighth value, and it can have a name.

```xs
var row = ( 1, 2, 3, 4, 5, 6, 7, last: 8 );
row.Item8 + row.last; // 16
```

A tuple can be changed where it is kept: in a variable, a field or an array. Anywhere else, such as
an item of a list, a change would be made to a copy and lost, so it is refused:

```xs
var points = new List<( int x, int y )> { ( 1, 2 ) };
var point = points[0];         // points[0].x = 5; is refused
point.x = 5;
points[0] = point;
points[0].x; // 5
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

## Names

A value can have a name, which reads better than `Item1`:

```xs
var person = ( name: "Ada", age: 36 );
person.age += 1;
`{person.name} is {person.age}`; // "Ada is 37"
```

A type can give the names too, and `Item1` still works:

```xs
var orders = new List<( int id, decimal total )> { ( 1, 20m ), ( 2, 35m ) };
orders.Where( order => order.total > 25 ).First().id; // 2
```

A variable or a member gives its own name to its value, so renaming a variable also renames the value:

```xs
var word = "abc";
var t = ( word, word.Length );
t.Length; // 3
```

Two values that would get the same name get none.

Names never change what a script does. Values go by their place, and the names of the place they go
to win. A name that is ignored in a declaration, an assignment, a cast, an argument or the result of a
lambda gives a [warning](../warnings.html):

```xs
( int x, int y ) p = ( y: 1, x: 2 );
p.x; // 1
```

Where two tuples meet, as in `a ? b : c`, the names that both of them have stay.

These can't be names: `ToString`, `Equals`, `GetHashCode`, `CompareTo`, `Deconstruct`, `Rest`, and an
`Item2` that is not in the second place.

### Where names are lost

.NET doesn't keep the names in the type of a tuple. XS works them out from the script, and from what the
compiler wrote about the members of a host type. Only `Item1` and `Item2` work after these:

- **A cast to `object`**, until the script casts it back to a type with names.
- **An input of `Compile<Func<( int id, int n ), int>>`.** A delegate type of the host's own keeps the names.
- **A class that is a collection of tuples**, such as `class Rows : List<( int id, int n )>`.
- **A value from an extension** that doesn't pass the names on. See [Extensions](../extensions.html#tuple-names).

They are also not in the result that a host gets, in printed text such as `(1, 2)`, in the variables that
the debugger shows, or in the C# that `ToExpressionString()` writes. `ToXS()` does write them.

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

## Testing the values

A pattern can test each value, and name it:

```xs
var result = ( ok: true, value: 42 );
result is ( true, var found ) ? found : 0; // 42
```

See [Pattern Matching](pattern-matching.html#tuples).

## Comparing

`==` and `!=` compare value by value:

```xs
( 1, "a" ) == ( 1L, "a" ); // true
```

There is no `<` or `>`. `CompareTo` gives an order.
