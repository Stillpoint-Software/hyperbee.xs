# XS Debug Adapter

Runs an `.xs` script and lets an editor debug it. It speaks the [Debug Adapter Protocol](https://microsoft.github.io/debug-adapter-protocol/) over its standard input and output, and runs the script in its own process.

It is not a package. The VS Code extension carries its published output.

## Build It for the Extension

In the folder `vscode`:

```
npm run adapter
```

The output goes to `vscode/debugAdapter`. It is about 6 MB, and is not checked in. The `net10.0` build also runs where only a newer .NET is installed.

`vscode/package.json` declares the debugger and its settings, and `vscode/src/debug.ts` starts the adapter.

## Settings

| Setting       | Type             | Default                  | Meaning |
|---------------|------------------|--------------------------|---------|
| `program`     | string, required |                          | The script. A full path, or one that starts at `cwd`. |
| `cwd`         | string           | the folder of the script | The folder to run in. A full path. |
| `stopOnEntry` | boolean          | `false`                  | Stop at the first statement. |
| `references`  | list of strings  | `[]`                     | Assembly files. A relative path starts at the folder to run in. |
| `packages`    | list of strings  | `[]`                     | NuGet packages, as `Name` or `Name:1.2.3`. |
| `configuration` | list of strings | `[]`                   | JSON files for `config`. A later one wins. A relative path starts at the folder to run in. |
| `services`    | object           |                          | The application for `inject`: `assembly`, its `.dll`, and `method`, such as `MyApp.XsServices.Configure`. |

The adapter never uses the folder that it was started in, so the extension can start it in any folder.

`noDebug`, which the editor sets for *Run Without Debugging*, runs the script at full speed and without stops.

A script has the extensions of `XsExtensions.Extensions()`, which include `debug()`.

## The Services of an Application

`ScriptServices` gives a script what its `config` and `inject` ask for.

- **The method** is public and static. It takes an `IServiceCollection`, or returns an `IServiceProvider`, and both can take an `IConfiguration` too. Of more methods with the name, the one with the most parameters is called.
- **The provider** is used through one scope, and is disposed when the script ends. When the client ends the script early, the answer to its `disconnect` waits for that, for 1.5 seconds at most.
- **`config`** reads the `IConfiguration` of the provider, and the files when there is none.
- **Loading:** `HostLoadContext` loads the application in a context of its own, with its `.deps.json`. What the adapter has too comes from the adapter, so that both use the same types. An application that needs a newer `Hyperbee.*` or `Microsoft.Extensions.*` is refused.
- **ASP.NET Core** and Windows Desktop come from the .NET installation, in the major version that runs.
- **A newer .NET:** an application can't load in an older runtime than it is built for. The extension reads the `.deps.json` and starts the adapter with `--roll-forward LatestMajor` when that is needed.

## How It Behaves

- **Breakpoints:** one on a line where no statement starts moves to the next statement. On a line with more statements it belongs to the first one, unless it has a column.
- **Conditions, hit counts and log points:** `BreakpointRule` has them. The code is compiled once, when the script first gets there, and runs on the thread of the script with a copy of the variables. The hits go on counting when another breakpoint changes. A condition that is wrong, throws or loops for more than 5 seconds stops the script, with the reason on `stderr`. One that never comes back from a call holds the script.
- **`debug()`:** stops the script beside the breakpoints of the editor. A breakpoint at the same statement takes its place.
- **Threads:** the editor shows one, *Script*. When tasks of the script stand still at the same time, each of them has its own, and goes on by itself.
- **Steps:** follow async code. A step over ends in the same function or in one that called it.
- **Variables:** *Set Value* and expressions such as `x = 5` in the debug console change what the script reads. A value is written as in a script.
- **Tasks:** a task shows its status, and its result or its exception when it has ended. A `ValueTask` whose result can be read only once doesn't show it. An `enumerable` block shows no items, because reading them runs it.
- **Time:** a watch or a value has 5 seconds. An expression of the debug console has no limit when the client shows progress (`supportsProgressReporting`). It can be cancelled with the `cancel` request, by its request or its progress, and ends at its next statement.
- **Expressions of variables:** a client can add a variable, a member or an item to the watches. There is none for an item without an index, or below a variable whose declared type is not the type of its value.
- **Output:** what the script writes goes to the debug console, also from native code and from programs that it starts. It never gets into the protocol.
- **Errors:** a script that can't be read is refused with the file, the line and the column. An error while it runs shows where it was thrown, and the calls. A function that calls itself without end gets one too, before the stack is full.

## Limits

- The variables are known only where the script stopped, and not in the functions that called it.
- A variable that holds a `Span<T>` or `ReadOnlySpan<T>` is not shown, and a watch can't use it. A watch can make its own span, as in `numbers.AsSpan()[1]`.
- The values of a tuple have the names of the script where the declared type of the variable is the type of its value. Below an `object`, they are `Item1` and so on.
- A function without a block, such as `x => x + 1`, has no statement to stop at.
- *Pause* works at the next statement, so not during a call into other .NET code or in a loop without statements.
- Async blocks in the same function count as the same call. A step in one can end in the other.
- After a step over an `await`, the script can stop in the function that called, when that goes on first.
- A script that uses `config` or `inject` is refused when the setting for it is missing. The message names the setting.
- The services are not disposed when the process is ended from outside, or when the script calls `Environment.Exit`.
- `AppContext.BaseDirectory` and `Assembly.GetEntryAssembly()` are those of the adapter.
- A package in `packages` that the application uses too comes from the application. When the application has an older version, it is loaded a second time, with types of its own.
- `Console.ReadLine()` gives `null`, because the script has no input.
- There are no stops at exceptions.

## Tests

`test/Hyperbee.XS.DebugAdapter.Tests` starts the adapter as an editor does. The environment variable `XS_DEBUG_ADAPTER` names another `Hyperbee.XS.DebugAdapter.dll` to test, such as a published one.
