---
layout: default
title: Loop
parent: Language
nav_order: 11
---

# Loop

The `loop` construct is used to create an infinite loop that can be terminated using a `break` statement.

## Usage

```
var x = 0;
loop {
    x++;
    if (x == 42) {
        break;
    }
}
print(x);
```

## Do

`do` runs its body, then repeats while the condition holds. `continue` goes to the condition.

```
var x = 0;
do {
    x++;
} while (x < 42);
```
