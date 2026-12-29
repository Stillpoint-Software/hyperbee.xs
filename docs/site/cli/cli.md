---
layout: default
title: Command line tool
has_children: true
nav_order: 10
description: "The xs command line tool: install it, then run a script, compile it to an assembly, or start a prompt."
---

# The xs command line tool

The `xs` tool runs XS scripts, saves them as .NET assemblies, and has an interactive prompt.

## Install

Install the `Hyperbee.XS.Cli` package as a global tool:

```
dotnet tool install -g hyperbee.xs.cli
```

Microsoft's page on [`dotnet tool install`](https://learn.microsoft.com/dotnet/core/tools/dotnet-tool-install) has the other ways to install a tool.

## Usage

```
xs [OPTIONS] <COMMAND>
```

### Options

| Option             | Description                               |
|--------------------|-------------------------------------------|
| `-h, --help`       | Prints help information                   |


### Commands

| Command  | Description                               |
|----------|-------------------------------------------|
| [`repl`](repl.html) | Start an interactive prompt |
| [`compile`](compile.html) | Compile a file to an assembly |
| [`run`](run.html) | Run a file or a script and see the result |
