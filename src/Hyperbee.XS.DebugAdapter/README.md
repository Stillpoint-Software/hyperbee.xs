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

The adapter never uses the folder that it was started in, so the extension can start it in any folder.

`noDebug`, which the editor sets for *Run Without Debugging*, runs the script at full speed and without stops.

A script has the extensions of `XsExtensions.Extensions()`, which include `debug()`.

## How It Behaves

- **Breakpoints:** one on a line where no statement starts moves to the next statement. On a line with more statements it belongs to the first one, unless it has a column.
- **`debug()`:** stops the script beside the breakpoints of the editor.
- **Threads:** the editor shows one, *Script*. When tasks of the script stand still at the same time, each of them has its own, and goes on by itself.
- **Steps:** follow async code. A step over ends in the same function or in one that called it.
- **Variables:** *Set Value* and expressions such as `x = 5` in the debug console change what the script reads. A value is written as in a script.
- **Expressions of variables:** a client can add a variable, a member or an item to the watches. There is none for an item without an index, or below a variable whose declared type is not the type of its value.
- **Output:** what the script writes goes to the debug console, also from native code and from programs that it starts. It never gets into the protocol.
- **Errors:** a script that can't be read is refused with the file, the line and the column. An error while it runs shows where it was thrown, and the calls.

## Limits

- The variables are known only where the script stopped, and not in the functions that called it.
- A variable that holds a `Span<T>` or `ReadOnlySpan<T>` is not shown, and a watch can't use it. A watch can make its own span, as in `numbers.AsSpan()[1]`.
- The values of a tuple have the names of the script where a script can write how to reach the tuple. In a `HashSet<T>`, which has no index, they are `Item1` and so on.
- A function without a block, such as `x => x + 1`, has no statement to stop at.
- *Pause* works at the next statement, so not during a call into other .NET code or in a loop without statements.
- Async blocks in the same function count as the same call. A step in one can end in the other.
- After a step over an `await`, the script can stop in the function that called, when that goes on first.
- A script that uses `config` or `inject` is refused, because the services of its application are not there.
- `Console.ReadLine()` gives `null`, because the script has no input.
- A script that calls itself without end stops the process. The editor's log for the adapter has the message, and the debug console does not.
- There are no conditions on breakpoints, no log points and no stops at exceptions.

## Tests

`test/Hyperbee.XS.DebugAdapter.Tests` starts the adapter as an editor does. The environment variable `XS_DEBUG_ADAPTER` names another `Hyperbee.XS.DebugAdapter.dll` to test, such as a published one.
