using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

/// <summary>
/// The tree of a script with a "ref" argument or a "catch" with a "when" has one more node at the top. The
/// debugger works as for any other script.
/// </summary>
[TestClass]
public class CompiledScriptTests
{
    private const string WithRef = "int Add( ref int n, int by ) {\n    n += by;\n    return 10 / by;\n}\nvar a = new int[1];\nvar r = 1;\nfor ( var i = 1; i >= 0; i-- ) {\n    r = Add( ref a[0], i );\n}\nr;";
    private const string WithWhen = "var t = 1;\ntry {\n    var n = 5;\n    t += int.Parse( \"x\" );\n} catch ( FormatException e ) when ( t > 0 ) {\n    t = 7;\n}\nt;";

    [TestMethod]
    public async Task Ref_ShouldStopStepAndShowVariables()
    {
        await using var client = await DebugClient.Start( WithRef, [2] );

        Assert.AreEqual( "Add 2 < (script) 8", await client.WaitForStop( "breakpoint" ) );
        Assert.AreEqual( "Add=<function: ref int, int => int>, by=1, n=0", await client.DescribeVariables( await client.Locals() ) );
        Assert.AreEqual( "Add 3 < (script) 8", await client.Step( "next" ) );
        Assert.AreEqual( "1", await client.Evaluate( "n" ) );
        Assert.AreEqual( "(script) 8", await client.Step( "stepOut" ) );
        Assert.AreEqual( "10", await client.Evaluate( "r" ) );
        Assert.AreEqual( "1", await client.Evaluate( "a[0]" ) );
    }

    [TestMethod]
    public async Task Ref_ShouldTakeANewValue()
    {
        await using var client = await DebugClient.Start( "void Add( ref int n, ref (int X, int Y) p ) {\n    n += 2;\n    p.Y++;\n}\nvar x = 1;\nvar q = ( X: 3, Y: 4 );\nAdd( ref x, ref q );\n$\"{x} {q}\";", [2] );

        await client.WaitForStop();
        Assert.AreEqual( "8", await client.Evaluate( "n + p.X + p.Y" ) );
        Assert.AreEqual( "20", await client.Evaluate( "n = 20", "repl" ) );
        Assert.AreEqual( "20", await client.Evaluate( "n" ) );
        await client.Continue();

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 22 (3, 5)\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Ref_ShouldWorkInTheConditionOfABreakpoint()
    {
        await using var client = new DebugClient( "void Add( ref int n ) {\n    n++;\n}\nvar x = 0;\nwhile ( x < 9 ) Add( ref x );\nx;" );

        await client.Launch();
        await client.Request( "setBreakpoints", new JsonObject
        {
            ["source"] = new JsonObject { ["path"] = client.Program },
            ["breakpoints"] = new JsonArray( new JsonObject { ["line"] = 2, ["condition"] = "n == 5" } )
        } );
        await client.Request( "configurationDone" );

        Assert.AreEqual( "Add 2 < (script) 5", await client.WaitForStop( "breakpoint" ) );
        Assert.AreEqual( "5", await client.Evaluate( "n" ) );
    }

    [TestMethod]
    [DataRow( WithRef, "uncaught", "Add 3 < (script) 8", "by", "0" )]
    [DataRow( WithRef, "all", "Add 3 < (script) 8", "by", "0" )]
    [DataRow( WithWhen, "all", "(script) 4", "n", "5" )]
    public async Task Script_ShouldStopAtItsException( string script, string filter, string place, string name, string value )
    {
        await using var client = new DebugClient( script );

        await client.Launch();
        await client.Request( "setExceptionBreakpoints", new JsonObject { ["filters"] = new JsonArray( filter ) } );
        await client.Request( "configurationDone" );

        Assert.AreEqual( place, await client.WaitForStop( "exception" ) );
        Assert.AreEqual( value, (string) (await client.Variable( name ))["value"] );
    }

    [TestMethod]
    public async Task When_ShouldCatch_AndStep()
    {
        await using var client = await DebugClient.Start( WithWhen, [4] );

        Assert.AreEqual( "(script) 4", await client.WaitForStop( "breakpoint" ) );
        Assert.AreEqual( "(script) 5", await client.Step( "next" ) );
        Assert.AreEqual( "(script) 6", await client.Step( "next" ) );
        Assert.AreEqual( "(script) 8", await client.Step( "next" ) );
        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 7\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Recursion_ShouldSayWhatIsWrong()
    {
        await using var client = await DebugClient.Start( "int f( ref int n )\n{\n    n++;\n    return f( ref n ) + 1;\n}\nvar x = 0;\nf( ref x );" );

        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.StartsWith( "System.InsufficientExecutionStackException: The function 'f' was called too deep", client.Output( "stderr" ) );
    }
}
