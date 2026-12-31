# Changelog

The extension in a [release of XS](https://github.com/Stillpoint-Software/hyperbee.xs/releases) has the version of that release, and the notes of the release say what changed.
The versions below are the builds before the first release with the extension.

## 0.5.0

- *Go to Definition* finds where a script declares a variable, a function, a parameter or a label.
- *Rename Symbol* changes such a name everywhere in the script, and refuses a name that would change what the script means.
- *Format Document* and *Format Selection* correct the indentation, and remove spaces at the end of lines. Text and comments stay as they are.
- The script stops at an exception that nothing catches, with the variables of the statement that threw it. *All Exceptions* also stops at the ones that are caught.
- The value of an exception is its type and message, without the calls inside .NET
- Debugging of scripts that use `config` or `inject`, with the settings `configuration` and `services` in `launch.json`
- A breakpoint isn't removed by mistake when another one was removed right before
- The message says why NuGet refuses the signature of a package
- A task shows its status, and its result or its exception, instead of the internals of .NET. An `enumerable` block has a readable name.
- A function that calls itself without end gives an error with its name and place, and no longer ends the debugger without a word
- The editor knows the types of the `references`, `packages` and `services` in `launch.json`. A package that the application uses too has the same types in both.
- An error marks the wrong value or name where it marked a keyword, a bracket or a `;` before: the `"a"` in `1 is "a";`, and the `Foo` in `new List<Foo>();`
- Hover over a name to see its type, or the parameters of a function
- Breakpoints with a condition, a hit count or a log message
- A watch, the debug console and the condition of a breakpoint can use a `ref` parameter
- The debug console waits for an expression that takes long, with a message to cancel it
- Tuples in a `HashSet<T>`, and in other collections without an index, show the names of their values
- Completion offers the parameter names of a delegate, such as `x` and `y` for a `Comparison<int>`
- Tested with Visual Studio Code 1.90.0 too, the oldest one that it installs in
- Looking at a `ValueTask` no longer takes a result that can be read only once

## 0.4.0

- Spans: `foreach`, items by number and list patterns, with completion of what an item has
- An operator right after the `}` of a statement is marked as an error, because it can be one statement or two
- A watch that gives a span says how to see its items

## 0.3.0

- A breakpoint on a line where no statement starts moves to the next statement at once, also before the script runs. It goes away when there is none.

## 0.2.0

- Highlighting and snippets for the newer syntax
- Completion of functions, and of the names of tuple values, arguments and the members in `new T { }`, `with { }` and `is { }`
- Debugging of the newer syntax: tuples, lists, local functions, anonymous objects, `lock`, `checked`, ranges, and default and named arguments
- Tuples show the names that the script gives their values
- A watch works in a function that does not reach a `using` variable above it
- A script with a span can be debugged. The span itself is not shown.

## 0.1.0

- Highlighting, snippets, bracket matching and comment toggling for `.xs` files
- Errors and warnings as you type
- Completion of variables, members, types and keywords
- Debugging with breakpoints, steps, the call stack, variables, watches and the debug console
