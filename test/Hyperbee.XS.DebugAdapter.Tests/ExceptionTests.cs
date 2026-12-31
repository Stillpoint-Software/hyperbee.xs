using System.Linq.Expressions;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.DebugAdapter.Tests;

[TestClass]
public class ExceptionTests
{
    private const string Caught = "var a = 0;\nvar r = 1;\ntry {\n    var b = 5;\n    r = b / a;\n} catch ( DivideByZeroException e ) {\n    r = 7;\n}\nr;";

    private static JsonObject WithLibrary => new() { ["references"] = new JsonArray( typeof( TestLibrary ).Assembly.Location ) };

    private static Task<DebugClient> Start( string script, params string[] filters ) => Start( script, null, filters );

    private static async Task<DebugClient> Start( string script, JsonObject settings, params string[] filters )
    {
        var client = new DebugClient( script );

        await client.Launch( settings );
        await client.Request( "setExceptionBreakpoints", new JsonObject { ["filters"] = new JsonArray( [.. filters.Select( filter => (JsonNode) filter )] ) } );
        await client.Request( "configurationDone" );
        return client;
    }

    [TestMethod]
    public async Task Initialize_ShouldOfferBothChoices()
    {
        await using var client = new DebugClient( "1;" );

        var body = await client.Request( "initialize" );
        var filters = body["exceptionBreakpointFilters"]!.AsArray();

        CollectionAssert.AreEqual( new[] { "all", "uncaught" }, filters.Select( filter => (string) filter["filter"] ).ToArray() );
        CollectionAssert.AreEqual( new[] { false, true }, filters.Select( filter => (bool) filter["default"] ).ToArray() );
        Assert.IsTrue( (bool) body["supportsExceptionInfoRequest"] );
    }

    [TestMethod]
    public async Task Uncaught_ShouldStopWhereItWasThrown_WithVariables()
    {
        await using var client = await Start( "int f( int n ) {\n    var half = n / 2;\n    return 10 / half;\n}\nvar x = 1;\nf( x );", "uncaught" );

        Assert.AreEqual( "f 3 < (script) 6", await client.WaitForStop( "exception" ) );
        Assert.AreEqual( "$exception={DivideByZeroException: Attempted to divide by zero.}, f=Func<int, int>, half=0, n=1", await client.DescribeVariables( await client.Locals() ) );
        Assert.AreEqual( "3", await client.Evaluate( "n + 2" ) );

        var info = await client.Request( "exceptionInfo", new JsonObject { ["threadId"] = 1 } );

        Assert.AreEqual( "System.DivideByZeroException", (string) info["exceptionId"] );
        Assert.AreEqual( "Attempted to divide by zero.", (string) info["description"] );
        Assert.AreEqual( "unhandled", (string) info["breakMode"] );
        Assert.Contains( "at f in ", (string) info["details"]!["stackTrace"] );

        await client.Continue();
        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.Contains( "System.DivideByZeroException", client.Output( "stderr" ) );
    }

    [TestMethod]
    public async Task Uncaught_ShouldNotStop_WhenTheScriptCatches()
    {
        await using var client = await Start( Caught, "uncaught" );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.IsFalse( client.Events.Any( item => (string) item["event"] == "stopped" ) );
    }

