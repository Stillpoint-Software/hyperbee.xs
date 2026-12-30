# Hyperbee.XS.Extensions.Lab: sample extensions for XS

[XS](https://github.com/Stillpoint-Software/hyperbee.xs) is a scripting language for .NET expression trees. You write a script, and get a standard
expression tree (`System.Linq.Expressions`) that you can inspect, transform, compile to a delegate or save as an assembly.
This package has sample extensions, which may change between versions:

| Extension | Adds |
| --------- | ---- |
| `FetchParseExtension` | `fetch`, for HTTP requests |
| `JsonParseExtension` | `json`, to read JSON, with an optional JSONPath as in `json text::/$.Last/` |
| `RegexParseExtension` | `regex`, to match text as in `regex text::/[a-z]+/` |

```
dotnet add package Hyperbee.XS
dotnet add package Hyperbee.XS.Extensions.Lab
```

```csharp
using Hyperbee.XS;
using Hyperbee.Xs.Extensions.Lab;

var config = new XsConfig { Extensions = [new JsonParseExtension(), new RegexParseExtension()] };
var parser = new XsParser( config );
```

The standard extensions, such as `foreach` and `async`, are in
[`Hyperbee.XS.Extensions`](https://www.nuget.org/packages/Hyperbee.XS.Extensions). To write your own, see [Extensions](https://stillpoint-software.github.io/hyperbee.xs/extensions.html).

## Contributing

We welcome contributions! Please see our [Contributing Guide](https://github.com/Stillpoint-Software/.github/blob/main/.github/CONTRIBUTING.md)
for more details.
