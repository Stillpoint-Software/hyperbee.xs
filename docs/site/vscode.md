---
layout: default
title: VS Code
nav_order: 8
description: "Write and debug XS scripts in Visual Studio Code: install the extension, errors as you type, completion, breakpoints, stepping, watches and launch settings."
---

# Visual Studio Code

The Hyperbee XS extension edits and debugs `.xs` files in Visual Studio Code. XS is a scripting language for .NET expression trees. The extension runs a script by itself, so you need no application around it.

To debug scripts inside your own application, see [Debugging](debugging.html).

## Install

You need:

- Visual Studio Code 1.90 or later. The extension is tested only with 1.151.1.
- The .NET 10 runtime or later

The extension is tested on Windows 11 and Ubuntu. macOS and remote windows are untested.

The extension is a file in the [GitHub releases](https://github.com/Stillpoint-Software/hyperbee.xs/releases) of XS. Releases up to 1.13.0 don't have it.

1. Download `hyperbee-xs-<version>.vsix` from the assets of a release.
2. In VS Code, open the **Extensions** view.
3. Open the **...** menu of the view, and choose **Install from VSIX...**.
4. Choose the file.

Or install it from a command line:

```
code --install-extension hyperbee-xs-<version>.vsix
```

VS Code doesn't update an extension from a file by itself. To update it, install the file of a newer release.

The extension looks for `dotnet` in `DOTNET_ROOT`, and then in the `PATH`. The setting `xs.dotnetPath` names another one.

### Versions

The extension has the version of the XS release that it comes with, and runs scripts with that version of XS. Your application can use another one.

An extension can't have a suffix such as `-alpha` in its version. So the one in the release `1.14.0-alpha` has the version `1.14.0` in VS Code, and only the name of the file has the suffix.

## Edit

- **Highlighting and snippets:** type `foreach`, `switch`, `tuple` or another keyword, and choose the snippet.
- **Errors and [warnings](warnings.html):** they appear as you type, and come from the parser of XS. It stops at the first error, so you see one error at a time.
- **Completion:** variables, functions, members, types and keywords. It also knows the names of tuple values and arguments, and the members in `new T { }`, `x with { }` and `x is { }`.

Typing never downloads anything. When a [`package`](language/package-directive.html) line names a package that is not on your computer, the editor marks the line with a warning and doesn't check the rest. Run the script once to download the package.

If the editor stops answering, run **XS: Restart Language Server** from the command palette.

## Debug

Open a script and press **F5**. It needs no `launch.json`. **Ctrl+F5** runs the script without stops.

What the script writes, and its result, appear in the debug console.

```xs
var prices = [20, 200];
var total = 0;

foreach ( var price in prices ) {
    // 10% off above 100
    total += if ( price > 100 ) { price * 9 / 10; } else { price; };
}

total;
```

This script gives `200`.

### Breakpoints

Click beside a line number to set a breakpoint. The script can stop only where a statement starts, so a breakpoint on another line moves:

- In the script above, one on line 3 moves to line 4, and one on the comment in line 5 moves to line 6.
- One on the second line of a longer statement moves to the next statement, and not back to its own.
- When no statement follows, the breakpoint goes away. The status bar says so.

A breakpoint stays where it is while the script has an error, and when you edit the text around it. The debugger finds the right line when the script runs.

`debug();` in a script stops it as a breakpoint does. `debug( price > 100 );` stops only when the condition is true.

### Step and pause

**Step Over**, **Step Into** and **Step Out** work with the functions of the script, and follow `async` code. The call stack shows the functions and their lines.

**Pause** stops the script at the next statement that it runs.

When tasks of the script stand still at the same time, each has its own entry in the call stack, and goes on by itself.

### Variables and watches

- **See:** the variables of the function where the script stopped, with the names of tuple values.
- **Change:** choose **Set Value** for a variable, a member or an item. Write the value as in a script, such as `"text"` or `42`. The script goes on with it.
- **Watch:** any XS expression, such as `price * 2` or `prices.Sum()`.
- **Debug console:** the same expressions. `total = 5` changes the variable.

### Launch settings

A `launch.json` can set more. The **Run and Debug** view has a link to create one:

```json
{
    "version": "0.2.0",
    "configurations": [
        {
            "type": "xs",
            "request": "launch",
            "name": "Debug XS script",
            "program": "${file}",
            "stopOnEntry": true,
            "packages": ["Humanizer.Core"]
        }
    ]
}
```

| Setting       | Default                  | Meaning |
|---------------|--------------------------|---------|
| `program`     | None, it is required     | The script to run: a full path, or one that starts at `cwd`. |
| `cwd`         | The folder of the script | The folder to run in, as a full path. |
| `stopOnEntry` | `false`                  | Stop at the first statement. |
| `references`  | `[]`                     | Assembly files that the script uses. A relative path starts at the folder to run in. |
| `packages`    | `[]`                     | NuGet packages that the script uses, as `Name` or `Name:1.2.3`. |
| `configuration` | `[]`                   | JSON files that [`config`](language/config.html) reads, such as `appsettings.json`. A later file wins. A relative path starts at the folder to run in. |
| `services`    | None                     | The application that [`inject`](language/inject.html) gets its services from: its `assembly` and a `method`. |

### Scripts that use config or inject

Your application isn't running when you debug a script, so the launch settings say where the values and the services come from. Without them, F5 names the setting that is missing.

For `config`, name the JSON files. For `inject`, name the built `.dll` of your application and a method in it that registers the services:

```json
{
    "type": "xs",
    "request": "launch",
    "name": "Debug XS script with services",
    "program": "${file}",
    "configuration": ["${workspaceFolder}/appsettings.json"],
    "services": {
        "assembly": "${workspaceFolder}/bin/Debug/net10.0/MyApp.dll",
        "method": "MyApp.XsServices.Configure"
    }
}
```

The method is public and static. Call it from your `Program.cs` too, so that the script gets the same services there. This class is in the namespace `MyApp`:

```csharp
public static class XsServices
{
    public static void Configure( IServiceCollection services, IConfiguration configuration )
    {
        services.AddScoped<IOrders, Orders>();
    }
}
```

| The method                                         | What it does |
|----------------------------------------------------|--------------|
| `void Configure( IServiceCollection services )`    | Registers the services. |
| `IServiceProvider Create()`                        | Returns services that are ready, such as `builder.Build().Services`. |

- Both can also take an `IConfiguration`, which has the values of the `configuration` files. It is empty without files.
- The debugger loads your application and calls only this method. `Program.cs` doesn't run. What the method does is real, such as opening a database.
- Build the application first. The debugger doesn't build it.
- `config` reads the `IConfiguration` of your services when they have one, and the files otherwise.
- The script gets one scope, as a web request does. The services are disposed when the script ends.
- The script can name the types of your application, and of the assemblies that it uses directly. Add others to `references`.
- An application for a newer .NET than 10 runs on the newest .NET that is installed.

## Folders that you don't trust

In a folder that you have not [trusted](https://code.visualstudio.com/docs/editor/workspace-trust), only highlighting and snippets work.

- Debugging is off, because it runs the script.
- Errors and completion are off, because they load the packages that a script names, and those can run code.
- A value for `xs.dotnetPath` in the settings of the folder is ignored.

## Limits

**Editing**

- The editor knows the extensions of the `Hyperbee.XS.Extensions` package. The [`xs` tool](cli/cli.html) leaves some of them out, such as `inject` and `config`, so a script without errors here can have one there.
- The editor doesn't know the types and extensions that your application adds to XS.
- It doesn't read `launch.json` either. A type from its `references`, `packages` or `services` gets an error in the editor, and the script still runs.
- There is no hover text, no going to a definition, no renaming and no formatting.
- Completion doesn't offer the parameter names of a delegate, as in `f( first: 1 )`.

**Breakpoints and steps**

- There are no conditions on breakpoints, no log points and no stops at exceptions. Use `debug( condition );` for a condition.
- A function without a block, such as `x => x + 1`, has no statement to stop at.
- *Pause* doesn't work during a call into other .NET code, or in a loop without statements.
- `async` blocks in the same function count as the same call. A step in one can end in the other.
- After a step over an `await`, the script can stop in the function that called, when that goes on first.
- If the text above a breakpoint changes at the moment you set it, the breakpoint can stay on its old line.

**Variables**

- Variables are known only in the function where the script stopped, and not in the functions that called it.
- A variable that holds a `Span<T>` or `ReadOnlySpan<T>` isn't shown, and a watch can't use it. A watch can make its own span, as in `numbers.AsSpan()[1]`.
- The values of a tuple in a collection without an index, such as a `HashSet<T>`, are `Item1` and so on.
- A task from an `async` block shows internal fields, such as `__state`, when you open it.
- A watch or a value that takes more than 5 seconds gives an error.

**Running**

- The debugger runs the script itself. It can't attach to an application that uses XS.
- `configuration` reads JSON files, and not environment variables or user secrets. Your own method can add those.
- In your method, `AppContext.BaseDirectory` and `Assembly.GetEntryAssembly()` are those of the debugger, and not of your application.
- An application that uses a newer version of XS or of a `Microsoft.Extensions` package than the debugger is refused, with both versions in the message.
- When you stop the script before its end, the services get 1.5 seconds to be disposed. They aren't disposed when the debugger's process is ended from outside, or when the script calls `Environment.Exit`.
- A package in `packages` that your application uses too comes from your application. When your application has an older version than the script gets, the script has a copy of its own, and the types of the two differ.
- `Console.ReadLine()` gives `null`, because the script has no input.
- A script that calls itself without end stops the debugger, and the debug console doesn't say why.
- On Linux, when NuGet's signature check is on, a package with an old certificate can be refused. `Humanizer.Core` 2.14.1 is one. The message says why.