    [TestMethod]
    public async Task All_ShouldStopBeforeTheCatch_AndGoOn()
    {
        await using var client = await Start( Caught, "all" );

        Assert.AreEqual( "(script) 5", await client.WaitForStop( "exception" ) );
        Assert.AreEqual( "5", (string) (await client.Variable( "b" ))["value"] );
        Assert.AreEqual( "always", (string) (await client.Request( "exceptionInfo", new JsonObject { ["threadId"] = 1 } ))["breakMode"] );

        Assert.AreEqual( "(script) 6", await client.Step( "next" ) );

        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.Contains( "Result: 7", client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( "all" )]
    [DataRow( "uncaught" )]
    public async Task Library_ShouldNotStopTheScript_WhenItHandlesItsOwnError( string filter )
    {
        await using var client = await Start( "using Hyperbee.XS.DebugAdapter.Tests;\nTestLibrary.HandleOwnError();", WithLibrary, filter );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.IsFalse( client.Events.Any( item => (string) item["event"] == "stopped" ) );
    }

    [TestMethod]
    public async Task Library_ShouldCatchAnErrorOfTheScript()
    {
        const string script = "using Hyperbee.XS.DebugAdapter.Tests;\nvar zero = 0;\nTestLibrary.CatchErrorOf( () => 1 / zero );";

        await using var uncaught = await Start( script, WithLibrary, "uncaught" );

        Assert.AreEqual( 0, await uncaught.WaitForEnd() );
        Assert.IsFalse( uncaught.Events.Any( item => (string) item["event"] == "stopped" ) );

        await using var all = await Start( script, WithLibrary, "all" );

        Assert.AreEqual( "(function) 3 < (script) 3", await all.WaitForStop( "exception" ) );
        await all.Continue();
        Assert.AreEqual( 0, await all.WaitForEnd() );
    }

    [TestMethod]
    public async Task All_ShouldStop_InATaskOfTheScript()
    {
        await using var client = await Start( "var task = Task.Run( () => { throw new Exception( \"in\" ); } );\ntry { task.Wait(); } catch { }\n1;", "all" );

        Assert.AreEqual( "(function) 1 < (script) 1", await client.WaitForStop( "exception" ) );
        await client.Continue();

        // Wait() throws another exception, with the first one inside

        await client.WaitForStop( "exception" );
        Assert.StartsWith( "{AggregateException: ", (string) (await client.Variable( "$exception" ))["value"] );
        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
    }

    [TestMethod]
    public async Task All_ShouldStopOnce_ForAnErrorThatGoesThroughManyCalls()
    {
        await using var client = await Start( "int f( int n ) {\n    if ( n == 0 ) { throw new Exception( \"end\" ); }\n    return f( n - 1 );\n}\nf( 3 );", "all", "uncaught" );

        Assert.AreEqual( "f 2 < f 3 < f 3 < f 3 < (script) 5", await client.WaitForStop( "exception" ) );

        await client.Continue();
        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.AreEqual( 1, client.Events.Count( item => (string) item["event"] == "stopped" ) );
    }

    [TestMethod]
    [DataRow( "var f = ( int x ) => 10 / x;\nvar zero = 0;\nf( zero );", "f 1 < (script) 3", "x", "0" )]
    [DataRow( "var zero = 0;\nusing var s = new System.IO.MemoryStream();\nvar n = 4;\nn / zero;", "(script) 4", "n", "4" )]
    [DataRow( "var zero = 0;\nforeach ( var i in [3, 4] ) {\n    i / zero;\n}\n1;", "(script) 3", "i", "3" )]
    [DataRow( "var n = 4;\nvar t = async {\n    await Task.Delay( 5 );\n    var m = 3;\n    throw new Exception( \"late\" );\n};\nawait t;", "(script) 5", "m", "3" )]
    [DataRow( "var n = 4;\nvar t = async {\n    var m = 3;\n    await Task.FromException( new Exception( \"in a task\" ) );\n};\nawait t;", "(script) 4", "m", "3" )]
    [DataRow( "var n = 4;\nif ( n == 4 ) {\n    goto next;\n}\nn = 5;\nnext:\nthrow new Exception( \"x\" );", "(script) 7", "n", "4" )]
    public async Task Uncaught_ShouldKnowTheVariables( string script, string calls, string name, string value )
    {
        await using var client = await Start( script, "uncaught" );

        Assert.AreEqual( calls, await client.WaitForStop( "exception" ) );
        Assert.AreEqual( value, (string) (await client.Variable( name ))["value"] );

        await client.Continue();
        Assert.AreEqual( 1, await client.WaitForEnd() );
    }

    [TestMethod]
    public async Task Uncaught_ShouldStop_BeforeFinally()
    {
        await using var client = await Start( "var log = \"\";\ntry {\n    throw new Exception( \"x\" );\n} finally {\n    Console.WriteLine( \"cleaned\" );\n}", "uncaught" );

        await client.WaitForStop( "exception" );
        Assert.DoesNotContain( "cleaned", client.Output( "stdout" ) );

        await client.Continue();
        await client.WaitForEnd();
        Assert.Contains( "cleaned", client.Output( "stdout" ) );
    }

    [TestMethod]
    public async Task Stop_ShouldNotChangeVariables()
    {
        await using var client = await Start( "var n = 4;\nthrow new Exception( \"x\" );", "uncaught" );

        await client.WaitForStop( "exception" );

        Assert.AreEqual( "The script stopped at an exception, so its variables can't be changed.", await client.EvaluateError( "n = 5", "repl" ) );
        Assert.AreEqual( "readOnly", (string) (await client.Variable( "n" ))["presentationHint"]!["attributes"]![0] );
    }

    [TestMethod]
    public async Task Uncaught_ShouldStop_WhenAFunctionCallsItselfWithoutEnd()
    {
        await using var client = await Start( "int f( int n ) {\n    return f( n + 1 ) + 1;\n}\nf( 1 );", "all", "uncaught" );

        await client.WaitForStop( "exception" );
        Assert.AreEqual( "System.InsufficientExecutionStackException", (string) (await client.Request( "exceptionInfo", new JsonObject { ["threadId"] = 1 } ))["exceptionId"] );

        await client.Continue();
        Assert.AreEqual( 1, await client.WaitForEnd() );
    }

    // The JIT of .NET takes very long for this when each statement is watched. It is quick again with more loops, because it
    // does not optimize code of that size.

    [TestMethod]
    public void ErrorStops_ShouldNotWatchAllStatements_WhenManyAreInsideEachOther()
    {
        Assert.AreEqual( 10, WatchesInside( Nested( 9, "n += 5;" ) ) ); // all of them
        Assert.IsLessThan( 8, WatchesInside( Nested( 30, "n += 5;" ) ) );
        Assert.IsLessThan( 8, WatchesInside( $"{string.Concat( Enumerable.Repeat( "new Func<int>( () => ", 30 ) )}5{string.Concat( Enumerable.Repeat( " )()", 30 ) )};" ) );
    }

    private static int WatchesInside( string script )
    {
        var config = new XsConfig( TypeResolver.Create( typeof( Enumerable ).Assembly ) ) { Extensions = [.. XsExtensions.Extensions()] };
        var options = new XsCompileOptions { Debugger = new XsDebugger { BreakMode = BreakMode.Statements, Breakpoints = [], TrackCalls = true, Handler = _ => { } } };
        var counter = new WatchCounter();

        counter.Visit( ErrorStops.AddTo( new XsParser( config ).Parse( script, null, options ), null ) );
        return counter.Most;
    }

    private sealed class WatchCounter : ExpressionVisitor
    {
        private int _count;

        public int Most { get; private set; }

        protected override Expression VisitTry( TryExpression node )
        {
            var isWatch = node.Handlers is [{ Filter: not null }];

            _count += isWatch ? 1 : 0;
            Most = Math.Max( Most, _count );
            base.VisitTry( node );
            _count -= isWatch ? 1 : 0;
            return node;
        }
    }

    // Only the outer statements are watched there, and none of the stops may get lost

    [TestMethod]
    [DataRow( "var last = 0;\nn = 1 / last;", 18, "last" )]
    [DataRow( "try {\nwhile ( 1 / n > 0 ) { n++; }\n} catch ( DivideByZeroException e ) { n = 1; }", 18, "i0" )]
    [DataRow( "try {\nif ( n == 0 ) {\nif ( 1 / n > 0 ) { n++; }\n}\n} catch ( DivideByZeroException e ) { n = 1; }", 19, "i0" )]
    [DataRow( "var f = () => {\nif ( n == 0 ) {\nif ( 1 / n > 0 ) { n++; }\n}\n};\ntry { f(); } catch ( DivideByZeroException e ) { n = 1; }", 19, "i0" )]
    [DataRow( "var f = new Lazy<int>( () => {\nif ( n == 0 ) {\nif ( 1 / n > 0 ) { n++; }\n}\nn;\n} );\ntry { f.Value; } catch ( DivideByZeroException e ) { n = 1; }", 19, "n" )]
    [DataRow( "var e = enumerable {\nif ( n == 0 ) {\nif ( 1 / n > 0 ) { n++; }\n}\nyield n;\n};\ntry { e.Count(); } catch ( DivideByZeroException e ) { n = 1; }", 19, "i0" )]
    [DataRow( "var t = async {\nif ( n == 0 ) {\nif ( 1 / n > 0 ) { n++; }\n}\nawait Task.Yield();\n};\ntry { t.Wait(); } catch ( AggregateException e ) { n = 1; }", 19, "i0" )]
    public async Task All_ShouldStop_WhenManyStatementsAreInsideEachOther( string code, int line, string variable )
    {
        await using var client = await Start( Nested( 15, code ), "all" );

        Assert.AreEqual( $" {line}", Regex.Match( await client.WaitForStop( "exception" ), " \\d+" ).Value );
        Assert.AreEqual( "0", (string) (await client.Variable( variable ))["value"] );
    }

    private static string Nested( int count, string code ) =>
        $"var n = 0;\n{string.Concat( Enumerable.Range( 0, count ).Select( i => $"for ( var i{i} = 0; i{i} < 1; i{i}++ ) {{\n" ) )}{code}\n{string.Concat( Enumerable.Repeat( "}", count ) )}\nn;";

    [TestMethod]
    public async Task Watch_ShouldNotStop_WhenItThrows()
    {
        await using var client = await Start( "int f( int n ) {\n    return 10 / n;\n}\nvar x = 1;\ndebug();\nf( x );", "all", "uncaught" );

        await client.WaitForStop();
        Assert.Contains( "divide by zero", await client.EvaluateError( "f( 0 )" ) );

        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
    }

    [TestMethod]
    public async Task Script_ShouldRunToItsEnd_WithoutAChoice()
    {
        await using var client = await Start( "var n = 4;\nthrow new Exception( \"x\" );" );

        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.IsFalse( client.Events.Any( item => (string) item["event"] == "stopped" ) );
    }

    [TestMethod]
    [DataRow( "enumerable { for ( var i = 1; i < 4; i++ ) { Span<int> s = [i, 2]; yield s[0]; } }.Sum();", "6" )]
    [DataRow( "enumerable { foreach ( var i in [1, 2] ) { Span<int> s = [i, 2]; yield s[0]; } }.Sum();", "3" )]
    [DataRow( "async { var n = 0; for ( var i = 1; i < 4; i++ ) { Span<int> s = [i, 2]; n += await Task.FromResult( s[0] ); } n; }.Result;", "6" )]
    public async Task Script_ShouldRun_WithASpanInALoopThatWaits( string script, string result )
    {
        await using var client = await Start( script, "uncaught" );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.Contains( $"Result: {result}", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task ExceptionInfo_ShouldHaveTheInnerErrors()
    {
        await using var client = await Start( "throw new Exception( \"outer\", new ArgumentException( \"inner\" ) );", "uncaught" );

        await client.WaitForStop( "exception" );
        var details = (await client.Request( "exceptionInfo", new JsonObject { ["threadId"] = 1 } ))["details"]!;

        Assert.AreEqual( "outer", (string) details["message"] );
        Assert.AreEqual( "inner", (string) details["innerException"]![0]!["message"] );
        Assert.AreEqual( "System.ArgumentException", (string) details["innerException"]![0]!["fullTypeName"] );
    }
}
