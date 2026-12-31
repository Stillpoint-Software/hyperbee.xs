# Hyperbee XS for Visual Studio Code

Editing and debugging for [XS](https://stillpoint-software.github.io/hyperbee.xs/), the scripting language for .NET expression trees,
in files that end in `.xs`.
The [documentation](https://stillpoint-software.github.io/hyperbee.xs/vscode.html) has more, with all limits.

- **Highlighting** and snippets.
- **Errors and warnings as you type**, from the parser of XS itself. It stops at the first error, so you see one at a time.
- **Completion** of variables, functions, members, types and keywords, also from the packages that a script loads.
  It knows the names of tuple values, of arguments, and of the members in `new T { }`, `x with { }` and `x is { }`.
- **Hover** over a name to see its type, or the parameters of a function.
- **Go to definition and rename** for the variables, functions, parameters and labels of a script.
- **Formatting** of the indentation, and of spaces at the end of lines.
- **Debugging** with breakpoints, stops at exceptions, steps, the call stack, variables and watches.

## What it needs

The .NET 10 runtime or later. The extension looks for `dotnet` in `DOTNET_ROOT` and then in the `PATH`.
The setting `xs.dotnetPath` names another one.

## Debugging

Open a script and press F5. It needs no `launch.json`. Ctrl+F5 runs the script without stops.

What the script writes and its result appear in the debug console, where you can also type expressions,
such as `x = 5` to change a variable. `debug();` in a script stops it, as a breakpoint does.

A breakpoint needs a line where a statement starts. One that you set on another line, such as a comment or a
blank line, moves to the next statement, and goes away when there is none. The status bar says so. It stays
where you set it while the script has an error, and one that moves with its text is left alone until the script runs.

A `launch.json` can set more:

| Setting       | Meaning |
|---------------|---------|
| `program`     | The script to run: a full path, or one that starts at `cwd`. |
| `cwd`         | The folder to run in, as a full path. The default is the folder of the script. |
| `stopOnEntry` | Stop at the first statement. |
| `references`  | Assembly files that the script uses. |
| `packages`    | NuGet packages that the script uses, as `Name` or `Name:1.2.3`. |
| `configuration` | JSON files that `config` reads, such as `appsettings.json`. A later file wins. |
| `services`    | The application that `inject` gets its services from: its built `.dll` as `assembly`, and as `method` a public static method, such as `MyApp.XsServices.Configure`. |

The method registers the services in an `IServiceCollection`, or returns an `IServiceProvider`. The debugger calls
it, and runs nothing else of the application. The editor uses these settings too, to know the types. [The documentation](https://stillpoint-software.github.io/hyperbee.xs/vscode.html) has an example.

Breakpoints can have a condition, a hit count or a log message, all with XS expressions.

The script stops at an exception that nothing catches, at the statement that threw it and with its variables.
The *Breakpoints* view has a choice to stop at all exceptions of the script.

Not there yet: the variables of the functions that called the one where the script stopped. A function without a block, such as `x => x + 1`,
has no statement to stop at.

## Packages

Typing never downloads anything. When a `package` line names a package that is not on your computer,
the editor marks it with a warning and does not check the rest. Run the script once to download it.

## Folders that you don't trust

In a folder that you have not trusted, only highlighting and snippets work. Checking a script loads the
packages that it names, and that can run code of theirs. Debugging runs the script itself, so it is off too.

## Good to know

- The editor knows the extensions of the `Hyperbee.XS.Extensions` package. The `xs` command line tool
  leaves some of those out, such as `inject` and `config`, so a script without errors here can have one there.
- Types and extensions that an application adds to XS are not known here.

## Building it

```
npm ci
npm test
npm run test:vscode
npm run package
```

`npm run test:vscode` opens a window of the VS Code on this computer, with settings of its own.

The version in `package.json` is only for builds like this. The workflow *VS Code Extension* builds the file for
a release of XS with the version of that release, and attaches it. It can also run by hand, to attach the file again.
