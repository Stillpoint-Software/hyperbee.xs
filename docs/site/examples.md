---
layout: default
title: Examples
nav_order: 2
---

# Examples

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
