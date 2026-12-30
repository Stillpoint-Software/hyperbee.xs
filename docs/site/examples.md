---
layout: default
title: Examples
nav_order: 4
description: "Longer XS scripts that combine tuples, lists, patterns, LINQ, local functions, async blocks and exceptions."
---

# Examples

Each script on this page runs as it is, with the `Hyperbee.XS.Extensions` package. A comment shows its result.

## Control flow

This one uses `if` as a value, `switch`, `goto`, `try`, `loop` and a lambda:

```xs
var results = new List<int>( 5 );

// conditional
var c = 0;
if ( 1 + 1 == 2 ) {
    c = if ( true ) { 42; } else { 0; };
} else {
    c = 1;
}
results.Add( c );

// switch and goto
var s = 3;
switch ( s ) {
    case 1:
        s = 1;
        goto there;
    case 2:
        s = 2;
        goto there;
    default:
        s = 42;
        goto there;
}
there:
results.Add( s );

// try-catch-finally
var t = 1;
try {
    throw new ArgumentException();
} catch ( InvalidOperationException ) {
    t = 0;
} catch ( ArgumentException ) {
    t += 40;
} finally {
    t += 1;
}
results.Add( t );

// loop
var l = 0;
loop {
    l++;
    if ( l == 42 ) {
        break;
    }
}
results.Add( l );

// lambda
var calc = ( int a, int b ) => a * b;
results.Add( calc( 6, 7 ) );

results; // 42, 42, 42, 42, 42
```

## Order totals

This one uses tuples, lists, a local function and anonymous objects:

```xs
decimal Total( decimal price, int count = 1 ) => price * count;

var lines = [
    ( name: "pen", price: 2.5m, count: 4 ),
    ( name: "book", price: 20m, count: 1 ),
    ( name: "lamp", price: 35m, count: 2 )
];

var totals = lines
    .Select( line => new { line.name, Total = Total( line.price, count: line.count ) } )
    .OrderByDescending( x => x.Total )
    .ToList();

var ( top, rest ) = ( totals[0], totals[1..] );
`{top.name} is {top.Total}, then {rest.Count} more`; // "lamp is 70, then 2 more"
```

## Several tasks at once

This one waits for several tasks. Each pass of the `foreach` has its own `id`, so each lambda keeps the right one:

```xs
Task<int> Load( int id ) => async {
    await Task.Delay( 1 );
    id * 10;
};

var loads = new List<Func<Task<int>>>();
foreach ( var id in [1, 2, 3] ) {
    loads.Add( () => Load( id ) );
}

var results = await Task.WhenAll( loads.Select( load => load() ) );
results.Sum(); // 60
```

## A small command parser

This one takes a command apart with list patterns, and adds up what it finds:

```xs
int Run( string text ) => text.Split( ' ' ) switch {
    ["add", .. var numbers] => numbers.Sum( n => int.Parse( n ) ),
    ["double", var n] when int.TryParse( n, out var value ) => checked( value * 2 ),
    [] or [_] => 0,
    _ => throw new ArgumentException( "unknown command" )
};

Run( "add 1 2 3" ) + Run( "double 18" ); // 42
```

## Values of mixed types

This one uses patterns, `out var` and lambdas without types:

```xs
var inputs = new object[] { "12", 30, "towel", null };

var total = 0;
foreach ( var input in inputs ) {
    total += input switch {
        int number => number,
        string text when int.TryParse( text, out var parsed ) => parsed,
        _ => 0
    };
}

var words = inputs.OfType<string>().Where( x => x.Length > 2 ).ToList();
$"{total} and {words.Count} word"; // "42 and 1 word"
```
