---
layout: default
title: Inject
parent: Language
nav_order: 34
description: "Get a service from an IServiceProvider in an XS script with inject."
---

# Inject (dependency injection)

`inject` gets a service from the `IServiceProvider` of the host application, by its type and an optional key.

This construct requires the `Hyperbee.XS.Extensions` package.
The `xs` command line tool and the notebook kernel do not include it.

## Usage

With a type:

```xs
var service = inject<IService>;
```

Or with a key:

```xs
var service = inject<IService>::key;
```

A key can have dots in it, so put parentheses around the service to use a member: `( inject<IService>::key ).Run();`.

To debug a script that uses `inject` in VS Code, name your application in the [launch settings](../vscode.html#scripts-that-use-config-or-inject).

## Host setup

The host gives the parser the assembly that has the service's type, and compiles the script with an `IServiceProvider`. `Compile( serviceProvider )` is an extension method in the `Hyperbee.Expressions` namespace.

```csharp
var host = Host
    .CreateDefaultBuilder()
    .ConfigureServices( ( _, services ) =>
    {
        services.AddSingleton<IService, Service>();
        services.AddKeyedSingleton<IService, Service>( "key" );
    } )
    .Build();

var config = new XsConfig( TypeResolver.Create( typeof( IService ).Assembly ) )
{
    Extensions = [.. XsExtensions.Extensions()]
};
var parser = new XsParser( config );

var expression = parser.Parse( "inject<IService>::key;" );
var lambda = Expression.Lambda<Func<IService>>( expression );

var run = lambda.Compile( host.Services );
var service = run();
```
