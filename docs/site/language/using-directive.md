---
layout: default
title: Using directive
parent: Language
nav_order: 31
description: "Use the types of a namespace in an XS script without their full names."
---

# Using Directive

`using` with a namespace lets a script write the types in it without their full names, as in C#.

## Usage

```xs
using System.Text;

var builder = new StringBuilder();
builder.Append( "Don't panic" );
builder.ToString();
```

Directives come before the first statement. The types in `System` need no directive.
