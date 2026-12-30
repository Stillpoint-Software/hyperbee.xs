---
layout: default
title: Loop and do
parent: Language
nav_order: 21
description: "Repeat with loop until break, or with do and while, in XS."
---

# Loop

`loop` repeats a block until something leaves it, such as `break`. It is the `Expression.Loop` of an expression tree. This page also covers `do`, which becomes one too.

## Usage

```xs
var x = 0;
loop {
    x++;
    if ( x == 42 ) {
        break;
    }
}
x; // 42
```

## Do

`do` runs its body, then repeats while the condition holds. `continue` goes to the condition.

```xs
var x = 0;
do {
    x++;
} while ( x < 42 );
```
