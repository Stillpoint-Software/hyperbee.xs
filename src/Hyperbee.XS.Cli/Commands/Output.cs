using Spectre.Console;

namespace Hyperbee.Xs.Cli.Commands;

/// <summary>
/// Writes results and notes. A terminal gets them with colors, wrapped to its width. A file or a pipe gets
/// the text as it is, because another program can read it.
/// </summary>
internal static class Output
{
    private static bool IsTerminal => AnsiConsole.Profile.Out.IsTerminal;

    /// <summary>
    /// Writes a line of markup, in which the values in { } are plain text.
    /// </summary>
    public static void Line( FormattableString markup )
    {
        if ( IsTerminal )
        {
            AnsiConsole.MarkupInterpolated( markup );
            AnsiConsole.WriteLine();
            return;
        }

        AnsiConsole.Profile.Out.Writer.WriteLine( string.Format( Markup.Remove( markup.Format ), markup.GetArguments() ) );
    }

    /// <summary>
    /// Writes the expression tree of a script.
    /// </summary>
    public static void Tree( string tree )
    {
        Line( $"[green]Result:[/]" );

        if ( !IsTerminal )
        {
            AnsiConsole.Profile.Out.Writer.WriteLine( tree );
            return;
        }

        AnsiConsole.Write( new Panel( new Text( tree ) )
        {
            Border = BoxBorder.Rounded,
            Expand = true
        } );
    }

    /// <summary>
    /// Leaves color codes out of a file or a pipe. The console library writes them there on some build servers.
    /// </summary>
    public static void Prepare()
    {
        if ( !Console.IsOutputRedirected )
            return;

        AnsiConsole.Console = AnsiConsole.Create( new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput( Console.Out ),
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false }
        } );
    }
}
