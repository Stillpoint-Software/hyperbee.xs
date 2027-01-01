---
layout: default
title: Lists
parent: Language
nav_order: 6
description: "Write lists in XS as [1, 2, 3], spread collections with .., convert to arrays, sets and spans, and match list patterns."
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
`List<double>`, and `[1, null]` is a `List<int?>`. You don't have to write the type.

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

## Spans

A span is a view of items that something else holds, such as an array or text. Taking a part of it copies
nothing, and a change to an item of a `Span<T>` changes the array:

```xs
var numbers = new[] { 1, 2, 3, 4 };
Span<int> middle = numbers.AsSpan()[1..3];
middle[0] = 20;
middle[^1]++;

var total = 0;

foreach ( var number in middle ) {
    total += number;
}

total + numbers[1]; // 44
```

- **An array goes to a span, and text to a `ReadOnlySpan<char>`**: `ReadOnlySpan<char> name = "abc";`. An
  argument does so when no other method takes it as it is.
- **List patterns** work on a span too, as in `name is ['a', .. var rest]`.
- **A span can't leave the place it is in.** A lambda, a function or an `async` block can't use one from around it.
  An array, a list or an `object` can't hold one. Copy the items with `ToArray()` for that.
- **An `await` or a `yield` can use a span in its value, but the span is gone after it.** `yield s[0];` works, and
  a second `yield s[1];` is an error. So is a `yield` inside a `foreach` over a span.
- **A span can't be the result of a script** in `xs`, a notebook or the debugger. Copy its items first, as in `s.ToArray();`.
- **At the prompt and in a notebook, a span lives only for its command.** The next command doesn't know its name.
- **.NET's interpreter can't run a script with a span.** Both compilers can.

```xs
var first = async {
    Span<int> numbers = [4, 5, 6];
    await Task.FromResult( numbers[0] );
};

await first; // 4
```

```xs
Span<int> numbers = [1, 2, 3];
var tail = numbers[1..].ToArray();
tail[0]; // 2
```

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
