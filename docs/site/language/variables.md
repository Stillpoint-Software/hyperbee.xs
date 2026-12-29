---
layout: default
title: Variables
parent: Language
nav_order: 33
description: "Declare variables and constants in XS with var, a type or const, and how null and conversions work."
---

# Variables

Variables in XS are used to store data that can be referenced and manipulated in a program.
Declare a variable with `var` or with its type.

## Usage

```xs
var answer = 42;
var question = "What is the meaning of life, the universe, and everything?";
var result = `The answer to '{question}' is {answer}.`;

result; // XS returns the last evaluated expression
```

```xs
int count = 5;
long total = count;            // converted, as in C#
int? missing = null;
int[] primes = { 2, 3, 5 };
int x = 1, y = 2;
int width, height;             // 0 until they are set
const int limit = 10;          // can't change
```

A `const` number fits a smaller type when its value does, so `const int k = 5; byte b = k;` works. So does a calculation with constants, as in `byte b = k * 2 + 1;`.

`null` has no type of its own, so `var` makes the variable an `object`. It can then hold any value, but has only the members of `object`. Write the type to get another one:

```xs
var anything = null;           // an object
anything = 5;
anything = "five";

string name = null;
name = "Arthur";
name.Length; // 6
```
