using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Hyperbee.XS.DebugAdapter.Tests;

/// <summary>
/// Functions that call themselves often, or without end.
/// </summary>
[TestClass]
public class RecursionTests
{
    // A garbage collection reads the whole stack, so the time grows with the square of the calls

    private const int MostCalls = 200_000;
    private const int MostCallsForTheDebugger = 50_000;

    private static int CallsIn( string message ) => int.Parse( Regex.Match( message, @"was called too deep, inside (\d+) other calls" ).Groups[1].Value );

    [TestMethod]
    public async Task Recursion_ShouldSayWhatIsWrong_WhenItHasNoEnd()
    {
        await using var client = await DebugClient.Start( "int f( int n )\n{\n    return f( n + 1 ) + 1;\n}\nf( 1 );" );

        Assert.AreEqual( 1, await client.WaitForEnd() );

        var lines = client.Output( "stderr" ).TrimEnd().Split( '\n' );

        Assert.MatchesRegex( @"^System\.InsufficientExecutionStackException: The function 'f' was called too deep, inside \d+ other calls\. A function that calls itself needs an end\.$", lines[0] );
        Assert.AreEqual( $"   at f in {client.Program}:3:5", lines[1] );
        Assert.MatchesRegex( @"^   \.\.\. \d+ more calls$", lines[^2] );
        Assert.AreEqual( $"   at (script) in {client.Program}:5:1", lines[^1] );
        Assert.IsLessThan( 30, lines.Length );
        Assert.IsLessThan( MostCalls, CallsIn( lines[0] ) );
    }

    [TestMethod]
    public async Task Calls_ShouldBeShownInParts_WhenThereAreMany()
    {
        await using var client = new DebugClient( "int f( int n )\n{\n    return f( n + 1 ) + 1;\n}\nf( 1 );" );
        await client.Launch();
        await client.Request( "setExceptionBreakpoints", new JsonObject { ["filters"] = new JsonArray( "uncaught" ) } );
        await client.Request( "configurationDone" );
        var thread = (int) (await client.Wait( "stopped" ))["threadId"];

        var first = await client.Request( "stackTrace", new JsonObject { ["threadId"] = thread, ["startFrame"] = 0, ["levels"] = 20 } );
        var total = (int) first["totalFrames"];
        var last = await client.Request( "stackTrace", new JsonObject { ["threadId"] = thread, ["startFrame"] = total - 2, ["levels"] = 20 } );

        Assert.HasCount( 20, first["stackFrames"]!.AsArray() );
        Assert.IsGreaterThan( 5_000, total );
        Assert.AreEqual( "f 3 < (script) 5", string.Join( " < ", last["stackFrames"]!.AsArray().Select( frame => $"{frame["name"]} {frame["line"]}" ) ) );
        Assert.AreEqual( (int) first["stackFrames"]![0]!["id"] + total - 1, (int) last["stackFrames"]![1]!["id"] );
    }

    [TestMethod]
    public async Task Debugger_ShouldCollectGarbageWithoutASecondThread()
    {
        // The other way reads a deep stack more often, which is slow when a function calls itself without end

        await using var client = await DebugClient.Start( "using System.Runtime;\nGCSettings.LatencyMode;" );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: Batch\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Recursion_ShouldBeAnErrorThatAScriptCanCatch()
    {
        await using var client = await DebugClient.Start( "int f( int n ) { return f( n + 1 ) + 1; }\nvar r = 0;\ntry { r = f( 1 ); } catch ( InsufficientExecutionStackException e ) { r = 5; }\nr;" );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 5\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Recursion_ShouldEndAWatch_AndNotTheScript()
    {
        await using var client = await DebugClient.Start( "int f( int n ) { return f( n + 1 ) + 1; }\nvar x = 1;\nx;", [3] );
        await client.WaitForStop();

        Assert.IsLessThan( MostCallsForTheDebugger, CallsIn( await client.EvaluateError( "f( 1 )" ) ) );
        Assert.AreEqual( "2", await client.Evaluate( "x + 1" ) );

        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
    }

    [TestMethod]
    public async Task Recursion_ShouldEndACondition_AndNotTheScript()
    {
        await using var client = new DebugClient( "int f( int n ) { return f( n + 1 ) + 1; }\nvar x = 1;\nx;" );
        await client.Launch();
        await client.SetBreakpoints( client.Program, [new JsonObject { ["line"] = 3, ["condition"] = "f( 1 ) == 1" }] );
        await client.Request( "configurationDone" );
        await client.WaitForStop();

        Assert.IsLessThan( MostCallsForTheDebugger, CallsIn( client.Output( "stderr" ) ) );

        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
    }

    [TestMethod]
    [DataRow( "var s = \"a\";\n@;", "s", ".Trim()", "a" )]
    [DataRow( "var n = 1;\nvar f = () => @;\nf();", "n", " + n", "10001" )]
    public async Task Script_ShouldRun_WhenAnExpressionIsLong( string script, string first, string more, string result )
    {
        await using var client = await DebugClient.Start( script.Replace( "@", first + string.Concat( Enumerable.Repeat( more, 10_000 ) ) ) );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( $"Result: {result}\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Recursion_ShouldWork_WhenItIsDeepAndEnds()
    {
        await using var client = await DebugClient.Start( "int f( int n )\n{\n    if ( n == 0 ) { return 0; }\n    return f( n - 1 ) + 1;\n}\nf( 20000 );" );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 20000\n", client.Output( "console" ) );
    }
}
