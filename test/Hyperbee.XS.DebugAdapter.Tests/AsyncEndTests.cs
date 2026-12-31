using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

/// <summary>
/// Async blocks that end without a value, after an await with a value.
/// </summary>
[TestClass]
public class AsyncEndTests
{
    private const string Switch = """
        var n = 0;
        var t = async {
            var x = await Task.FromResult( 1 );
            switch ( x ) {
                case 1:
                    n = x + 6;
                    break;
            }
        };
        await t;
        n;
        """;

    private const string Call = """
        var list = new List<string>();
        var t = async {
            var x = await Task.FromResult( "a" );
            list.Add( x );
        };
        await t;
        list.Count;
        """;

    [TestMethod]
    [DataRow( "switch ( x ) { case 1: n = 7; break; }" )]
    [DataRow( "switch ( x ) { case 1: n = 7; break; default: n = 8; break; }" )]
    [DataRow( "n = 7; Console.Write( \"\" );" )]
    [DataRow( "if ( x == 1 ) { n = 7; Console.Write( \"\" ); }" )]
    [DataRow( "try { n = 7; Console.Write( \"\" ); } catch ( Exception e ) { Console.Write( \"\" ); }" )]
    [DataRow( "while ( n < 7 ) { n++; }" )]
    [DataRow( "foreach ( var i in [3, 4] ) { n += i; }" )]
    [DataRow( "n = 7; return;" )]
    public async Task Block_ShouldRunToItsEnd( string end )
    {
        await using var client = await DebugClient.Start( $"var n = 0;\nvar t = async {{ var x = await Task.FromResult( 1 ); {end} }};\nawait t;\nn;" );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 7\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Breakpoint_ShouldStopInTheLastSwitch_AndStepsGoOn()
    {
        await using var client = await DebugClient.Start( Switch, [4] );

        Assert.AreEqual( "(script) 4", await client.WaitForStop( "breakpoint" ) );
        Assert.AreEqual( "1", (string) (await client.Variable( "x" ))["value"] );
        Assert.AreEqual( "8", await client.Evaluate( "x + 7" ) );
        Assert.AreEqual( "(script) 6", await client.Step( "next" ) );
        Assert.AreEqual( "0", (string) (await client.Variable( "n" ))["value"] );
        Assert.AreEqual( "(script) 7", await client.Step( "next" ) );
        Assert.AreEqual( "7", (string) (await client.Variable( "n" ))["value"] );
        Assert.AreEqual( "(script) 10", await client.Step( "next" ) );

        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 7\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Breakpoint_ShouldStopAtTheLastCall_AndStepsGoOn()
    {
        await using var client = await DebugClient.Start( Call, [3] );

        Assert.AreEqual( "(script) 3", await client.WaitForStop( "breakpoint" ) );
        Assert.AreEqual( "(script) 4", await client.Step( "next" ) );
        Assert.AreEqual( "\"a\"", (string) (await client.Variable( "x" ))["value"] );
        Assert.AreEqual( "(script) 6", await client.Step( "next" ) );
        Assert.AreEqual( "Task (RanToCompletion)", (string) (await client.Variable( "t" ))["value"] );

        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 1\n", client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( "switch ( x ) {\n    case 1:\n        n = 1 / n;\n        break;\n}", "(script) 6", 1 )]
    [DataRow( "Console.Write( 1 / n );", "(script) 4", 1 )]
    [DataRow( "try {\n    n = 1 / n;\n    Console.Write( n );\n} catch ( DivideByZeroException e ) { Console.Write( 5 ); }", "(script) 5", 0 )]
    public async Task Exception_ShouldStopInTheLastStatement( string end, string place, int exitCode )
    {
        await using var client = new DebugClient( $"var n = 0;\nvar t = async {{\n    var x = await Task.FromResult( 1 );\n{end}\n}};\nawait t;" );

        await client.Launch();
        await client.Request( "setExceptionBreakpoints", new JsonObject { ["filters"] = new JsonArray( "all" ) } );
        await client.Request( "configurationDone" );

        Assert.AreEqual( place, await client.WaitForStop( "exception" ) );
        Assert.AreEqual( "1", (string) (await client.Variable( "x" ))["value"] );
        Assert.AreEqual( "System.DivideByZeroException", (string) (await client.Request( "exceptionInfo", new JsonObject { ["threadId"] = 1 } ))["exceptionId"] );

        await client.Continue();
        Assert.AreEqual( exitCode, await client.WaitForEnd() );
    }
}
