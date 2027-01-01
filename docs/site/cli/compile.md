---
layout: default
title: xs compile
parent: Command line tool
nav_order: 2
description: "Compile an XS script file to a .NET assembly with xs compile."
---

# xs compile

`xs compile` saves a script file as a .NET assembly, with the script as a public static method.

## Usage

```
xs compile <File> [OPTIONS]
```

### Arguments

| Argument | Description     |
|----------|-----------------|
| `file`   | File to compile |

### Options

| Option               | Description                                                       |
|----------------------|-------------------------------------------------------------------|
| `-h, --help`         | Prints help information                                           |
| `-r, --references`   | Add references to the compilation context                         |
| `-p, --packages`     | Add packages to the compilation context                           |
| `-e, --extensions`   | Add extensions to the compilation context                         |
| `-o, --output`       | File path for the saved assembly                                  |
| `-a, --assemblyName` | Assembly Name (can include Version, Culture and PublicKeyToken)   |
| `-m, --module`       | Module Name                                                       |
| `-c, --class`        | Class Name                                                        |
| `-f, --function`     | Function Name                                                     |

## What the file needs

The saved assembly has one public static method that takes no parameters and returns the script's result. Loops, lambdas, and `async` and `enumerable` blocks are all supported.

Some scripts need other assemblies when they run. An `async` or `enumerable` block needs `Hyperbee.Expressions`, and so does a `foreach` over an array with more than one dimension. A script that uses a reference or a package needs that too. `xs compile` lists them, so you can deploy them with the file.

Deploy the version of `Hyperbee.Expressions` that `xs` used, or a later one. A file that needs it and was made with version 1.7.20 or later doesn't run on version 1.7.19 or older. Files made with 1.7.19 still run on 1.7.20.

The file runs on .NET 10 and later, also when `xs` ran on a newer version. A script that uses something that only the newer .NET has fails when that code runs on the older one.

`xs compile` checks the assembly before it writes it. If a script can't be saved, the command says why and writes no file.

## Examples

### Example Compile File
```
xs compile "./path/to/file.xs" -o "./path/to/output.dll" -a "MyAssembly, Version=1.0.0.0, Culture=neutral" -m MyModule -c MyClass -f MyFunction
```
> -m, -c, -f are optional, if omitted will be DynamicModule, DynamicClass, DynamicMethod; respectively