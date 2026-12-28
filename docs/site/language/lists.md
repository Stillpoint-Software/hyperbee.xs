---
layout: default
title: Lists
parent: Language
nav_order: 13
---

# Lists

Values in brackets make a list:

```xs
var primes = [2, 3, 5];
primes.Add( 7 );
primes.Sum(); // 17
```

## The type of a list

On its own, a list is a `List<T>` of the one type that all its values convert to. `[1, 2.5]` is a
`List<double>`, and `[1, null]` is a `List<int?>`. C# needs a type here, and XS does not.

Where another collection is asked for, the list becomes that one:

```xs
int[] numbers = [1, 2];
HashSet<string> words = ["a", "b", "a"];
long[][] table = [[1, 2], [3]];
IEnumerable<object> mixed = [1, "a", null];
numbers.Length + words.Count + table.Length; // 6
```

This works for a variable with a type, an assignment, an argument, a cast such as `(int[]) [1, 2]`,
and a value inside another list. The list can become:

- an array
- a `List<T>`, or an interface that it has, such as `IEnumerable<T>` or `IReadOnlyList<T>`
- a `Span<T>` or a `ReadOnlySpan<T>`
- an immutable collection such as `ImmutableArray<T>`, or another type that names the method that builds it
- any type with an empty constructor and an `Add` method that takes one value

A list that is empty, or that has values with no common type, needs a type: `List<int> x = [];`.

Two places don't give a list a type: `return []` in a lambda that is declared with `var`, and the end of a
script that gives its host an array. Use a cast there, such as `return (int[]) []`.

A script can hold a span, take a part of it and give it to a method. It can't read one item of it or loop
over it, and a lambda, a function or an `async` block can't use a span from around it. Copy the items with
`ToArray()` for that.

## Adding the items of another collection

`..` puts the items of a collection in the list:

```xs
var first = [1, 2];
int[] all = [0, .. first, 3];
all.Length; // 4
```

It can also add some items only when they are wanted: `[1, .. isLong ? [2, 3] : []]`.

## Testing a list

A pattern in brackets tests the number of items and each item. `..` stands for any number of items,
and can be used once:

```xs
var path = "users/42/orders".Split( '/' );
path switch {
    ["users"] => "all users",
    ["users", var id] => `user {id}`,
    ["users", var id, .., var last] => `{last} of user {id}`,
    _ => "unknown"
}; // "orders of user 42"
```

It works for a `string`, an array, and any type with a `Length` or a `Count` and items by number.

A pattern after `..` tests or names the items that it skips:

```xs
[1, 2, 3, 4] is [var first, .. var rest] ? rest.Count : 0; // 3
```

They come as the same kind of collection: an array gives an array, and a `string` gives a `string`. A
collection that can't be cut, such as an `IList<T>`, gives a `List<T>`.
