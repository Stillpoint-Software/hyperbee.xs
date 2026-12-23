using System.Reflection;
using System.Runtime.Loader;
using Hyperbee.Xs.Cli.Commands;
using Hyperbee.XS;
using Spectre.Console;
using Spectre.Console.Testing;

namespace Hyperbee.XS.Cli.Tests;

[TestClass]
[DoNotParallelize] // the commands write to one shared console
public class CliTests
{
    private const string Loop = "var t = 0; for( var i = 0; i < 4; i++ ) { t += i; } t;";

    private TestConsole _console;
    private string _folder;

    [TestInitialize]
    public void Initialize()
    {
        _console = new TestConsole().Interactive();
        _console.Profile.Width = 200;
        AnsiConsole.Console = _console;
        _folder = Directory.CreateTempSubdirectory( "xs-cli-" ).FullName;
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete( _folder, recursive: true );

    private static XsConfig Config() => new RunSettings().CreateConfig();

    private static int Run( string script ) => new RunScriptCommand().Execute( null, new RunScriptCommand.Settings { Script = script, Show = false }, default );

    private int Compile( string script, string assemblyName = null, bool withOutput = true )
    {
        var file = Path.Combine( _folder, "script.xs" );
        File.WriteAllText( file, script );

        return new CompileCommand().Execute( null, new CompileCommand.Settings
        {
            ScriptFile = file,
            AssemblyName = assemblyName,
            Output = withOutput ? Path.Combine( _folder, "out.dll" ) : null
        }, default );
    }

    private object Invoke( string file )
    {
        var context = new AssemblyLoadContext( "test", isCollectible: true );
        using var stream = new MemoryStream( File.ReadAllBytes( Path.Combine( _folder, file ) ) );

        return context.LoadFromStream( stream ).GetType( "DynamicClass", true )!
            .GetMethod( "DynamicMethod", BindingFlags.Public | BindingFlags.Static )!.Invoke( null, null );
    }

    [TestMethod]
    [DataRow( "1 + 2;", "3" )]
    [DataRow( "12.50M;", "12.50" )]
    [DataRow( Loop, "6" )]
    [DataRow( "await async { 7; };", "7" )]
    [DataRow( "var t = 0; foreach( var x in enumerable { yield 1; yield 2; } ) { t += x; } t;", "3" )]
    [DataRow( "enumerable { yield 1; break; yield 2; }.Count();", "1" )]
    [DataRow( "var i = 0; while( i < 3 ) { i++; }", "null" )] // no result
    public void Script_ShouldRun( string script, string expected ) => Assert.AreEqual( expected, Script.Execute( script, Config() ) );

    [TestMethod]
    public void Run_ShouldSayWhatIsMissing_ForAnEnumerableWithNoYield()
    {
        Assert.AreEqual( 1, Run( "enumerable { 7; };" ) );
        Assert.Contains( "An enumerable block needs at least one yield.", _console.Output );
    }

    [TestMethod]
    public void Run_ShouldShowTheErrorThatTheScriptThrows()
    {
        Assert.AreEqual( 1, Run( "throw new Exception( \"from [the] script\" );" ) );
        Assert.Contains( "Error executing script: from [the] script", _console.Output );
    }

    [TestMethod]
    public void Repl_ShouldShowTheErrorThatTheScriptThrows()
    {
        foreach ( var line in new[] { "throw new Exception( \"from [the] script\" );", "run", "exit" } )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( "Error: from [the] script", _console.Output );
    }

    [TestMethod]
    [DataRow( "enumerable { yield 1; };" )]
    [DataRow( "var i = 0; while( i < 3 ) { i++; }" )]
    public void Script_ShouldShow( string script ) => Assert.Contains( "var expression = ", Script.Show( script, Config() ) );

    [TestMethod]
    [DataRow( null )]
    [DataRow( "Named" )]
    public void Compile_ShouldWriteAFileThatRuns( string assemblyName )
    {
        Assert.AreEqual( 0, Compile( "1 + 2;", assemblyName ), _console.Output );
        Assert.AreEqual( 3, Invoke( "out.dll" ) );
        Assert.AreEqual( assemblyName ?? "out", AssemblyName.GetAssemblyName( Path.Combine( _folder, "out.dll" ) ).Name );
    }

    [TestMethod]
    public void Compile_ShouldNameTheFileAfterTheScript_WithNoOutput()
    {
        Assert.AreEqual( 0, Compile( "1 + 2;", withOutput: false ), _console.Output );
        Assert.AreEqual( 3, Invoke( "script.dll" ) );
    }

    [TestMethod]
    [DataRow( "new List<int>() { 1, 2 };" )]
    [DataRow( "async { 7; };" )]
    [DataRow( Loop )]
    public void Compile_ShouldNotWriteAFileThatFails( string script )
    {
        Assert.AreEqual( 1, Compile( script ) );
        Assert.Contains( "This script can't be compiled to a file.", _console.Output );
        Assert.IsFalse( File.Exists( Path.Combine( _folder, "out.dll" ) ) );
    }

    [TestMethod]
    public void Repl_ShouldCarryOn_AfterAnErrorWithBrackets()
    {
        foreach ( var line in new[] { "var a = [/x];", "run", "1 + 2;", "run", "exit" } )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( "Error: Invalid expression.", _console.Output );
        Assert.Contains( "│ 3 ", _console.Output );
    }
}
