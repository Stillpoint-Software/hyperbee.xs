using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

/// <summary>
/// How the debugger shows tasks, and the values of async and enumerable blocks.
/// </summary>
[TestClass]
public class TaskTests
{
    private const string Library = "Hyperbee.XS.DebugAdapter.Tests.TestLibrary";

    // Never runs to its end, because nothing sets the result of the gate
    private const string Waiting = "var gate = new TaskCompletionSource<int>(); var x = async { await gate.Task; 5; };";
    private const string Done = "var x = async { await Task.Delay( 1 ); 5; }; await x;";
    private const string Failed = "var x = async { await Task.Delay( 1 ); throw new InvalidOperationException( \"no\" ); 5; }; try { await x; } catch { }";

    private static JsonObject WithLibrary => new() { ["references"] = new JsonArray( typeof( TestLibrary ).Assembly.Location ) };

    private static async Task<DebugClient> StopAfter( string script )
    {
        var client = await DebugClient.Start( $"{script}\ndebug();\n1;", settings: WithLibrary );

        await client.WaitForStop();
        return client;
    }

    [TestMethod]
    [DataRow( Waiting, "Task<int> (WaitingForActivation)", "Task<int>", "Status=WaitingForActivation" )]
    [DataRow( Done, "Task<int> (RanToCompletion, Result = 5)", "Task<int>", "Result=5, Status=RanToCompletion" )]
    [DataRow( "var x = async { 7; };", "Task<int> (RanToCompletion, Result = 7)", "Task<int>", "Result=7, Status=RanToCompletion" )]
    [DataRow( "var x = async { await Task.Delay( 1 ); \"a\"; }; await x;", "Task<string> (RanToCompletion, Result = \"a\")", "Task<string>", "Result=\"a\", Status=RanToCompletion" )]
    [DataRow( "var x = async { await Task.Delay( 1 ); [1, 2]; }; await x;", "Task<List<int>> (RanToCompletion)", "Task<List<int>>", "Result=List<int> (Count = 2), Status=RanToCompletion" )]
    [DataRow( "var x = async { await Task.Delay( 1 ); }; await x;", "Task (RanToCompletion)", "Task", "Status=RanToCompletion" )]
    [DataRow( "var x = Task.CompletedTask;", "Task (RanToCompletion)", "Task", "Status=RanToCompletion" )]
    [DataRow( "var x = Task.FromCanceled<int>( new System.Threading.CancellationToken( true ) );", "Task<int> (Canceled)", "Task<int>", "Status=Canceled" )]
    [DataRow( "var x = async { await Task.Delay( 1 ); throw new OperationCanceledException(); 5; }; try { await x; } catch { }", "Task<int> (Canceled)", "Task<int>", "Status=Canceled" )]
    [DataRow( "var x = new Task<int>( () => 1 );", "Task<int> (Created)", "Task<int>", "Status=Created" )]
    [DataRow( "var x = Task.WhenAll( new Task<int>[] { Task.FromResult( 1 ), new Task<int>( () => 1 ) } );", "Task<int[]> (WaitingForActivation)", "Task<int[]>", "Status=WaitingForActivation" )]
    [DataRow( $"var x = {Library}.WaitAndReturn( 3 ); await x;", "Task<int> (RanToCompletion, Result = 3)", "Task<int>", "Result=3, Status=RanToCompletion" )]
    [DataRow( "var x = new ValueTask<int>( 5 );", "ValueTask<int> (RanToCompletion, Result = 5)", "ValueTask<int>", "Result=5, Status=RanToCompletion" )]
    [DataRow( "var x = new ValueTask<int>( new Task<int>( () => 1 ) );", "ValueTask<int> (Created)", "ValueTask<int>", "Status=Created" )]
    [DataRow( "var x = new ValueTask();", "ValueTask (RanToCompletion)", "ValueTask", "Status=RanToCompletion" )]
    public async Task Task_ShouldShowItsStatusAndItsResult( string script, string value, string type, string items )
    {
        await using var client = await StopAfter( script );

        var x = await client.Variable( "x" );

        Assert.AreEqual( value, (string) x["value"] );
        Assert.AreEqual( type, (string) x["type"] );
        Assert.AreEqual( items, await client.DescribeVariables( (int) x["variablesReference"] ) );
    }

    [TestMethod]
    [DataRow( Failed, "Task<int>", "x.Exception.InnerException" )]
    [DataRow( "var x = new ValueTask<int>( Task.FromException<int>( new InvalidOperationException( \"no\" ) ) );", "ValueTask<int>", null )]
    public async Task Task_ShouldShowTheExceptionThatTheScriptThrew( string script, string type, string expression )
    {
        await using var client = await StopAfter( script );

        var x = await client.Variable( "x" );
        var items = await client.Variables( (int) x["variablesReference"] );

        Assert.AreEqual( $"{type} (Faulted)", (string) x["value"] );
        CollectionAssert.AreEqual( new[] { "Status", "Exception" }, items.Select( item => (string) item["name"] ).ToArray() );
        Assert.AreEqual( "Faulted", (string) items[0]["value"] );
        Assert.AreEqual( "InvalidOperationException", (string) items[1]["type"] );
        Assert.StartsWith( "{System.InvalidOperationException: no", (string) items[1]["value"] );
        Assert.AreEqual( expression, (string) items[1]["evaluateName"] );
    }

    [TestMethod]
    public async Task Task_ShouldShowAllExceptions_WhenItHasMoreThanOne()
    {
        await using var client = await StopAfter( "Task F( string s ) => Task.FromException( new Exception( s ) ); var x = Task.WhenAll( new Task[] { F( \"a\" ), F( \"b\" ) } );" );

        var exception = (await client.Variables( (int) (await client.Variable( "x" ))["variablesReference"] )).Single( item => (string) item["name"] == "Exception" );

        Assert.AreEqual( "AggregateException", (string) exception["type"] );
        Assert.AreEqual( "x.Exception", (string) exception["evaluateName"] );
    }

