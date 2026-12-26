---
layout: default
title: Typeof, Nameof and Default
parent: Language
nav_order: 29
---

# Typeof, Nameof and Default

## Typeof

`typeof` gives the `Type` of a type name:

```xs
var type = typeof( List<int> );
type.IsGenericType; // true
```

## Nameof

`nameof` gives the name of a variable, a type or a member as a `string`:

```xs
var answer = 42;
nameof( answer ) + " " + nameof( Math.PI ); // "answer PI"
```

## Default

`default` gives the default value of a type: zero, `false`, or `null`. It needs the type, in parentheses:

```xs
var number = default( int );   // 0
var name = default( string );  // null
```
