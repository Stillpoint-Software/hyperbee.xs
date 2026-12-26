---
layout: default
title: Using Directive
parent: Language
nav_order: 28
---

# Using Directive

The `using` directive allows the use of types in a namespace so that you do not have to fully qualify them.

## Usage

```xs
using System.Text;

var builder = new StringBuilder();
builder.Append( "Don't panic" );
builder.ToString();
```

Directives come before the first statement. The types in `System` need no directive.
