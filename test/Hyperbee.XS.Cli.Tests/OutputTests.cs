using System.Diagnostics;
using System.Text;
using Hyperbee.Xs.Cli.Commands;
using Spectre.Console;
using Spectre.Console.Testing;

namespace Hyperbee.XS.Cli.Tests;

/// <summary>
/// What the tool writes to a file or a pipe is read by other programs, so nothing is wrapped, drawn or colored.
/// </summary>
[TestClass]
[DoNotParallelize] // the commands write to one shared console
public class OutputTests
{
    private const string Long = "new string( (char) 97, 300 );";

    private TestConsole _console;
    private TestConsole _notes;
    private string _folder;

    [TestInitialize]
    public void Initialize()
    {
        _console = new TestConsole();
        _console.Profile.Width = 80;
        AnsiConsole.Console = _console;
        _notes = new TestConsole();
        _notes.Profile.Width = 80;
        Output.Notes = _notes;
        _folder = Directory.CreateTempSubdirectory( "xs-output-" ).FullName;
    }

    [TestCleanup]
    public void Cleanup()
    {
        Output.Notes = null;
        Directory.Delete( _folder, recursive: true );
    }

    private static IEnumerable<object[]> Results =>
        from command in new[] { "script", "file" }
        from result in new[]
        {
            (Long, new string( 'a', 300 )),
            ("\"[red]x[/] [/] [[1]] [nocolor]\";", "[red]x[/] [/] [[1]] [nocolor]"),
            ("\"a\\r\\nb\\n\\nc\\rd\\n\";", "a\r\nb\n\nc\rd\n"),
            ("\"  a   b \\t c   \";", "  a   b \t c   "),
            ("\"\u00e9 \u65e5\u672c \ud83d\ude00 {0}\";", "\u00e9 \u65e5\u672c \ud83d\ude00 {0}"),
            ("\"\";", ""),
            ("string s = null; s;", "null")
        }
        select new object[] { command, result.Item1, result.Item2 };

    [TestMethod]
    [DynamicData( nameof( Results ) )]
    public void AResult_ShouldBeWrittenAsItIs( string command, string script, string expected )
    {
        Assert.AreEqual( 0, Run( command, script ) );
        Assert.AreEqual( $"{expected}{Environment.NewLine}", _console.Output );
    }

    [TestMethod]
    [DataRow( "script" )]
    [DataRow( "file" )]
    public void AShownTree_ShouldBeWrittenAsItIs( string command )
    {
        Assert.AreEqual( 0, Run( command, $"var text = \"{new string( 'a', 300 )}\"; text;", show: true ) );

        var tree = Script.Show( $"var text = \"{new string( 'a', 300 )}\"; text;" );
        Assert.Contains( new string( 'a', 300 ), tree );
        Assert.AreEqual( $"{tree}{Environment.NewLine}", _console.Output );
    }

    [TestMethod]
    public void AWarning_ShouldBeOneLine()
    {
        Assert.AreEqual( 0, Run( "script", $"var {new string( 'x', 100 )} = 5; {new string( 'x', 100 )} == 5; 1;" ) );

        var lines = _notes.Output.ReplaceLineEndings( "\n" ).Split( '\n' );
        Assert.ContainsSingle( line => line.StartsWith( "Warning: (1 " ) && line.EndsWith( '.' ), lines, _notes.Output );
        Assert.AreEqual( $"1{Environment.NewLine}", _console.Output );
    }

    [TestMethod]
    public void Compile_ShouldWriteEachPathOnOneLine()
    {
        var file = Path.Combine( _folder, "script.xs" );
        File.WriteAllText( file, "1 + 2;" );
        _console.Profile.Width = 10;

        Assert.AreEqual( 0, new CompileCommand().Execute( null, new CompileCommand.Settings { ScriptFile = file, Output = Path.Combine( _folder, "out.dll" ) }, default ) );

        var lines = _console.Output.ReplaceLineEndings( "\n" ).Split( '\n' );
        Assert.ContainsSingle( line => line.StartsWith( "Using: " ) && line.EndsWith( ')' ), lines, _console.Output );
        Assert.ContainsSingle( line => line.StartsWith( "Result: " ) && line.Length > 8, lines, _console.Output );
    }

