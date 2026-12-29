---
layout: default
title: Config
parent: Language
nav_order: 35
description: "Read configuration values from IConfiguration in an XS script with config."
---

# Config

The `config` construct is used to retrieve a configuration value from the `Host` environment.

This construct requires the `Hyperbee.XS.Extensions` package.
The `xs` command line tool and the notebook kernel do not include it.

## Usage

With default type `string`:

```xs
config::config_key;
```

With a type. A `.` in the key reads a nested key, so this is `port:number`:

```xs
config<int>::port.number;
```

To debug a script that uses `config` in VS Code, name its JSON files in the [launch settings](../vscode.html#scripts-that-use-config-or-inject).

## Host setup

The host compiles the script with an `IServiceProvider`. `Compile( serviceProvider )` is an extension method in the `Hyperbee.Expressions` namespace.

```csharp
var host = Host
    .CreateDefaultBuilder()
    .ConfigureAppConfiguration( ( _, config ) =>
    {
        config.AddInMemoryCollection( new Dictionary<string, string>
        {
            { "config_key", "value" },
            { "port:number", "5001" }
        } );
    } )
    .Build();

var expression = parser.Parse( "config<int>::port.number;" );
var lambda = Expression.Lambda<Func<int>>( expression );

var run = lambda.Compile( host.Services );
var port = run(); // 5001
```
