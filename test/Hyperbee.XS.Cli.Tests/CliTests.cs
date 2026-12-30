using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using Hyperbee.Xs.Cli.Commands;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Parlot.Fluent;
using Spectre.Console;
using Spectre.Console.Testing;
using static Parlot.Fluent.Parsers;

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
    [DataRow( "\"a\" + \"b\" + 1;", "ab1" )]
    [DataRow( Loop, "6" )]
    [DataRow( "await async { 7; };", "7" )]
    [DataRow( "var t = 0; foreach( var x in enumerable { yield 1; yield 2; } ) { t += x; } t;", "3" )]
    [DataRow( "enumerable { yield 1; break; yield 2; }.Count();", "1" )]
    [DataRow( "async { await Task.Delay( 20 ); 7; };", "7" )] // waits for the block
    [DataRow( "async { 7; };", "7" )]
    [DataRow( "async { await Task.Delay( 1 ); };", "null" )]
    [DataRow( "Task.CompletedTask;", "null" )]
    [DataRow( "Task.FromResult( 7 );", "7" )]
    [DataRow( "var i = 0; while( i < 3 ) { i++; }", "null" )] // no result
    [DataRow( "new List<int>() { 1, 2, 3 };", "[1, 2, 3]" )]
    [DataRow( "enumerable { yield 1; yield 2; };", "[1, 2]" )]
    [DataRow( "new string[] { \"a\", null };", "[\"a\", null]" )]
    [DataRow( "new List<int>();", "[]" )]
    [DataRow( "\"abc\";", "abc" )]
    [DataRow( "Enumerable.Range( 0, 1000 ).Take( 101 ).Count();", "101" )]
    public void Script_ShouldRun( string script, string expected ) => Assert.AreEqual( expected, Script.Execute( script, Config() ) );

    private const string Warning = "Warning: (1 1) This statement does nothing, because its value isn't used.";

    [TestMethod]
    public void Run_ShouldShowWarnings_AndTheResult()
    {
        Assert.AreEqual( 0, Run( "5; 6;" ) );
        Assert.Contains( Warning, _console.Output );
        Assert.Contains( "Result: 6", _console.Output );
    }

    [TestMethod]
    public void Run_ShouldShowNoWarning_ForAScriptWithoutOne()
    {
        Assert.AreEqual( 0, Run( Loop ) );
        Assert.DoesNotContain( "Warning", _console.Output );
    }

    [TestMethod]
    public void Show_ShouldShowWarnings()
    {
        Assert.Contains( "var expression", Script.Show( "5; 6;", Config() ) );
        Assert.Contains( Warning, _console.Output );
    }

    [TestMethod]
    public void Compile_ShouldShowWarnings_AndWriteTheFile()
    {
        Assert.AreEqual( 0, Compile( "5; 6;" ) );
        Assert.Contains( Warning, _console.Output );
        Assert.AreEqual( 6, Invoke( "out.dll" ) );
    }

    [TestMethod]
    public void Repl_ShouldShowWarnings_AndTheResult()
    {
        foreach ( var line in new[] { "5; 6;", "run", "exit" } )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( Warning, _console.Output );
        Assert.Contains( "6", _console.Output[_console.Output.IndexOf( "Result:" )..] );
    }

    [TestMethod]
    public void Repl_ShouldPrintWhatAnAsyncBlockChanged_AfterItsCommand()
    {
        foreach ( var line in new[]
        {
            "var x = 1; var go = new System.Threading.Tasks.TaskCompletionSource<int>(); async { var d = await go.Task; x = d; }; 0;", "run",
            "go.SetResult( 4321 ); 0;", "run", "print", "exit"
        } )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( "4321", _console.Output[_console.Output.IndexOf( "Name", StringComparison.Ordinal )..] );
    }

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
    public void AsyncBlock_ShouldReportItsResultAndItsError_EverywhereItRuns()
    {
        const string Fails = "async { await Task.Delay( 1 ); throw new Exception( \"from [the] block\" ); };";

        Assert.AreEqual( 1, Run( Fails ) );
        Assert.Contains( "Error executing script: from [the] block", _console.Output );

        foreach ( var line in new[] { "async { await Task.Delay( 1 ); 71; };", "run", Fails, "run", "exit" } )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( "│ 71 ", _console.Output );
        Assert.Contains( "Error: from [the] block", _console.Output );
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

    // A file from .NET 11 also loads on .NET 10, the oldest one that XS runs on

    [TestMethod]
    [DataRow( "1 + 2;" )]
    [DataRow( "new HashSet<int> { 1, 2 }.Sum() + new { A = 1 }.A;" )]
    public void Compile_ShouldNotNeedANewerVersionOfDotNet( string script )
    {
        Assert.AreEqual( 0, Compile( script ), _console.Output );

        using var file = new System.Reflection.PortableExecutable.PEReader( File.OpenRead( Path.Combine( _folder, "out.dll" ) ) );
        var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader( file );

        foreach ( var handle in metadata.AssemblyReferences )
        {
            var reference = metadata.GetAssemblyReference( handle );
            Assert.IsLessThanOrEqualTo( 10, reference.Version.Major, $"{metadata.GetString( reference.Name )} {reference.Version}" );
        }
    }

    [TestMethod]
    public void Compile_ShouldNameTheFileAfterTheScript_WithNoOutput()
    {
        Assert.AreEqual( 0, Compile( "1 + 2;", withOutput: false ), _console.Output );
        Assert.AreEqual( 3, Invoke( "script.dll" ) );
    }

    [TestMethod]
    [DataRow( Loop, 6 )]
    [DataRow( "var i = 0; while( i < 3 ) { i++; } i;", 3 )]
    [DataRow( "var i = 0; while( i < 3 ) { i++; }", null )] // no result
    [DataRow( "new List<int>() { 1, 2 }.Count;", 2 )]
    [DataRow( "var t = 0; foreach( var x in new List<int>() { 1, 2, 3 } ) { t += x; } t;", 6 )]
    [DataRow( "await async { 7; };", 7 )]
    [DataRow( "await async { var t = 0; for( var i = 0; i < 4; i++ ) { t += await Task.FromResult( i ); } t; };", 6 )]
    [DataRow( "enumerable { yield 1; yield 2; }.Sum();", 3 )]
    [DataRow( "var n = 3; enumerable { for( var i = 0; i < n; i++ ) { yield i; } }.Sum();", 3 )]
    [DataRow( "var k = 2; var f = ( int x ) => x + k; k = 5; f( 1 );", 6 )]
    [DataRow( "1 + try { throw new Exception( \"a\" ); 1; } catch( Exception e ) { e.Message.Length; };", 2 )]
    [DataRow( "12.50M.ToString();", "12.50" )]
    [DataRow( "\"a\" + \"b\" + 1;", "ab1" )]
    [DataRow( "var s = \"a\"; s += \"b\"; s += 1; s;", "ab1" )]
    [DataRow( "DayOfWeek.Friday.ToString();", "Friday" )]
    [DataRow( "int.MaxValue;", int.MaxValue )]
    [DataRow( "( 5 as object ) as? int;", 5 )]
    [DataRow( "int a, b; a = 3; b = 4; a * b;", 12 )]
    [DataRow( "var x = 1; `{x + 1} {x,3:D2} {{x}}`;", "2  01 {x}" )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch { r = 5; } r;", 5 )]
    [DataRow( "var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) when ( e.Message == \"x\" ) { r = 1; } catch ( Exception e ) when ( e.Message.Length == 3 ) { r = 2; } r;", 2 )]
    [DataRow( "var r = 0; try { throw new Exception( \"12\" ); } catch ( Exception e ) when ( int.TryParse( e.Message, out var n ) ) { r = n; } r;", 12 )]
    [DataRow( "await async { var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( e.Message == \"a\" ) { r = await Task.FromResult( 5 ); } r; };", 5 )]
    [DataRow( "var i = 0; for ( ; ; ) { i++; if ( i == 4 ) break; } i;", 4 )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( new[] { \"a\", \"b\" }.Any( x => x == e.Message ) ) { r = 5; } r;", 5 )]
    [DataRow( "var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; r = f(); } r;", 3 )]
    [DataRow( "enumerable { for ( var i = 1; ; i++ ) { if ( i > 3 ) break; yield i; } }.Sum();", 6 )]
    [DataRow( "var o = new { A = 1, B = \"x\" }; o.ToString();", "{ A = 1, B = x }" )]
    [DataRow( "new[] { 1, 2, 3 }.Select( x => new { x, Odd = x % 2 == 1 } ).GroupBy( p => new { p.Odd } ).Select( g => new { g.Key.Odd, Sum = g.Sum( p => p.x ) } ).First().ToString();", "{ Odd = True, Sum = 4 }" )]
    [DataRow( "await async { var o = new { A = await Task.FromResult( 40 ) }; await Task.Delay( 1 ); o.A + 2; };", 42 )]
    [DataRow( "int Fact( int n ) => n < 2 ? 1 : n * Fact( n - 1 ); Fact( 5 );", 120 )]
    [DataRow( "var r = Even( 4 ); bool Even( int n ) => n == 0 || Odd( n - 1 ); bool Odd( int n ) => n != 0 && Even( n - 1 ); r;", true )]
    [DataRow( "var l = [1, 2, 3]; l is [1, .., var last] ? last : 0;", 3 )]
    [DataRow( "int[] a = [1, .. [2, 3], 4]; a.Length;", 4 )]
    [DataRow( "var t = ( id: 40, n: 2 ); var ( a, b ) = t; ( a, b ) = ( b, a ); a * 100 + b + t.id;", 280 )]
    [DataRow( "( 1, \"a\" ) is ( > 0, \"a\" ) ? 5 : 6;", 5 )]
    [DataRow( "var fs = new List<Func<int>>(); foreach ( var x in new[] { 1, 2, 3 } ) { fs.Add( () => x ); } fs[0]() * 100 + fs[1]() * 10 + fs[2]();", 123 )]
    [DataRow( "await async { var fs = new List<Func<int>>(); foreach ( var x in new[] { 1, 2, 3 } ) { await Task.Yield(); fs.Add( () => x ); await Task.Yield(); } fs[0]() * 100 + fs[1]() * 10 + fs[2](); };", 123 )]
    [DataRow( "var fs = enumerable { foreach ( var x in new[] { 1, 2, 3 } ) { Func<int> f = () => x; yield f; } }.ToList(); fs[0]() * 100 + fs[1]() * 10 + fs[2]();", 123 )]
    [DataRow( "var i = 5; var t = async { var s = 0; for ( i = 0; i < 3; i++ ) { await Task.Yield(); s += i; } return s; }; t.Result * 10 + i;", 33 )]
    [DataRow( "await async { var s = 0; foreach ( var x in new[] { 1, 2 } ) { s += await Task.FromResult( x ); } foreach ( var x in new[] { 3, 4 } ) { s += await Task.FromResult( x ); } s; };", 10 )]
    [DataRow( "await async { var s = 0; for ( var i = 0; i < 3; i++ ) { await Task.Yield(); s += i; } for ( var i = 0; i < 4; i++ ) { await Task.Yield(); s += i; } s; };", 9 )]
    [DataRow( "enumerable { for ( var i = 0; i < 3; i++ ) { yield i; } for ( var i = 5; i < 7; i++ ) { yield i; } }.Sum();", 14 )]
    [DataRow( "enumerable { foreach ( var x in new[] { 1, 2 } ) { yield x; } foreach ( var x in new[] { 3, 4 } ) { yield x; } }.Sum();", 10 )]
    [DataRow( "await async { var s = 0; if ( s == 0 ) { var y = await Task.FromResult( 1 ); s += y; } if ( s == 1 ) { var y = await Task.FromResult( 2 ); s += y; } s; };", 3 )]
    [DataRow( "void Set( ref int x ) { x += 2; } bool Try( string s, out int n ) { n = s.Length; return true; } var f = ( in int x ) => x * 2; var a = 40; Set( ref a ); Try( \"abc\", out var n ); a + n + f( a );", 129 )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, h: 8, 9 ); t.h = 10; t.h + t.Item9;", 19 )]
    public void Compile_ShouldSaveWhatRunRuns( string script, object expected )
    {
        Assert.AreEqual( 0, Compile( script ), _console.Output );
        Assert.AreEqual( expected, Invoke( "out.dll" ) );
        Assert.AreEqual( expected?.ToString() ?? "null", Script.Execute( script, Config() ) );
    }

    [TestMethod]
    public void Compile_ShouldNotSayThatAFileNeedsItself()
    {
        Assert.AreEqual( 0, Compile( "new { A = 1 }.A;" ), _console.Output );
        Assert.IsFalse( _console.Output.Contains( "Needs when it runs" ), _console.Output );
    }

    [TestMethod]
    public async Task Compile_ShouldSaveAScriptThatReturnsATaskOrASequence()
    {
        // The result has a generic type, which the saved method must declare

        Assert.AreEqual( 0, Compile( "async { await Task.Delay( 1 ); 7; };" ), _console.Output );
        Assert.AreEqual( 7, await (Task<int>) Invoke( "out.dll" ) );

        Assert.AreEqual( 0, Compile( "enumerable { yield 1; yield 2; };" ), _console.Output );
        CollectionAssert.AreEqual( new[] { 1, 2 }, ((IEnumerable<int>) Invoke( "out.dll" )).ToArray() );

        Assert.AreEqual( 0, Compile( "new List<int>() { 1, 2 };" ), _console.Output );
        CollectionAssert.AreEqual( new[] { 1, 2 }, (List<int>) Invoke( "out.dll" ) );
    }

    [TestMethod]
    [DataRow( "async { 7; };", true )]
    [DataRow( "enumerable { yield 1; };", true )]
    [DataRow( Loop, false )]
    public void Compile_ShouldSayWhatTheFileNeeds( string script, bool needsExpressions )
    {
        Assert.AreEqual( 0, Compile( script ), _console.Output );
        Assert.AreEqual( needsExpressions, _console.Output.Contains( "Needs when it runs: Hyperbee.Expressions" ), _console.Output );
    }

    [TestMethod]
    public void Compile_ShouldNotWriteAFile_ForAnObjectThatIsOnlyInMemory()
    {
        var config = new XsConfig( TypeResolver.Create( typeof( object ).Assembly ) ) { Extensions = [new InMemoryConstant()] };
        var file = Path.Combine( _folder, "out.dll" );

        var error = Assert.ThrowsExactly<NotSupportedException>( () => Script.Compile( "inmemory;", null, file, config: config ) );

        Assert.Contains( "This script can't be compiled to a file. A constant of type", error.Message );
        Assert.IsFalse( File.Exists( file ) );
    }

    [TestMethod]
    public void Repl_ShouldShowTheItemsOfAList()
    {
        foreach ( var line in new[] { "return 5;", "run", "var text = \"[/x]\"; var list = new List<int>() { 1, 2 }; list;", "run", "print", "exit" } )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.DoesNotContain( "Mismatched return types", _console.Output );
        Assert.Contains( "│ [1, 2] ", _console.Output );
        Assert.Contains( "│ list │ [1, 2] ", _console.Output );
        Assert.Contains( "│ text │ [/x] ", _console.Output );
    }

    [TestMethod]
    [Timeout( 30_000 )]
    public void Repl_ShouldStop_WhenThereIsNoTerminal()
    {
        // It repeated an error without end

        _console.Profile.Capabilities.Interactive = false;

        Assert.AreEqual( 1, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( "needs a terminal", _console.Output );
    }

    [TestMethod]
    [DataRow( "var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; r = f() + 480; } r;", "483" )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( new[] { \"a\" }.Contains( e.Message ) ) { r = 484; } r;", "484" )]
    [DataRow( "int a, b; a = 480; b = 5; `<{a + b}>`;", "<485>" )]
    [DataRow( "var i = 480; for ( ; ; ) { i++; if ( i == 486 ) break; } i;", "486" )]
    [DataRow( "var fs = new List<Func<int>>(); foreach ( var x in new[] { 1, 2, 3 } ) { fs.Add( () => x ); } fs[0]() * 100 + fs[1]() * 10 + fs[2]();", "123" )]
    [DataRow( "await async { var fs = new List<Func<int>>(); foreach ( var x in new[] { 1, 2, 3 } ) { await Task.Yield(); fs.Add( () => x ); } fs[0]() * 100 + fs[1]() * 10 + fs[2](); };", "123" )]
    [DataRow( "var fs = enumerable { foreach ( var x in new[] { 1, 2, 3 } ) { Func<int> f = () => x; yield f; } }.ToList(); fs[0]() * 100 + fs[1]() * 10 + fs[2]();", "123" )]
    [DataRow( "var i = 5; var t = async { var s = 0; for ( i = 0; i < 3; i++ ) { await Task.Yield(); s += i; } return s; }; t.Result * 10 + i;", "33" )]
    public void Repl_ShouldRunTheNewSyntax( string script, string expected )
    {
        _console.Input.PushTextWithEnter( script );
        _console.Input.PushTextWithEnter( "run" );
        _console.Input.PushTextWithEnter( "exit" );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( $"│ {expected} ", _console.Output );
    }

    [TestMethod]
    [DataRow( "try { 1; } catch ( int x ) { 2; }", "'int' is not an exception", "(1 20)" )]
    [DataRow( "int a, a;", "The name 'a' is already declared", "(1 8)" )]
    [DataRow( "for ( ; 5; ) { }", "A condition needs a 'bool'", "(1 9)" )]
    [DataRow( "var x = 5; x.Foo;", "'Foo' not found", "(1 14)" )]
    public void Commands_ShouldShowTheMistake_AndWhereItIs( string script, string message, string place )
    {
        Assert.AreEqual( 1, Run( script ) );
        AssertShown();

        Assert.AreEqual( 1, Compile( script ) );
        AssertShown();
        Assert.IsFalse( File.Exists( Path.Combine( _folder, "out.dll" ) ) );

        foreach ( var line in new[] { script, "run", "1 + 2;", "run", "exit" } )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( "│ 3 ", _console.Output );
        AssertShown();

        void AssertShown()
        {
            var column = int.Parse( place[3..^1] );
            Assert.Contains( message, _console.Output );
            Assert.Contains( $"{place}\n{script}\n{new string( ' ', column - 1 )}^", _console.Output.ReplaceLineEndings( "\n" ) );

            _console = new TestConsole().Interactive();
            _console.Profile.Width = 200;
            AnsiConsole.Console = _console;
        }
    }

    [TestMethod]
    public void Options_ShouldAllHaveHelp()
    {
        var options = typeof( ReplCommand ).Assembly.GetTypes()
            .Where( type => type.IsAssignableTo( typeof( Spectre.Console.Cli.CommandSettings ) ) )
            .SelectMany( type => type.GetProperties() )
            .Where( property => property.GetCustomAttributes( true ).Any( attribute => attribute is Spectre.Console.Cli.CommandOptionAttribute or Spectre.Console.Cli.CommandArgumentAttribute ) )
            .ToArray();

        Assert.IsGreaterThan( 5, options.Length );

        foreach ( var option in options )
            Assert.IsNotNull( Attribute.GetCustomAttribute( option, typeof( System.ComponentModel.DescriptionAttribute ) ), option.Name );
    }

    [TestMethod]
    [DataRow( "fs = new List<Func<int>>();", "foreach ( var x in new[] { 1, 2, 3 } ) { fs.Add( () => x ); }", "fs[0]() * 100 + fs[1]() * 10 + fs[2]();", "123" )]
    [DataRow( "i = 5;", "t = async { var s = 0; for ( i = 0; i < 3; i++ ) { await Task.Yield(); s += i; } return s; }; t.Wait();", "t.Result * 10 + i;", "33" )]
    [DataRow( "i = 5;", "t = async { var s = 0; for ( var i = 0; i < 3; i++ ) { await Task.Yield(); s += i; } return s; };", "t.Result * 10 + i;", "35" )]
    public void Repl_ShouldKeepLoopVariablesApart_BetweenCommands( string first, string second, string third, string expected )
    {
        foreach ( var command in new[] { "var " + first, second.StartsWith( 't' ) ? "var " + second : second, third } )
        {
            _console.Input.PushTextWithEnter( command );
            _console.Input.PushTextWithEnter( "run" );
        }

        _console.Input.PushTextWithEnter( "exit" );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( $"│ {expected} ", _console.Output );
    }

    [TestMethod]
    [DataRow( "int total = \"a\";", 1 )]
    [DataRow( "Math.Max( 1, 2 ) is \"a\";", 21 )]
    [DataRow( "int F( int a ) => a; F( 1, 2 );", 28 )]
    [DataRow( "foreach ( var x in 1 ) { }", 20 )]
    [DataRow( "new List<Foo>();", 10 )]
    [DataRow( "1 ? 2 : 3;", 1 )]
    public void AnError_ShouldShowThePlaceOfTheMistake( string script, int column )
    {
        var place = $"(1 {column})\n{script}\n{new string( ' ', column - 1 )}^";

        Assert.AreEqual( 1, Run( script ) );
        Assert.Contains( place, Shown() );

        var length = Shown().Length;

        foreach ( var line in new[] { script, "run", "exit" } )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( place, Shown()[length..] );

        string Shown() => string.Join( "\n", _console.Output.Replace( "\r", "" ).Split( '\n' ).Select( line => line.TrimEnd() ) );
    }

    // In the prompt, each line is entered on its own. It completes at a tab, so a tab can't be entered

    [TestMethod]
    [DataRow( "if ( true ) {", "(1 14)\nif ( true ) {\n             ^" )]
    [DataRow( "1;\nif ( true ) {\n\n", "(2 14)\nif ( true ) {\n             ^" )]
    [DataRow( "var x = 1\nvar y = 2;", "(1 10)\nvar x = 1\n         ^" )]
    [DataRow( "1;\r\nvar x = 1\r\nvar y = 2;", "(2 10)\nvar x = 1\n         ^" )]
    [DataRow( "if ( true ) {\n\tvar x = 1\n\tvar y = 2;\n}", "(2 11)\n\tvar x = 1\n\t         ^" )]
    public void AnError_ShouldShowTheEndOfTheLine( string script, string place )
    {
        Assert.AreEqual( 1, Run( script ) );
        Assert.Contains( place, _console.Output.Replace( "\r", "" ) );

        if ( script.Contains( '\t' ) )
            return;

        var length = _console.Output.Length;

        foreach ( var line in script.Replace( "\r", "" ).Split( '\n' ).Append( "run" ).Append( "exit" ) )
            _console.Input.PushTextWithEnter( line );

        Assert.AreEqual( 0, new ReplCommand().Execute( null, new ReplCommand.Settings(), default ) );
        Assert.Contains( place, _console.Output[length..].Replace( "\r", "" ) );
    }

    // The place is the F of Foo, and after the { at the end of a line

    private static IEnumerable<object[]> LongLines =>
        from command in new[] { "script", "file", "compile", "prompt" }
        from width in new[] { 200, 80, 20, 8, 3 }
        from line in new[]
        {
            $"new List<Foo>(); var a = \"{new string( 'a', 300 )}\";",
            $"var a = \"{new string( 'a', 300 )}\"; new List<Foo>(); var b = \"{new string( 'b', 300 )}\";",
            $"var a = \"{new string( 'a', 20_000 )}\"; new List<Foo>();",
            $"var a = \"{new string( '\u65e5', 300 )}\"; new List<Foo>(); var b = \"{new string( '\u65e5', 300 )}\";",
            $"var a = \"{new string( 'a', 300 )}\"; if ( true ) {{"
        }
        select new object[] { command, width, line };

    [TestMethod]
    [DynamicData( nameof( LongLines ) )]
    public void AnError_ShouldShowThePartOfTheLineAroundIt_InATerminal( string command, int width, string line )
    {
        _console.Profile.Out = new TerminalOutput( _console.Profile.Out );
        _console.Profile.Width = width;

        var (source, caret) = ShowError( command, line );
        var cells = Cells( source );

        Assert.IsLessThanOrEqualTo( width, cells.Length, source );
        Assert.IsLessThan( width, caret, source );

        if ( line.EndsWith( '{' ) )
        {
            Assert.AreEqual( cells.Length, caret );
            Assert.EndsWith( "{", cells );
        }
        else
        {
            Assert.AreEqual( 'F', cells[caret] );
        }

        if ( width == 80 )
            Assert.Contains( line.EndsWith( '{' ) ? "if ( true ) {" : "new List<Foo>();", source );

        // One place for each cell of the console, where a wide character has two
        static string Cells( string text ) => string.Concat( text.Select( character => character > 0xff ? "ww" : character.ToString() ) );
    }

    [TestMethod]
    [DataRow( "script" )]
    [DataRow( "file" )]
    [DataRow( "compile" )]
    public void AnError_ShouldShowTheWholeLine_InAFileOrAPipe( string command )
    {
        var line = $"var a = \"{new string( 'a', 300 )}\"; new List<Foo>(); var b = \"{new string( 'b', 300 )}\";";
        _console.Profile.Width = 80;

        var (source, caret) = ShowError( command, line );

        Assert.AreEqual( line, source );
        Assert.AreEqual( line.IndexOf( "Foo", StringComparison.Ordinal ), caret );
    }

    [TestMethod]
    public void AnError_ShouldKeepAShortLineWithTabs_InATerminal()
    {
        _console.Profile.Out = new TerminalOutput( _console.Profile.Out );
        _console.Profile.Width = 40;

        Assert.AreEqual( 1, Run( "\tnew List<Foo>();" ) );
        Assert.Contains( "\tnew List<Foo>();\n\t         ^", _console.Output.Replace( "\r", "" ) );
    }

    [TestMethod]
    public void AnError_ShouldShowThePlace_InALongLineWithTabs()
    {
        _console.Profile.Out = new TerminalOutput( _console.Profile.Out );
        _console.Profile.Width = 40;

        var (source, caret) = ShowError( "script", $"\t\tvar a = \"{new string( 'a', 100 )}\";\tnew List<Foo>();" );

        Assert.DoesNotContain( "\t", source );
        Assert.AreEqual( 'F', source[caret] );
    }

    // The line of the script that the command shows, and where its ^ is
    private (string Source, int Caret) ShowError( string command, string script )
    {
        var file = Path.Combine( _folder, "script.xs" );
        File.WriteAllText( file, script );

        if ( command == "prompt" )
        {
            // PushText takes no character above 0xff
            foreach ( var character in script )
                _console.Input.PushKey( new ConsoleKeyInfo( character, ConsoleKey.None, false, false, false ) );

            foreach ( var entered in new[] { "", "run", "exit" } )
                _console.Input.PushTextWithEnter( entered );
        }

        var result = command switch
        {
            "script" => Run( script ),
            "file" => new RunFileCommand().Execute( null, new RunFileCommand.Settings { ScriptFile = file, Show = false }, default ),
            "compile" => Compile( script ),
            _ => 1 + new ReplCommand().Execute( null, new ReplCommand.Settings(), default )
        };

        Assert.AreEqual( 1, result );

        var shown = _console.Output.Replace( "\r", "" ).Split( '\n' );
        var at = Array.FindLastIndex( shown, text => text.TrimEnd().EndsWith( '^' ) && text.Trim() == "^" );
        Assert.IsGreaterThan( 0, at, _console.Output );

        return (shown[at - 1].TrimEnd(), shown[at].IndexOf( '^' ));
    }

    private sealed class TerminalOutput( IAnsiConsoleOutput output ) : IAnsiConsoleOutput
    {
        public TextWriter Writer => output.Writer;
        public bool IsTerminal => true;
        public int Width => output.Width;
        public int Height => output.Height;
        public void SetEncoding( System.Text.Encoding encoding ) => output.SetEncoding( encoding );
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

public class InMemoryConstant : IParseExtension
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "inmemory";

    public Parser<Expression> CreateParser( ExtensionBinder binder ) =>
        Always().AndSkip( Terms.Char( ';' ) ).Then<Expression>( static ( _, _ ) => Expression.Constant( new List<int>() ) );
}
