---
layout: default
title: VS Code
nav_order: 2
description: "Write and debug XS scripts in Visual Studio Code: install the extension, debug your first script, and use completion, errors as you type, breakpoints, stepping, watches and launch settings."
---

# Write and debug XS in Visual Studio Code

The Hyperbee XS extension lets you write a script, run it and step through it without leaving the editor. It runs `.xs` files by itself, so you don't need to build an application around a script to try it.

![A script stopped at a breakpoint in VS Code, with its variables, two watches and the debug console](images/vscode-debug.png)

With the extension you can:

- **Write faster.** Completion knows your variables and functions, and the members of every type that the script uses.
- **Catch mistakes as you type.** Errors and warnings appear in the editor, with a suggestion when a name comes close.
- **Step through a script.** Set breakpoints, step into functions, and follow `async` code.
- **Find the cause of an exception.** The script stops at the statement that threw, with its variables.
- **See what's going on.** Look at variables, change them while the script is stopped, and watch any XS expression.
- **Use your application's services.** Scripts that use `config` or `inject` can be debugged too.

To debug scripts while your own application runs them, see [Debugging](debugging.html).

## Install

You need Visual Studio Code 1.90 or later, and the .NET 10 runtime or later.

The extension comes with each [GitHub release](https://github.com/Stillpoint-Software/hyperbee.xs/releases) of XS, starting with 1.14.0:

1. Download `hyperbee-xs-<version>.vsix` from the assets of a release.
2. In VS Code, open the **Extensions** view.
3. Open the **...** menu of the view, and choose **Install from VSIX...**.
4. Choose the file.

Or install it from a command line:

```
code --install-extension hyperbee-xs-<version>.vsix
```

To update the extension, install the file of a newer release. VS Code doesn't do that by itself for an extension from a file.

The extension looks for `dotnet` in `DOTNET_ROOT`, and then in the `PATH`. If yours is somewhere else, set `xs.dotnetPath`.

We test the extension with VS Code 1.90.0 and 1.151.1 on Windows 11 and Ubuntu. macOS and remote windows are untested.

### Versions

The extension has the version of the XS release that it comes with, and runs scripts with that version of XS. Your application can use another one.

An extension can't have a suffix such as `-alpha` in its version. So the one in the release `1.14.0-alpha` has the version `1.14.0` in VS Code, and only the name of the file has the suffix.

## Debug your first script

Create a file with the name `total.xs`, and paste this script into it:

```xs
var prices = [20, 200];
var total = 0;

foreach ( var price in prices ) {
    // 10% off above 100
    total += if ( price > 100 ) { price * 9 / 10; } else { price; };
}

total;
```

Then debug it:

1. Click to the left of line 6 to set a breakpoint.
2. Press **F5**. The script stops at line 6 with the first price. **Variables** shows that `price` is `20` and `total` is `0`.
3. Press **F5** again. Now `price` is `200` and `total` is `20`.
4. In the **Watch** view, add `price * 2`. It shows `400`.
5. Press **F5** once more. The script ends, and the debug console shows `Result: 200`.

You didn't need any settings for this. **Ctrl+F5** runs a script without stopping.

## Write

![Completion for the members of a list, with the signature of Max](images/vscode-completion.png)

- **Highlighting and snippets:** type `foreach`, `switch`, `tuple` or another keyword, and choose the snippet.
- **Errors and [warnings](warnings.html):** they appear as you type, and come from the parser of XS. It stops at the first error, so you see one error at a time.
- **Completion:** variables, functions, members, types and keywords, also from the packages that a script loads. It knows the names of tuple values and arguments, and the members in `new T { }`, `x with { }` and `x is { }`.
- **Hover:** point at a name to see its type, or the parameters of a function or a method. A number after a method, as in `(+3 overloads)`, says how many more there are. No code of the script runs for it.
- **Go to definition:** `F12` goes from a variable, a function, a parameter or a label to the place that declares it.
- **Rename:** `F2` changes a name everywhere in the script, also in `{x}` in a text.
- **Formatting:** **Format Document** and **Format Selection**, in the menu of the editor, correct the indentation and remove spaces at the end of lines.

Rename reads the script again with the new name. If another name would then mean something else, it changes nothing and says why. It needs a script without errors, because only then the editor knows all uses. An object keeps the names of its members, so `new { total }` becomes `new { total = sum }`.

Formatting keeps your line breaks and the spaces inside a line, and changes nothing in text and comments. It uses the tabs or spaces that the editor is set to. A script with a bracket or a text that isn't closed stays as it is. VS Code formats when you save only if you turn on `editor.formatOnSave`.

An error marks the place of the mistake, such as the `Foo` in `new List<Foo>();`. When there are two places to fix it, as in `int size = "a";`, it usually marks the first, and the message says what doesn't fit. It suggests a name when one comes close:

![The Problems view with the message: The name 'totl' does not exist. Did you mean 'total'?](images/vscode-errors.png)

Typing never downloads anything. When a [`package`](language/package-directive.html) line names a package that is not on your computer, the editor marks the line with a warning and doesn't check the rest. Run the script once to download the package.

If the editor stops answering, run **XS: Restart Language Server** from the command palette.

## Debug

Open a script and press **F5**. What the script writes, and its result, appear in the debug console.

### Breakpoints

Click beside a line number to set a breakpoint. The script can stop only where a statement starts, so a breakpoint on another line moves:

- In `total.xs` above, one on line 3 moves to line 4, and one on the comment in line 5 moves to line 6.
- One on the second line of a longer statement moves to the next statement, and not back to its own.
- When no statement follows, the breakpoint goes away. The status bar says so.

A breakpoint stays where it is while the script has an error, and when you edit the text around it. The debugger finds the right line when the script runs.

`debug();` in a script stops it as a breakpoint does. `debug( price > 100 );` stops only when the condition is true. A breakpoint on the line of a `debug();` takes its place there.

#### Conditions, hit counts and log points

Right-click beside a line number, or right-click a breakpoint, to say when it stops:

- **Expression:** an XS expression that gives true or false, such as `price > 100`. It can call the functions of the script.
- **Hit count:** `3` stops at the third time. `> 3`, `>= 3`, `< 3`, `<= 3` and `% 3`, for each third time, work too. With an expression, only the times when it is true count.
- **Log message:** the breakpoint writes a text to the debug console, and the script goes on. `{ }` holds an expression, as in `price is {price}, total {total}`. Write `{{` and `}}` for the brackets themselves.

A condition works with a copy of the variables, so `total = 5` in one changes nothing. A method that it calls does what it always does, such as adding an item to a list.

When a condition is wrong or throws, the script stops at the breakpoint, and the debug console says why. This also happens when a loop in the condition runs for more than 5 seconds. A condition that waits longer in other .NET code, or in a function of the script, holds the script. End the session then. In a log message, the error stands in the place of the value.

Each breakpoint with a condition takes a few microseconds each time that the script gets to it.

### Step and pause

**Step Over**, **Step Into** and **Step Out** work with the functions of the script, and follow `async` code. The call stack shows the functions and their lines.

**Pause** stops the script at the next statement that it runs.

When tasks of the script stand still at the same time, each has its own entry in the call stack, and goes on by itself.

### Exceptions

When an exception would end the script, the debugger stops at the statement that threw it. The editor shows the type and the message there, and the variables still have the values that led to it. The `finally` and `using` blocks run after you go on. In `async` code, they can have run before.

The **Breakpoints** view has two choices:

- **Uncaught Exceptions** stops at an exception that ends the script. It is on by default.
- **All Exceptions** also stops at an exception that the script, or the code that called it, catches later.

An exception that .NET code throws and handles itself never stops the script. The same exception stops it once, also when it goes through many calls.

**Variables** shows the exception as `$exception`, with its members. You can use the variables in watches and in the debug console, but not change them.

### Variables and watches

When the script is stopped, the **Run and Debug** view shows its variables and your watches:

![The variables price, prices and total, and the watches price * 2 and prices.Sum() with their values](images/vscode-watch.png)

- **See:** the variables of the function where the script stopped, with the names of tuple values.
- **Tasks:** a task shows its status, and its result or its exception when it has ended. The debugger never waits for a task or starts one, and never runs an `enumerable` block to show it.
- **Change:** choose **Set Value** for a variable, a member or an item. Write the value as in a script, such as `"text"` or `42`. The script goes on with it.
- **Watch:** any XS expression, such as `price * 2` or `prices.Sum()`.
- **Debug console:** the same expressions. `total = 5` changes the variable.

### Launch settings

F5 works without any settings. When a script needs packages, your own assemblies or another folder, put them in a `launch.json`. The **Run and Debug** view has a link to create one:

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

The editor uses these settings too, so it knows the types of the application, the references and the packages:

- It takes the configuration whose `program` is the script, or else one with `${file}`. When more than one fits, the first one in `launch.json` that names types counts. The `{ }` in the status bar, beside the language, shows its name.
- It reads copies of the files, so you can build the application while a script is open. A few seconds after a build it knows the new types.
- It never calls the method in `services`, runs no other code of the application, and downloads no package.
- When a file or a package is missing and the script has an error, a warning on the first line says what is missing.
- A setting with a variable that is only known when the script starts, such as `${command:...}` or `${input:...}`, is left out.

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
- Go to definition finds only names that the script declares, and only above the first error. It doesn't open .NET code.
- Rename changes only the open script.
- `nameof( x )` follows a rename, so the text that it gives changes too.
- Formatting doesn't break lines, or change the spaces inside a line.
- For a variable with a lambda, completion offers the names of its delegate type, such as `arg1` and `arg2`. XS takes no other names there. For a function, as in `int Area( int width, int height )`, it offers the names of the function.
- In the first seconds after VS Code starts, the completion list can be without snippets.

**Breakpoints and steps**

- An exception in a task that nothing waits for doesn't end the script, so only **All Exceptions** stops at it.
- The editor doesn't check a condition or a log message while you write it. The debugger does so when the script gets there.
- A function without a block, such as `x => x + 1`, has no statement to stop at.
- *Pause* doesn't work during a call into other .NET code, or in a loop without statements.
- `async` blocks in the same function count as the same call. A step in one can end in the other.
- After a step over an `await`, the script can stop in the function that called, when that goes on first.
- If the text above a breakpoint changes at the moment you set it, the breakpoint can stay on its old line.

**Variables**

- Variables are known only in the function where the script stopped, and not in the functions that called it.
- A variable that holds a `Span<T>` or `ReadOnlySpan<T>` isn't shown, and a watch can't use it. A watch can make its own span, as in `numbers.AsSpan()[1]`.
- A watch or a value that takes more than 5 seconds gives an error. The debug console waits, and shows a message with **Cancel** after a second. A cancel can't stop a call into other .NET code, or into a function of the script. Such a call goes on unseen.

**Exceptions**

- In a script with more than 10 statements inside each other, a stop at an exception can miss the variables of the inner ones, for example when the condition of an inner loop throws. The line is right.

**Running**

- The debugger runs the script itself. It can't attach to an application that uses XS.
- `configuration` reads JSON files, and not environment variables or user secrets. Your own method can add those.
- In your method, `AppContext.BaseDirectory` and `Assembly.GetEntryAssembly()` are those of the debugger, and not of your application.
- An application that uses a newer version of XS or of a `Microsoft.Extensions` package than the debugger is refused, with both versions in the message.
- When you stop the script before its end, the services get 1.5 seconds to be disposed. They aren't disposed when the debugger's process is ended from outside, or when the script calls `Environment.Exit`.
- A package in `packages` that your application uses too comes from your application. When your application has an older version than the script gets, the script has a copy of its own, and the types of the two differ. The editor does the same.
- On Linux, a function that calls itself about 200,000 times inside itself can work in `xs run` and still be refused by the debugger, which has room for about 170,000 of the smallest calls.
- `Console.ReadLine()` gives `null`, because the script has no input.
- On Linux, when NuGet's signature check is on, a package with an old certificate can be refused. `Humanizer.Core` 2.14.1 is one. The message says why.
