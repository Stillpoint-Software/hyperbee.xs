---
layout: default
title: Variables
parent: Language
nav_order: 29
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
