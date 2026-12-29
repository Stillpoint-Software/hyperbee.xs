---
layout: default
title: Goto
parent: Language
nav_order: 10
description: "Jump to a label with goto in XS, and where a jump can go."
---

# Goto and Labels

A label is a name with a `:`, and marks the statement after it. `goto` continues there. It can jump forward or backward, but not out of a lambda or an `async` block. It can't jump into a `try`, `using`, `foreach` or `enumerable` block, or out of a `finally`. It can't jump into a value either, as in `goto a; x = { a: 5; };`. A `goto` to a label that does not exist is a syntax error, and so is the same label twice.

## Usage

```xs
var x = 0;
again:
x++;
if ( x < 3 ) goto again;
x; // 3
```

`goto` can leave several loops at once, which `break` can't:

```xs
var count = 0;
loop {
    loop {
        count++;
        if ( count == 5 ) goto done;
    }
}
done:
count; // 5
```