    [TestMethod]
    public async Task Task_ShouldLookTheSame_EverywhereItIsShown()
    {
        const string value = "Task<int> (RanToCompletion, Result = 5)";

        await using var client = await StopAfter( $"{Done} var l = new List<Task<int>> {{ x }}; var o = new {{ T = x }}; var p = ( x, 1 ); object b = x; var g = new TaskCompletionSource<int>(); g.SetResult( 5 );" );

        foreach ( var context in new[] { "watch", "hover", "repl" } )
        {
            foreach ( var expression in new[] { "x", "l[0]", "o.T", "b", "g.Task" } )
            {
                var result = await client.Request( "evaluate", new JsonObject { ["expression"] = expression, ["frameId"] = await client.FrameId(), ["context"] = context } );

                Assert.AreEqual( value, (string) result["result"], $"{context} {expression}" );
                Assert.AreEqual( "Task<int>", (string) result["type"] );
                Assert.AreEqual( "Result=5, Status=RanToCompletion", await client.DescribeVariables( (int) result["variablesReference"] ) );
            }
        }

        Assert.AreEqual( $"[0]={value}", await Items( "l" ) );
        Assert.AreEqual( $"T={value}", await Items( "o" ) );
        Assert.AreEqual( $"Item2=1, x={value}", await Items( "p" ) );
        Assert.AreEqual( $"({value}, 1)", (string) (await client.Variable( "p" ))["value"] );

        Assert.AreEqual( "Task<int>", await client.Evaluate( "x.GetType()" ) );
        Assert.AreEqual( value, await client.Evaluate( "async { 5; }" ) );

        async Task<string> Items( string name ) => await client.DescribeVariables( (int) (await client.Variable( name ))["variablesReference"] );
    }

    // What a client puts in the list of watches

    [TestMethod]
    public async Task Task_ShouldHaveExpressions()
    {
        await using var client = await StopAfter( "var x = async { await Task.Delay( 1 ); ( id: 1, name: \"a\" ); }; await x; object b = x; var v = new ValueTask<int>( 5 );" );

        Assert.AreEqual( "x.Status, x.Result", await Expressions( "x" ) );
        Assert.AreEqual( ", ", await Expressions( "b" ) ); // the script can't do that with an object
        Assert.AreEqual( ", v.Result", await Expressions( "v" ) );
        Assert.AreEqual( "RanToCompletion", await client.Evaluate( "x.Status" ) );
        Assert.AreEqual( "(1, \"a\")", await client.Evaluate( "x.Result" ) );

        async Task<string> Expressions( string name ) =>
            string.Join( ", ", (await client.Variables( (int) (await client.Variable( name ))["variablesReference"] )).Select( item => (string) item["evaluateName"] ) );
    }

    // Looking at a value must not change what the script does

    [TestMethod]
    public async Task Value_ShouldNotRunOrChange_WhenItIsShown()
    {
        const string script = """
            var runs = 0;
            var cold = new Task<int>( () => { runs++; 1; } );
            var items = enumerable { runs++; yield 1; };
            var once = new System.Threading.Tasks.ValueTask<int>( Hyperbee.XS.DebugAdapter.Tests.TestLibrary.Once( 9 ), (short) 0 );
            debug();
            var before = runs;
            cold.Start();
            ( before, await cold, items.Sum(), await once, runs );
            """;

        await using var client = await DebugClient.Start( script, settings: WithLibrary );
        await client.WaitForStop();

        foreach ( var name in new[] { "cold", "items", "once" } )
        {
            var variable = await client.Variable( name );

            if ( (int) variable["variablesReference"] is > 0 and var reference )
                await client.Variables( reference );

            await client.Evaluate( name );
        }

        Assert.AreEqual( "ValueTask<int> (RanToCompletion)", await client.Evaluate( "once" ) );

        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: (0, 1, 1, 9, 2)\n", client.Output( "console" ) );
    }

    // A type of the user's own library says what it is itself

    [TestMethod]
    public async Task Task_ShouldStayAsItIs_WhenALibraryDefinesIt()
    {
        await using var client = await StopAfter( $"var x = new Hyperbee.XS.DebugAdapter.Tests.NamedTask( \"load\" );" );

        var x = await client.Variable( "x" );

        Assert.AreEqual( "NamedTask", (string) x["type"] );
        Assert.AreEqual( "{NamedTask load}", (string) x["value"] );
        Assert.Contains( "Label=\"load\"", await client.DescribeVariables( (int) x["variablesReference"] ) );
    }

    [TestMethod]
    [DataRow( "var x = enumerable { yield 1; };", "IEnumerable<int>" )]
    [DataRow( "var x = enumerable { yield ( 1, \"a\" ); };", "IEnumerable<(int, string)>" )]
    [DataRow( "object x = enumerable { yield \"a\"; };", "IEnumerable<string>" )]
    public async Task EnumerableBlock_ShouldHaveAReadableName( string script, string type )
    {
        await using var client = await StopAfter( $"{script} var l = new List<object> {{ x }};" );

        var x = await client.Variable( "x" );

        Assert.AreEqual( "{enumerable block}", (string) x["value"] );
        Assert.AreEqual( type, (string) x["type"] );
        Assert.AreEqual( 0, (int) x["variablesReference"] );
        Assert.AreEqual( "[0]={enumerable block}", await client.DescribeVariables( (int) (await client.Variable( "l" ))["variablesReference"] ) );
        Assert.AreEqual( type, await client.Evaluate( "x.GetType()" ) );
    }
}
