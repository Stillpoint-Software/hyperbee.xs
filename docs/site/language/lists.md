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
- any type with an empty constructor and an `Add` method that takes one value

A list that is empty, or that has values with no common type, needs a type: `List<int> x = [];`.

Two places don't give a list a type. `return []` in a lambda needs a cast, such as `return (int[]) []`,
and so does a script that gives its host an array.

## Adding the items of another collection

`..` puts the items of a collection in the list:

```xs
var first = [1, 2];
int[] all = [0, .. first, 3];
all.Length; // 4
```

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
Unlike C#, `..` can't name the items that it skips, as `.. var rest` does.
