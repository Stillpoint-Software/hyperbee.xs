---
layout: default
title: Lock
parent: Language
nav_order: 25
description: "Let one thread at a time run a statement or block in XS with lock."
---

# Lock

`lock` lets one thread at a time run a statement or a block. The others wait.

```xs
var gate = new object();
var count = 0;

lock ( gate ) {
    count++;
}
count; // 1
```

- **It takes any object**, but not a number or another struct. Use an object that only your script locks.
- **The lock is given back** however the block ends: at its end, by `return`, `break`, `continue` or `goto`, or by an exception.
- **A `System.Threading.Lock`** works too, on .NET 9 and later.
- **`await` and `yield` are refused inside it.** Another thread could go on after them, and it can't give the lock back.
- **It has a value**, like any block: `var next = lock ( gate ) { count + 1; };`.
