using System.Text;
using Spectre.Console;

namespace Hyperbee.XS.Cli.Tests;

internal sealed class TerminalOutput( IAnsiConsoleOutput output ) : IAnsiConsoleOutput
{
    public TextWriter Writer => output.Writer;
    public bool IsTerminal => true;
    public int Width => output.Width;
    public int Height => output.Height;
    public void SetEncoding( Encoding encoding ) => output.SetEncoding( encoding );
}
