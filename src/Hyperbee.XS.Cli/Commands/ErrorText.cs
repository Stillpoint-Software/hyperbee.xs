using System.Globalization;
using System.Reflection;
using Hyperbee.XS;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Hyperbee.Xs.Cli.Commands;

/// <summary>
/// An error with the line of the script and the ^ under the mistake. In a terminal, a line that is too long
/// is cut around the ^. In a file or a pipe, no line is cut or wrapped.
/// </summary>
internal sealed class ErrorText( string title, Exception exception, bool isTerminal ) : IRenderable
{
    private const string Cut = "...";
    private const int TabWidth = 8; // the widest that a tab can be

    private static readonly Style Red = new( Color.Red );

    public static void Show( string title, Exception exception ) =>
        Output.Notes.Write( new ErrorText( title, exception, Output.Notes.Profile.Out.IsTerminal ) );

    public Measurement Measure( RenderOptions options, int maxWidth ) => new( 1, maxWidth );

    public IEnumerable<Segment> Render( RenderOptions options, int maxWidth )
    {
        // An error that the script throws arrives inside a TargetInvocationException
        var error = (exception as TargetInvocationException)?.InnerException ?? exception;
        var lines = $"{title}: {error.Message}".ReplaceLineEndings( "\n" ).Split( '\n' );

        if ( !isTerminal )
            return lines.SelectMany( Line );

        // The message of a SyntaxException ends with the line of the script and the ^
        var count = error is SyntaxException ? lines.Length - 2 : lines.Length;
        IRenderable message = new Text( string.Join( '\n', lines[..count] ), Red );
        var shown = message.Render( options, maxWidth ).Append( Segment.LineBreak );

        if ( count == lines.Length )
            return shown;

        var (source, caret) = Fit( lines[^2], lines[^1].Length - 1, maxWidth );
        return shown.Concat( Line( source ) ).Concat( Line( caret ) );
    }

    private static IEnumerable<Segment> Line( string text ) => [new Segment( text, Red ), Segment.LineBreak];

    private static (string Source, string Caret) Fit( string source, int caret, int width )
    {
        if ( Characters( source ).Sum( text => text == "\t" ? TabWidth : Cells( text ) ) < width )
            return (source, string.Concat( Characters( source[..caret] ).Select( text => text == "\t" ? text : new string( ' ', Cells( text ) ) ) ) + "^");

        // What stands before the ^, and what it stands under and after
        var before = Characters( source[..caret].Replace( '\t', ' ' ) );
        var after = Characters( source[caret..].Replace( '\t', ' ' ) );

        var cut = width > 4 * Cut.Length ? Cut : "";
        var free = width - 2 * cut.Length;
        var (left, right) = (before.Length, 0);

        // The ^ needs a cell of its own at the end of the line
        if ( after.Length == 0 )
            free--;

        while ( Take( after, right ) | Take( before, left - 1 ) )
        {
        }

        var start = (left > 0 ? cut : "") + string.Concat( before[left..] );
        var end = string.Concat( after[..right] ) + (right < after.Length ? cut : "");

        return (start + end, new string( ' ', Cells( start ) ) + "^");

        bool Take( string[] characters, int index )
        {
            if ( index < 0 || index >= characters.Length || Cells( characters[index] ) > free )
                return false;

            free -= Cells( characters[index] );

            if ( characters == after )
                right++;
            else
                left--;

            return true;
        }
    }

    // A character can be several chars, and a wide one takes two cells

    private static string[] Characters( string text )
    {
        var characters = new List<string>();

        for ( var all = StringInfo.GetTextElementEnumerator( text ); all.MoveNext(); )
            characters.Add( all.GetTextElement() );

        return [.. characters];
    }

    // The width of a text with a control character is negative, so each character is measured on its own
    private static int Cells( string text ) => Characters( text ).Sum( character => Math.Max( new Segment( character ).CellCount(), 0 ) );
}
