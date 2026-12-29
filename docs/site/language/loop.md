---
layout: default
title: Loop and do
parent: Language
nav_order: 21
description: "Repeat with loop until break, or with do and while, in XS."
---

# Loop

The `loop` construct is used to create an infinite loop that can be terminated using a `break` statement.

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
