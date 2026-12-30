---
layout: default
title: Foreach
parent: Language
nav_order: 19
description: "Loop over collections with foreach in XS, take tuples apart, and keep the item of each pass in a lambda."
---

# Foreach Loop

`foreach` runs a block for each item of a collection. .NET's expression trees have no `foreach`, so XS makes an expression that reduces to an `Expression.Loop`, and disposes of the enumerator.

This construct requires the `Hyperbee.XS.Extensions` package.

## Usage

```xs
var list = new List<int> { 1, 2, 3 };
var sum = 0;
foreach ( var item in list ) {
    sum += item;
}
sum; // 6
```

The collection can be an array, a string, a [span](lists.html#spans), or anything that implements `IEnumerable`. The loop variable has the type of the items. It is `object` when the collection does not say what its items are, as with `ArrayList`, or implements more than one `IEnumerable<T>`.

A type of its own converts each item, as a cast does:

```xs
var total = 0L;
foreach ( long number in new List<int> { 1, 2, 3 } ) {
    total += number;
}
total; // 6
```

The loop variable can be assigned. That changes only the variable, for the rest of that pass. The collection stays the same:

```xs
var numbers = new int[] { 1, 2, 3 };
var sum = 0;
foreach ( var number in numbers ) {
    number = number * 10;
    sum += number;
}
sum + numbers[0]; // 61
```

A tuple, or an item of a dictionary, can be [taken apart](tuples.html) into variables of its own:

```xs
var ages = new Dictionary<string, int> { { "Ada", 36 }, { "Alan", 41 } };
var text = "";
foreach ( var ( name, age ) in ages ) {
    text += `{name}: {age} `;
}
text; // "Ada: 36 Alan: 41 "
```

Each pass has a loop variable of its own. A lambda that uses it keeps the item of its pass:

```xs
var actions = new List<Func<int>>();
foreach ( var number in new[] { 1, 2, 3 } ) {
    actions.Add( () => number );
}
actions[0]() * 100 + actions[1]() * 10 + actions[2](); // 123
```

All passes of a [`for`](for.html#lambdas-in-the-loop) loop share one variable instead.

To change an array or a list, use its index in a [`for`](for.html) loop.
