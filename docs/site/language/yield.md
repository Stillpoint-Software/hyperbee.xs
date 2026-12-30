---
layout: default
title: Yield
parent: Language
nav_order: 30
description: "Make a sequence in XS with an enumerable block and yield."
---

# Yield

An `enumerable { ... }` block makes a sequence. Each `yield` gives the next item, and `break` ends the sequence early. .NET's expression trees have no `yield`, so XS makes an expression that reduces to a state machine.

An `enumerable` block needs at least one `yield`, and a `yield` needs an `enumerable` block around it. The items take the type of the first one, and `return` can't be used in the block.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
var items = enumerable {
    yield 1;
    yield 2;
    break;
    yield 3;
};
items.Count(); // 2
```
