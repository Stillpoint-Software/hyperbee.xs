---
layout: default
title: Lambdas
parent: Language
nav_order: 26
description: "Write lambdas in XS: parameter types, return types, ref parameters, and lambdas that become expression trees for IQueryable."
---

# Lambdas

A lambda is a function without a name, such as `( int x ) => x + 1`. A script can keep one in a variable, or give it to a method such as `Where`.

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

The same goes for each `return` in a body with a block:

```xs
Func<int, object> describe = x => {
    if ( x > 9 ) return "big";
    return x;
};
describe( 5 ); // 5
```

Without a delegate, the lambda returns the one type among its values that all the others convert to, as in C#. The value at the end of the body counts too:

```xs
var half = ( int x ) => {
    if ( x == 0 ) return 0; // becomes 0.0
    return x / 2.0;
};
half( 5 ); // 2.5
```

- **When there is no such type, the lambda is refused**, as with `1` and `"a"`. Convert a value, as in `return ( object ) x;`, or give the lambda a delegate type.
- **A `null` has no type of its own.** It goes with a `string`, but not with an `int`. Write `return ( int? ) x;` for that.
- **A body that can end without a value is refused** when a `return` gives one.

`new Func<int, int>( x => x + 1 )` gives a lambda its type too.

`var f = x => x;` is refused, because nothing says what `x` is. Write `( int x ) => x`.

A parameter can be `ref`, `out` or `in`. The call says so too, except for `in`:

```xs
var addOne = ( ref int x ) => { x++; };
var count = 41;
addOne( ref count );
count; // 42
```

To give a function a name, and to call it above its declaration, use a [local function](local-functions.html).

## Lambdas that are read and not run

A lambda can go to an `Expression<Func<...>>`. The method that gets it can read what the lambda says, as
`IQueryable` does to make a database query of it:

```csharp
var config = new XsConfig( TypeResolver.Create( typeof( Queryable ).Assembly ) );
var parser = new XsParser( config );

var find = parser.Compile<Func<IQueryable<string>, IQueryable<string>>>(
    "names.Where( name => name.Length > 3 ).OrderBy( name => name );", "names" );

var query = find( new[] { "Marvin", "Ada", "Ford" }.AsQueryable() );
var names = query.ToList(); // "Ford", "Marvin"
```

`query` is still an `IQueryable` here. Nothing runs until the host reads its items.

- **An `IQueryable` stays one.** `Where` on it is the one of `Queryable`, so the source gets the whole query.
- **The host has to reference `System.Linq.Queryable`.** Without it, a script only has the methods that read the items
  into memory first.
- **A method that takes both** a `Func` and an `Expression` of it gets the `Func`.
