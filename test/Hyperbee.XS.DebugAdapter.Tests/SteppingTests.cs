using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

[TestClass]
public class SteppingTests
{
    private const string Calls = """
        var twice = ( int x ) => {
            var y = x * 2;
            return y;
        };
        var next = ( int x ) => {
            var z = twice( x );
            return z + 1;
        };
        var a = next( 5 );
        a = next( a );
        a;
        """;

    // Breakpoints

    [TestMethod]
    public async Task Breakpoint_ShouldStop_EachTime()
    {
        await using var client = await DebugClient.Start( Calls, [3] );

        Assert.AreEqual( "twice 3 < next 6 < (script) 9", await client.WaitForStop( "breakpoint" ) );
        await client.Continue();
        Assert.AreEqual( "twice 3 < next 6 < (script) 10", await client.WaitForStop( "breakpoint" ) );
        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 23\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Breakpoint_ShouldMove_ToTheNextStatement()
    {
        await using var client = new DebugClient( "\n// one\nvar x =\n    1 +\n    2;\n\nx;\n\n// end" );
        await client.Launch();

        var placed = (await client.SetBreakpoints( 1, 3, 4, 7, 8 ))["breakpoints"]!.AsArray();

        Assert.AreEqual( "3,3,7,7,", string.Join( ",", placed.Select( item => item["line"]?.ToString() ) ) );
        Assert.AreEqual( "true,true,true,true,false", string.Join( ",", placed.Select( item => item["verified"]!.ToJsonString() ) ) );
        Assert.AreEqual( "No statement starts here or below.", (string) placed[4]["message"] );

        await client.Request( "configurationDone" );

        // Two breakpoints on one statement stop once

        var stop = await client.Wait( "stopped" );
        Assert.HasCount( 2, stop["hitBreakpointIds"]!.AsArray() );
        await client.Continue();
        Assert.AreEqual( "(script) 7", await client.WaitForStop() );
        await client.Continue();
        await client.WaitForEnd();
    }

    [TestMethod]
    public async Task Breakpoint_ShouldStopOnce_WhereStatementsShareALine()
    {
        await using var client = new DebugClient( "var x = 1; x = 2; x = 3;\nx;" );
        await client.Launch();
        await client.SetBreakpoints( 1 );
        await client.Request( "configurationDone" );

        await client.WaitForStop( "breakpoint" );
        await client.SetBreakpoints( client.Program, [new JsonObject { ["line"] = 1, ["column"] = 15 }] );
        await client.Continue();
        await client.WaitForStop( "breakpoint" );

        Assert.AreEqual( "2", await client.Evaluate( "x" ) ); // before x = 3
        await client.Continue();
        await client.WaitForEnd();
    }

    [TestMethod]
    public async Task Breakpoint_ShouldBeRefused_InAnotherFile()
    {
        await using var client = new DebugClient( "1;" );
        await client.Launch();

        var placed = await client.SetBreakpoints( Path.Combine( client.Folder, "other.xs" ), [new JsonObject { ["line"] = 1 }] );

        Assert.IsFalse( (bool) placed["breakpoints"]![0]!["verified"] );
    }

    [TestMethod]
    public async Task Breakpoint_ShouldBeFound_WhenTheDriveIsWrittenInAnotherWay()
    {
        if ( !OperatingSystem.IsWindows() )
            return;

        await using var client = new DebugClient( "1;" );
        await client.Launch();

        var path = char.IsUpper( client.Program[0] ) ? char.ToLower( client.Program[0] ) + client.Program[1..] : char.ToUpper( client.Program[0] ) + client.Program[1..];
        var placed = await client.SetBreakpoints( path.Replace( '\\', '/' ), [new JsonObject { ["line"] = 1 }] );

        Assert.IsTrue( (bool) placed["breakpoints"]![0]!["verified"] );
    }

    [TestMethod]
    public async Task Breakpoints_ShouldChange_WhileTheScriptRuns()
    {
        await using var client = await DebugClient.Start( "var go = true;\nwhile ( go ) {\n    Task.Delay( 1 ).Wait();\n}\ngo;" );

        await client.SetBreakpoints( 3 );
        Assert.AreEqual( "(script) 3", await client.WaitForStop( "breakpoint" ) );

        await client.SetBreakpoints();
        await client.Evaluate( "go = false", "repl" );
        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: False\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Lines_ShouldStartAtZero_WhenTheClientCountsSo()
    {
        await using var client = new DebugClient( "1;\n2;\n3;" );

        await client.Request( "initialize", new JsonObject { ["linesStartAt1"] = false, ["columnsStartAt1"] = false } );
        await client.Request( "launch", new JsonObject { ["program"] = client.Program } );
        await client.Wait( "initialized" );

        var placed = await client.SetBreakpoints( client.Program, [new JsonObject { ["line"] = 1, ["column"] = 0 }] );
        await client.Request( "configurationDone" );

        Assert.AreEqual( 1, (int) placed["breakpoints"]![0]!["line"] );
        Assert.AreEqual( 0, (int) placed["breakpoints"]![0]!["column"] );
        Assert.AreEqual( "(script) 1", await client.WaitForStop( "breakpoint" ) );
    }

    [TestMethod]
    public async Task Breakpoint_ShouldMove_AsTheDocumentationSays()
    {
        var page = File.ReadAllText( Path.Combine( FindRoot(), "docs", "site", "vscode.md" ) ).ReplaceLineEndings( "\n" );
        var start = page.IndexOf( "```xs\n", StringComparison.Ordinal ) + 6;

        await using var client = new DebugClient( page[start..page.IndexOf( "```", start, StringComparison.Ordinal )] );
        await client.Launch();

        var placed = (await client.SetBreakpoints( 3, 5 ))["breakpoints"]!.AsArray();
        Assert.AreEqual( "4,6", string.Join( ",", placed.Select( item => item["line"]?.ToString() ) ) );

        await client.Request( "configurationDone" );
        Assert.AreEqual( "(script) 4", await client.WaitForStop( "breakpoint" ) );
        await client.Continue();
        Assert.AreEqual( "(script) 6", await client.WaitForStop( "breakpoint" ) );
        Assert.AreEqual( "40", await client.Evaluate( "price * 2" ) );
        Assert.AreEqual( "220", await client.Evaluate( "prices.Sum()" ) );
        Assert.AreEqual( "5", await client.Evaluate( "total = 5", "repl" ) );
        Assert.AreEqual( "0", await client.Evaluate( "total = 0", "repl" ) );
        await client.SetBreakpoints();
        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 200\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Debug_ShouldStop_BesideBreakpoints()
    {
        await using var client = await DebugClient.Start( "var x = 1;\ndebug( x == 2 );\ndebug( x == 1 );\nx;\nx;", [4] );

        var stop = await client.Wait( "stopped" );
        Assert.AreEqual( "Paused on debug()", (string) stop["description"] );
        Assert.AreEqual( "(script) 3", await client.Calls() );
        await client.Continue();
        Assert.AreEqual( "(script) 4", await client.WaitForStop( "breakpoint" ) );
        await client.Continue();
        await client.WaitForEnd();
    }

    [TestMethod]
    public async Task Debug_ShouldStopOnce_AfterAStep()
    {
        await using var client = await DebugClient.Start( "1;\ndebug();\n3;", [1] );

        await client.WaitForStop();
        Assert.AreEqual( "(script) 2", await client.Step( "next" ) );
        await client.Continue();
        await client.WaitForEnd();
    }

    [TestMethod]
    public async Task StopOnEntry_ShouldStopAtTheFirstStatement()
    {
        await using var client = await DebugClient.Start( "// one\nvar x = 1;\nx;", settings: new JsonObject { ["stopOnEntry"] = true } );

        Assert.AreEqual( "(script) 2", await client.WaitForStop( "entry" ) );
        await client.Continue();
        await client.WaitForEnd();
    }

    // Steps

    [TestMethod]
    public async Task Steps_ShouldFollowTheCalls()
    {
        await using var client = await DebugClient.Start( Calls, [9] );

        Assert.AreEqual( "(script) 9", await client.WaitForStop() );
        Assert.AreEqual( "next 6 < (script) 9", await client.Step( "stepIn" ) );
        Assert.AreEqual( "next 7 < (script) 9", await client.Step( "next" ) );
        Assert.AreEqual( "(script) 10", await client.Step( "next" ) ); // back to the caller
        Assert.AreEqual( "next 6 < (script) 10", await client.Step( "stepIn" ) );
        Assert.AreEqual( "twice 2 < next 6 < (script) 10", await client.Step( "stepIn" ) );
        Assert.AreEqual( "next 7 < (script) 10", await client.Step( "stepOut" ) );
        Assert.AreEqual( "(script) 11", await client.Step( "stepOut" ) );

        await client.Request( "next", new JsonObject { ["threadId"] = 1 } );
        await client.WaitForEnd();
    }

    [TestMethod]
    public async Task Steps_ShouldStayInTheirCall_WhenAFunctionCallsItself()
    {
        const string script = """
            Func<int, int> sum = null;
            sum = n => {
                if ( n == 0 ) { return 0; }
                var rest = sum( n - 1 );
                return rest + n;
            };
            sum( 3 );
            """;

        await using var client = await DebugClient.Start( script, [4] );

        Assert.AreEqual( "sum 4 < (script) 7", await client.WaitForStop() );
        await client.SetBreakpoints();
        Assert.AreEqual( "sum 5 < (script) 7", await client.Step( "next" ) );
        Assert.AreEqual( "3", await client.Evaluate( "rest" ) );
        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 6\n", client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( "next", "var e = enumerable {\n    yield 1;\n    yield 2;\n};\nvar s = 0;\nforeach ( var x in e ) {\n    s += x;\n}\ns;", "1,5,6,2,7,3,7,9" )]
    [DataRow( "next", "using var m = new System.IO.MemoryStream();\nvar x = m.Length;\nusing ( var n = new System.IO.MemoryStream() ) {\n    x = 5;\n}\nx;", "1,2,3,4,6" )]
    [DataRow( "next", "var x = 2;\nswitch ( x ) {\n    case 1: x = 5; break;\n    case 2:\n        x = 6;\n        break;\n}\ntry {\n    throw new Exception( \"a\" );\n} catch ( Exception e ) {\n    x = 7;\n} finally {\n    x++;\n}\nx;", "1,2,5,6,8,9,10,11,12,13,15" )]
    [DataRow( "next", "var x = 0;\nagain:\nx++;\nif ( x < 2 ) goto again;\nx;", "1,3,4,4,3,4,5" )]
    [DataRow( "stepIn", "var l = new int[] { 1, 2 }.Select( ( int x ) => {\n    var y = x * 2;\n    return y;\n} ).ToArray();\nl.Length;", "1,(function) 2,(function) 3,(function) 2,(function) 3,5" )]
    [DataRow( "next", "var l = new int[] { 1, 2 }.Select( ( int x ) => {\n    var y = x * 2;\n    return y;\n} ).ToArray();\nl.Length;", "1,5" )]
    [DataRow( "stepOut", "var f = () => {\n    1;\n    return 2;\n};\nf();", "1" )] // nothing called the script, so it runs to its end
    public async Task Steps_ShouldFollowTheStatements( string command, string script, string expected )
    {
        await using var client = await DebugClient.Start( script, settings: new JsonObject { ["stopOnEntry"] = true } );

        var places = new List<string> { await client.WaitForStop( "entry" ) };

        while ( places.Count < expected.Split( ',' ).Length )
            places.Add( await client.Step( command ) );

        Assert.AreEqual( expected, string.Join( ",", places.Select( place => place.Split( " < " )[0].Replace( "(script) ", "" ) ) ) );

        await client.Request( command, new JsonObject { ["threadId"] = 1 } );
        Assert.AreEqual( 0, await client.WaitForEnd() );
    }

    [TestMethod]
    public async Task Recursion_ShouldShowEachCall()
    {
        await using var client = await DebugClient.Start( "Func<int, int> down = null;\ndown = n => {\n    if ( n > 0 ) { return down( n - 1 ); }\n    return 0;\n};\ndown( 3 );", [4] );

        Assert.AreEqual( "down 4 < down 3 < down 3 < down 3 < (script) 6", await client.WaitForStop() );

        var part = await client.Request( "stackTrace", new JsonObject { ["threadId"] = 1, ["startFrame"] = 1, ["levels"] = 2 } );
        Assert.HasCount( 2, part["stackFrames"]!.AsArray() );
        Assert.AreEqual( 5, (int) part["totalFrames"] );
    }

    [TestMethod]
    public async Task Step_ShouldStop_AtABreakpointOnTheWay()
    {
        await using var client = await DebugClient.Start( Calls, [9, 2] );

        await client.WaitForStop();
        await client.Request( "next", new JsonObject { ["threadId"] = 1 } );
        Assert.AreEqual( "twice 2 < next 6 < (script) 9", await client.WaitForStop( "breakpoint" ) );

        // The step is over, so the script does not stop at line 10

        await client.SetBreakpoints( 11 );
        await client.Continue();
        Assert.AreEqual( "(script) 11", await client.WaitForStop( "breakpoint" ) );
    }

    [TestMethod]
    public async Task Step_ShouldBeFast_OverCodeThatRunsLong()
    {
        await using var client = await DebugClient.Start( "var work = () => {\n    var t = 0L;\n    for ( var i = 0; i < 1000000; i++ ) {\n        t += i;\n    }\n    return t;\n};\nvar r = work();\nr;", [8] );
        await client.WaitForStop();

        var clock = Stopwatch.StartNew();
        Assert.AreEqual( "(script) 9", await client.Step( "next" ) );

        Assert.IsLessThan( 20_000, clock.ElapsedMilliseconds );
        Assert.AreEqual( "499999500000", await client.Evaluate( "r" ) );
    }

    [TestMethod]
    public async Task Pause_ShouldStopARunningScript()
    {
        await using var client = await DebugClient.Start( "var n = 0;\nwhile ( n >= 0 ) {\n    n = ( n + 1 ) % 1000;\n}\nn;", [3] );

        // It runs for sure after this
        await client.WaitForStop( "breakpoint" );
        await client.SetBreakpoints();
        await client.Continue();

        await client.Request( "pause", new JsonObject { ["threadId"] = 1 } );
        Assert.Contains( "(script) ", await client.WaitForStop( "pause" ) );
        await client.Evaluate( "n = -5", "repl" );
        await client.Continue();
        await client.WaitForEnd();
    }

    // Async

    [TestMethod]
    public async Task Steps_ShouldFollowAsyncCode()
    {
        const string script = """
            var f = ( int x ) => async {
                await Task.Delay( 20 );
                var y = x + 1;
                y;
            };
            async {
                var a = await f( 1 );
                a = await f( a );
                a;
            };
            """;

        await using var client = await DebugClient.Start( script, [7] );

        Assert.AreEqual( "(script) 7", await client.WaitForStop() );
        Assert.AreEqual( "(script) 8", await client.Step( "next" ) ); // over the await
        Assert.AreEqual( "f 2 < (script) 8", await client.Step( "stepIn" ) );
        Assert.AreEqual( "f 3 < (script) 8", await client.Step( "next" ) );
        Assert.AreEqual( "f 4 < (script) 8", await client.Step( "next" ) );
        Assert.AreEqual( "3", await client.Evaluate( "y" ) );
        Assert.AreEqual( "(script) 9", await client.Step( "next" ) ); // the function ended
        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 3\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Tasks_ShouldStopAtTheSameTime()
    {
        // Yield always goes on later. A delay can be over before the await on a busy machine, and then the first
        // stop holds the script before it starts the second task.

        const string script = """
            var f = ( int x ) => async {
                await Task.Yield();
                var y = x * 10;
                y;
            };
            async {
                var a = f( 1 );
                var b = f( 2 );
                await a + await b;
            };
            """;

        await using var client = await DebugClient.Start( script, [3] );

        var first = await client.Wait( "stopped" );
        var second = await client.Wait( "stopped" );

        Assert.AreEqual( "1,2", string.Join( ",", new[] { (int) first["threadId"], (int) second["threadId"] }.Order() ) );
        Assert.IsFalse( (bool) first["allThreadsStopped"] );

        var threads = (await client.Request( "threads" ))["threads"]!.AsArray();
        Assert.AreEqual( "Script|Script (task 2)", string.Join( "|", threads.Select( item => (string) item["name"] ) ) );

        // Each one has its own calls and variables

        Assert.AreEqual( "f 3 < (script) 7|f 3 < (script) 8", string.Join( "|", new[] { await client.Calls( 1 ), await client.Calls( 2 ) }.Order() ) );
        Assert.AreEqual( "1|2", string.Join( "|", new[] { await client.Evaluate( "x", threadId: 1 ), await client.Evaluate( "x", threadId: 2 ) }.Order() ) );

        // A step of one leaves the other where it is

        var x = await client.Evaluate( "x", threadId: 2 );
        var other = await client.Calls( 1 );

        await client.Request( "next", new JsonObject { ["threadId"] = 2 } );
        var stop = await client.Wait( "stopped" );

        Assert.AreEqual( 2, (int) stop["threadId"] );
        Assert.AreEqual( $"{x}0", await client.Evaluate( "y", threadId: 2 ) );
        Assert.AreEqual( other, await client.Calls( 1 ) );

        await client.Continue( 1 );
        await client.Continue( 2 );
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 30\n", client.Output( "console" ) );
    }

    private static string FindRoot()
    {
        var folder = AppContext.BaseDirectory;

        while ( !File.Exists( Path.Combine( folder, "Hyperbee.XS.slnx" ) ) )
            folder = Path.GetDirectoryName( folder ) ?? throw new InvalidOperationException( "The repository was not found." );

        return folder;
    }
}
