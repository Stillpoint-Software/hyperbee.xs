using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

[TestClass]
public class BreakpointTests
{
    // Line 7 runs for each number

    private const string Loop = """
        var sum = 0;
        var isOdd = ( int n ) => {
            debug();
            return n % 2 == 1;
        };
        foreach ( var i in new int[] { 1, 2, 3, 4 } ) {
            sum += i;
            sum += 0;
        }
        sum;
        """;

    [TestMethod]
    [DataRow( "i == 3", null, "3" )]
    [DataRow( "i > 2", null, "3 4" )]
    [DataRow( "i > 2;", null, "3 4" )]
    [DataRow( "isOdd( i )", null, "1 3" )] // the debug() in it doesn't stop
    [DataRow( "{ var half = i / 2; half == 1; }", null, "2 3" )]
    [DataRow( "new int[] { 2, 4 }.Contains( i )", null, "2 4" )]
    [DataRow( "false", null, "" )]
    [DataRow( " ", " ", "1 2 3 4" )]
    [DataRow( null, "3", "3" )]
    [DataRow( null, "= 2", "2" )]
    [DataRow( null, "== 2", "2" )]
    [DataRow( null, "> 2", "3 4" )]
    [DataRow( null, ">=2", "2 3 4" )]
    [DataRow( null, "< 3", "1 2" )]
    [DataRow( null, "<= 3", "1 2 3" )]
    [DataRow( null, "% 2", "2 4" )]
    [DataRow( "i % 2 == 0", "2", "4" )] // the second time that the condition is true
    [DataRow( "( sum = 100 ) > 0", "4", "4" )] // it has a copy of the variables
    public async Task Breakpoint_ShouldStop_WhenItsConditionIsTrue( string condition, string hits, string expected )
    {
        await using var client = await Start( Loop, Point( 7, condition, hits ) );

        foreach ( var number in expected.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) )
        {
            Assert.AreEqual( "(script) 7", await client.WaitForStop( "breakpoint" ) );
            Assert.AreEqual( number, await client.Evaluate( "i" ) );
            await client.Continue();
        }

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 10\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Breakpoint_ShouldKnowTheNamesOfATuple()
    {
        await using var client = await Start( "foreach ( var pair in new List<( int id, string name )> { ( 1, \"a\" ), ( 2, \"b\" ) } ) {\n    pair.id;\n}", Point( 2, "pair.name == \"b\"" ) );

        await client.WaitForStop( "breakpoint" );
        Assert.AreEqual( "2", await client.Evaluate( "pair.id" ) );
    }

    // A condition that can't be answered