    [TestMethod]
    public void APackageMessage_ShouldBeOneLine()
    {
        new SpectreConsoleLogger().Log( NuGet.Common.LogLevel.Warning, $"[a] {new string( 'b', 200 )} {{0}}" );

        Assert.AreEqual( $"[a] {new string( 'b', 200 )} {{0}}{Environment.NewLine}", _notes.Output );
        Assert.AreEqual( "", _console.Output );
    }

    [TestMethod]
    [DataRow( "1 +;" )]
    [DataRow( "throw new Exception( \"no\" );" )]
    public void AnError_ShouldNotBeInTheResult( string script )
    {
        Assert.AreEqual( 1, Run( "script", script ) );
        Assert.AreEqual( 1, Run( "file", script ) );
        Assert.AreEqual( 1, new RunFileCommand().Execute( null, new RunFileCommand.Settings { ScriptFile = Path.Combine( _folder, "none.xs" ), Show = false }, default ) );

        Assert.AreEqual( "", _console.Output );
        Assert.Contains( "Error executing script: ", _notes.Output );
        Assert.EndsWith( $"Invalid file{Environment.NewLine}", _notes.Output );
    }

    [TestMethod]
    public void AMissingExtension_ShouldBeANote()
    {
        Assert.AreEqual( 0, new RunScriptCommand().Execute( null, new RunScriptCommand.Settings { Script = "1;", Show = false, Extensions = "Nope" }, default ) );

        Assert.AreEqual( $"1{Environment.NewLine}", _console.Output );
        Assert.Contains( "Warning: Could not find extension 'Nope'", _notes.Output );
    }

    [TestMethod]
    public void ATerminal_ShouldStillWrapAResult_AndDrawATree()
    {
        _console.Profile.Out = new TerminalOutput( _console.Profile.Out );

        Assert.AreEqual( 0, Run( "script", Long ) );
        Assert.StartsWith( "Result: ", _console.Output );
        Assert.Contains( $"\n{new string( 'a', 80 )}\n{new string( 'a', 80 )}\n", _console.Output.Replace( "\r", "" ) );

        Assert.AreEqual( 0, Run( "script", "1;", show: true ) );
        Assert.Contains( "\u2502 using System;", _console.Output );
    }

    // The tool itself, with its output in a pipe. GitHub's runners make the console library write color codes

    [TestMethod]
    [DataRow( "\"[red]a[/]\";", "[red]a[/]", 0 )]
    [DataRow( "1; Console.WriteLine( \"a\" ); 2;", "a|2", 0 )]
    [DataRow( "new List<Foo>();", "", 1 )]
    public void TheTool_ShouldWriteOnlyTheResult_ToAPipe( string script, string expected, int code )
    {
        var (output, error, exitCode) = RunTool( script );

        Assert.AreEqual( code, exitCode );
        Assert.AreEqual( expected, output.ReplaceLineEndings( "|" ).TrimEnd( '|' ) );
        Assert.DoesNotContain( "\u001b", output + error );
        Assert.StartsWith( "Loading Extensions...", error );
        Assert.AreEqual( code == 1, error.Contains( "Error executing script: " ), error );
    }

    [TestMethod]
    [DataRow( "Span<int> s = [1, 2]; s;" )]
    [DataRow( "\"abc\".AsSpan();" )]
    public void SpanResult_ShouldSayWhatToDo( string script )
    {
        var (output, error, exitCode) = RunTool( script );

        Assert.AreEqual( 1, exitCode );
        Assert.AreEqual( "", output );
        Assert.Contains( "Error executing script: The result of the script is a span, which can't be shown. Copy its items first, as in 'ToArray()'.", error );
    }

    private static (string Output, string Error, int ExitCode) RunTool( string script )
    {
        var start = new ProcessStartInfo( "dotnet", [typeof( RunFileCommand ).Assembly.Location, "run", "script", script] )
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding( false )
        };

        start.Environment["GITHUB_ACTIONS"] = "true";

        using var process = Process.Start( start );
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return (output, error.Result, process.ExitCode);
    }

    private int Run( string command, string script, bool show = false )
    {
        if ( command == "script" )
            return new RunScriptCommand().Execute( null, new RunScriptCommand.Settings { Script = script, Show = show }, default );

        var file = Path.Combine( _folder, "script.xs" );
        File.WriteAllText( file, script );

        return new RunFileCommand().Execute( null, new RunFileCommand.Settings { ScriptFile = file, Show = show }, default );
    }
}
