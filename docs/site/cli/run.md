---
layout: default
title: xs run
parent: Command line tool
nav_order: 4
description: "Run an XS file or script from the command line with xs run, or show its expression tree."
---

# xs run

`xs run` runs a script from a file or from the command line, and shows its result. With `-s`, it shows the expression tree instead.

## Usage

`xs run [OPTIONS] <COMMAND>`

### Options

| Option             | Description                                 |
|--------------------|---------------------------------------------|
| `-h, --help`       | Prints help information                     |
| `-r, --references` | Add references to the compilation context   |
| `-p, --packages`   | Add packages to the compilation context     |
| `-e, --extensions` | Add extensions to the compilation context   |
| `-s, --show`       | Show the expression tree instead of running |

### Commands

| Command  | Description                               |
|----------|-------------------------------------------|
| `file`   | Run a file and see the results            |
| `script` | Run a script and see the results          |

The standard extensions are available, except `debug`, `inject` and `config`.

`xs run` also shows the [warnings](../warnings.html) of a script, such as `Warning: (1 12) This statement does nothing, because its value isn't used.`

## Examples

### Example Run File
```
xs run file ./path/to/file.xs
```

### Example Run Script

```
xs run script [script]
```
> Script is optional, if omitted the command will start single use shell
> 
> ```
> xs run script
>
> script: (type "run" to execute or "show" to see C# expression tree)
> > var s = "hello";
> > s;
> > run
> Result: hello
> ```

### Example Show Expression Tree

```
xs run script "5 + 5;" -s
```

> This outputs the code for a C# expression tree instead of running the script
> ```
> using System;
> using System.Collections.Generic;
> using System.Linq.Expressions;
>
> var expression = Expression.Add(
>   Expression.Constant(5),
>   Expression.Constant(5)
> );
> ```
