---
layout: default
title: Blocks and scope
parent: Language
nav_order: 14
description: "How XS statements end, how blocks give a value, how variables are scoped, and what a script returns."
---

# Blocks and Scope

A block in braces is an expression, and its value is that of its last statement. So is the whole script, which becomes an `Expression.Block` when it has several statements. Statements end with `;`.

## Statements

A statement ends with `;`. Only one that is a block, or that ends with its own body, needs none, such as `if ( x ) { ... }` or `while ( x ) { ... }`. A newline never ends a statement. A `;` too many does nothing, as in `a = 1;;` or `{ ; }`. The body of an `if` or a loop can't be a `;` alone: write `{ }`.

### Where a statement ends

**If a statement ends with a `}`, an operator right after it is an error.** It could go on with the statement or start a new one, so `{ 5; } - 2;` is refused. Write which one you mean:

```xs
var x = 0;
if ( x == 0 ) { x = 5; }; // the ; ends the statement
-x;                       // -5, a statement of its own
```

```xs
( { 5; } - 2 ); // 3, one statement in parentheses
```

As part of a value there is only one way to read it, so it needs no parentheses:

```xs
var x = { 5; } - 2;
x; // 3
```

A `(` or a `[` after the `}` starts a new statement, without an error. A `.` goes on with the block, as in `{ "a"; }.Length;`.

## Blocks

`{ }` groups statements. A block is an expression too, and its value is that of its last statement:

```xs
var area = {
    var width = 6;
    width * 7;
};
area; // 42
```

A variable belongs to the block that declares it. A block can declare a variable with the name of one outside it, and the outer one keeps its value:

```xs
var x = 1;
{
    var x = 2;
    x++;
}
x; // 1
```

A name can be declared once in each block, and must be declared before it is used.

A declaration can't come right after an operator or a `=`, because the line before it is then almost always unfinished. The error marks the declaration:

```
var x = 1 +
var y = 2; // error: a declaration can't come right after '+'
```

In parentheses it is a value like any other, as in `var x = 1 + ( var y = 2 );`.

### Variables of a loop

A variable from the head of a loop, such as the `item` below, belongs to the loop. Nothing after the loop can use it:

```xs
var queue = new Queue<int>( [1, 2, 3] );
var total = 0;
while ( queue.TryDequeue( out var item ) )
{
    total += item;
}
total; // 6
```

Each pass has its own `item`, so a lambda that uses it keeps the value of its pass. That goes for every variable from the condition of a `while`, `for` or `do`, from the last part of a `for`, and for the variable of a `foreach`. Only what the first part of a `for` declares is shared by all passes:

```xs
var next = 0;
var own = new List<Func<int>>();
while ( ( var n = next++ ) < 3 ) own.Add( () => n );

var shared = new List<Func<int>>();
for ( var i = 0; i < 3; i++ ) shared.Add( () => i );

string.Join( ",", own.Select( f => f() ) ) + " " + string.Join( ",", shared.Select( f => f() ) ); // 0,1,2 3,3,3
```

## The value of a script

The value of a script is that of its last statement. `return` ends the script early:

```xs
var x = 42;
if ( x > 10 ) return "big";
"small";
```

When the values have different types, the script gives the one type among them that all the others convert to: `1` and `2.5` give a `double`. `1` and `"a"` are refused, because neither converts to the other. The last statement needs no value when nothing gets past it, as with a `throw`, a `goto`, or a loop that only a `return` ends:

```xs
var n = 1;

while ( true )
{
    n = n * 2;
    if ( n > 100 ) return n;
}
```

A script that can end without a value is refused when a `return` gives one. `if ( x > 10 ) return "big";` can't be the last statement, because nothing says what the script gives when `x` is 10.

In a [lambda](lambdas.html) or an [`async` block](async-await.html), `return` ends only that.
