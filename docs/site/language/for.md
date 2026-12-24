---
layout: default
title: For
parent: Language
nav_order: 6
---

# For Loop

The `for` loop is used to repeat a block of code a specific number of times.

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
