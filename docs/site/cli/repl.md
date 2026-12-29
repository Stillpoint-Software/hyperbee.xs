---
layout: default
title: xs repl
parent: Command line tool
nav_order: 3
description: "Start an interactive XS prompt with xs repl, with references, packages and extensions."
---

# Repl

The `repl` (Read, Eval, Print, and Loop) command is used to start the interactive shell.

The shell also shows the [warnings](../warnings.html) of each script that it runs.

## Usage

```xs repl [OPTIONS]```

### Options

| Option             | Description                               |
|--------------------|-------------------------------------------|
| `-h, --help`       | Prints help information                   |
| `-r, --references` | Add references to the compilation context |
| `-p, --packages`   | Add packages to the compilation context   |
| `-e, --extensions` | Add extensions to the compilation context |

## Variables

Each command can use the variables of the ones before it. A function, a lambda or an `async` block shares them too, also when it goes on after its command:

```
> var count = 0;
> void Add() { count++; }
> run
> Add(); Add();
> count;
> run
Result:
2
```

## Examples

### Example Start Repl
```
xs repl
```

### Example Start Repl with References
```
xs repl -r ./path/to/reference.dll
```

### Example Start Repl with Packages
```
xs repl -p Humanizer.Core
...
> var x = 1234;
> x.ToWords();
> run
Result:
one thousand two hundred and thirty-four
```

### Example Start Repl with Extensions
```
xs repl -p <NuGet> -e <ExtensionName>
```
> ExtensionName must already be loaded using a reference or package