    [TestMethod]
    [DataRow( "missing > 1", "The name 'missing' does not exist." )]
    [DataRow( "i >", "" )]
    [DataRow( "i", "It gives an int, and not true or false." )]
    [DataRow( "i = 3", "It gives an int, and not true or false." )]
    [DataRow( "10 / ( i - 1 ) > 0", "System.DivideByZeroException: " )]
    [DataRow( "{ while ( true ) { i += 0; } true; }", "This took more than 5 seconds." )]
    public async Task Breakpoint_ShouldStopAndSayWhy_WhenItsConditionFails( string condition, string message )
    {
        await using var client = await Start( Loop, Point( 7, condition, "50" ) );

        Assert.AreEqual( "(script) 7", await client.WaitForStop( "breakpoint" ) );
        Assert.AreEqual( "1", await client.Evaluate( "i" ) );
        Assert.Contains( $"script.xs:7:5: The condition '{condition}' of the breakpoint failed. {message}", client.Output( "stderr" ) );

        await client.SetBreakpoints();
        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 10\n", client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( "abc", null, "The hit count 'abc' is not a number, or one after =, >, >=, <, <= or %." )]
    [DataRow( "% 0", null, "The hit count '% 0' is not a number, or one after =, >, >=, <, <= or %." )]
    [DataRow( null, "i is {i", "The log message has a '{' without a '}'." )]
    public async Task Breakpoint_ShouldBeRefused_WhenItCannotWork( string hits, string log, string message )
    {
        await using var client = new DebugClient( Loop );
        await client.Launch();

        var placed = (await client.SetBreakpoints( client.Program, [Point( 7, null, hits, log ), Point( 8 )] ))["breakpoints"]!.AsArray();

        Assert.IsFalse( (bool) placed[0]!["verified"] );
        Assert.AreEqual( message, (string) placed[0]!["message"] );
        Assert.IsTrue( (bool) placed[1]!["verified"] );

        await client.Request( "configurationDone" );
        Assert.AreEqual( "(script) 8", await client.WaitForStop() );
    }

    // With other stops

    [TestMethod]
    public async Task Step_ShouldEnd_AtABreakpointThatDoesNotStop()
    {
        await using var client = await Start( Loop, Point( 6 ), Point( 7, "false" ), Point( 8, null, null, "at {i}" ) );

        await client.WaitForStop( "breakpoint" );
        Assert.AreEqual( "(script) 7", await client.Step( "next" ) );
        Assert.AreEqual( "(script) 8", await client.Step( "next" ) );
        Assert.AreEqual( "at 1\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Breakpoint_ShouldGoOnCounting_WhenAnotherOneChanges()
    {
        await using var client = await Start( Loop, Point( 7, null, "3" ), Point( 8 ) );

        Assert.AreEqual( "(script) 8", await client.WaitForStop() );
        await client.SetBreakpoints( client.Program, [Point( 7, null, "3" )] );
        await client.Continue();

        Assert.AreEqual( "(script) 7", await client.WaitForStop() );
        Assert.AreEqual( "3", await client.Evaluate( "i" ) );
    }

    [TestMethod]
    public async Task Breakpoints_ShouldEachHaveTheirOwnCondition_AtOnePlace()
    {
        await using var client = await Start( Loop, Point( 7, "i == 2" ), Point( 7, "i == 4" ), Point( 7, "i == 1", null, "one" ) );

        await client.WaitForStop( "breakpoint" );
        Assert.AreEqual( "2", await client.Evaluate( "i" ) );
        await client.Continue();
        await client.WaitForStop( "breakpoint" );
        Assert.AreEqual( "4", await client.Evaluate( "i" ) );
        Assert.AreEqual( "one\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Pause_ShouldStop_AtABreakpointThatDoesNot()
    {
        await using var client = await Start( "var i = 0;\nwhile ( i >= 0 )\n    i = i < 0 ? i : i == 0 ? 1 : 2;", Point( 3, "i < 0" ), Point( 3, "i == 1", null, "it runs" ) );

        await client.Wait( "output" );
        await client.Request( "pause", new JsonObject { ["threadId"] = 1 } );
        await client.WaitForStop( "pause" );
        await client.Evaluate( "i = -5", "repl" );
        await client.SetBreakpoints();
        await client.Continue();
        await client.WaitForEnd();
    }

    // Log points

    [TestMethod]
    [DataRow( "at {i}", null, null, "at 1|at 2|at 3|at 4" )]
    [DataRow( "at {i}, {i * 2}", "i > 2", null, "at 3, 6|at 4, 8" )]
    [DataRow( "at {i}", null, "% 2", "at 2|at 4" )]
    [DataRow( "only text", "i == 1", null, "only text" )]
    [DataRow( "{{i}} is {i} {}", "i == 1", null, "{i} is 1 {}" )]
    [DataRow( "{\"a}b\"} {new { X = i }.X} {'}'}", "i == 1", null, "a}b 1 }" )]
    [DataRow( "{( i, \"a\" )} {new int[] { 1 }} {null}", "i == 1", null, "(1, \"a\") int[1] null" )]
    [DataRow( "{missing} {i}", "i == 1", null, "{The name 'missing' does not exist.} 1" )]
    [DataRow( "{10 / ( i - 1 )}", "i == 1", null, "{System.DivideByZeroException: Attempted to divide by zero.}" )]
    public async Task LogPoint_ShouldWriteAndNotStop( string log, string condition, string hits, string expected )
    {
        await using var client = await Start( Loop, Point( 7, condition, hits, log ) );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( $"{expected.Replace( '|', '\n' )}\nResult: 10\n", client.Output( "console" ) );
        Assert.DoesNotContain( "stopped", client.Events.Select( item => (string) item["event"] ) );

        var first = client.Events.First( item => (string) item["event"] == "output" )["body"];
        Assert.AreEqual( client.Program, (string) first!["source"]!["path"] );
        Assert.AreEqual( 7, (int) first["line"] );
    }

    private static JsonObject Point( int line, string condition = null, string hits = null, string log = null )
    {
        var point = new JsonObject { ["line"] = line };

        if ( condition != null )
            point["condition"] = condition;

        if ( hits != null )
            point["hitCondition"] = hits;

        if ( log != null )
            point["logMessage"] = log;

        return point;
    }

    private static async Task<DebugClient> Start( string script, params JsonObject[] points )
    {
        var client = new DebugClient( script );

        await client.Launch();
        await client.SetBreakpoints( client.Program, points );
        await client.Request( "configurationDone" );
        return client;
    }
}
