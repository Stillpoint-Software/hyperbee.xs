---
layout: default
title: Goto
parent: Language
nav_order: 9
---

# Goto and Labels

A label is a name with a `:`, and marks the statement after it. `goto` continues there. It can jump forward or backward.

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
