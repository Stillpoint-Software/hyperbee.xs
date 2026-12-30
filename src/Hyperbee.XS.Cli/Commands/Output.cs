using Spectre.Console;

namespace Hyperbee.Xs.Cli.Commands;

/// <summary>
/// Writes results to the standard output, and errors, warnings and notes to the standard error. A terminal
/// gets them with colors, wrapped to its width. A file or a pipe gets the text as it is, because another
/// program can read it.
/// </summary>
internal static class Output
{
    private static IAnsiConsole _notes;

    /// <summary>
    /// The console for errors, warnings and notes. It is the one for results until <see cref="Prepare"/> makes another.
    /// </summary>
    public static IAnsiConsole Notes
    {
        get => _notes ?? AnsiConsole.Console;
        internal set => _notes = value;
    }

    /// <summary>
    /// Writes the result of a script. A file or a pipe gets only the value.
    /// </summary>
    public static void Result( string value )
    {
        if ( IsTerminal( AnsiConsole.Console ) )
            Line( $"[green]Result:[/] {value}" );
        else
            AnsiConsole.Profile.Out.Writer.WriteLine( value );
    }

    /// <summary>
    /// Writes a line of markup, in which the values in { } are plain text.
    /// </summary>
    public static void Line( FormattableString markup ) => Line( AnsiConsole.Console, markup );

    /// <summary>
    /// Writes a line of markup that isn't part of the result, such as a warning.
    /// </summary>
    public static void Note( FormattableString markup ) => Line( Notes, markup );

    private static bool IsTerminal( IAnsiConsole console ) => console.Profile.Out.IsTerminal;

    private static void Line( IAnsiConsole console, FormattableString markup )
    {
        if ( IsTerminal( console ) )
        {
            console.MarkupInterpolated( markup );
            console.WriteLine();
            return;
        }

        console.Profile.Out.Writer.WriteLine( string.Format( Markup.Remove( markup.Format ), markup.GetArguments() ) );
    }

    /// <summary>
    /// Writes the expression tree of a script.
    /// </summary>
    public static void Tree( string tree )
    {
        if ( !IsTerminal( AnsiConsole.Console ) )
        {
            AnsiConsole.Profile.Out.Writer.WriteLine( tree );
            return;
        }

        Line( $"[green]Result:[/]" );

        AnsiConsole.Write( new Panel( new Text( tree ) )
        {
            Border = BoxBorder.Rounded,
            Expand = true
        } );
    }

    /// <summary>
    /// Sends notes to the standard error, and leaves color codes out of a file or a pipe. The console library
    /// writes them there on some build servers.
    /// </summary>
    public static void Prepare()
    {
        if ( Console.IsOutputRedirected )
            AnsiConsole.Console = CreatePlain( Console.Out );

        Notes = Console.IsErrorRedirected
            ? CreatePlain( Console.Error )
            : AnsiConsole.Create( new AnsiConsoleSettings { Out = new AnsiConsoleOutput( Console.Error ) } );
    }

    private static IAnsiConsole CreatePlain( TextWriter writer ) => AnsiConsole.Create( new AnsiConsoleSettings
    {
        Ansi = AnsiSupport.No,
        ColorSystem = ColorSystemSupport.NoColors,
        Out = new AnsiConsoleOutput( writer ),
        Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false }
    } );
}
