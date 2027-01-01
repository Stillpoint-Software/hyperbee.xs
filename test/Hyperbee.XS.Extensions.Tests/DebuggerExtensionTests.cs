using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class DebuggerExtensionTests
{
    public static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public async Task AsyncFunction_ShouldReportItsStartAndEnd( CompilerType compiler )
    {
        const string script = """
            var inner = () => 5;
            var f = () => async { await Task.Delay( 200 ); inner(); };
            async { (await f()) + (await f()); };
            """;

        var calls = new List<string>();
        using var returned = new SemaphoreSlim( 0 );

        var debugger = new XsDebugger
        {
            FunctionHandler = call =>
            {
                // The rest of f runs on another thread, which can get here before f has returned

                if ( call is { Kind: FunctionCallKind.Enter, Name: "inner" } )
                    returned.Wait( TimeSpan.FromSeconds( 10 ) );

                lock ( calls )
                    calls.Add( $"{call.Kind} {call.Name} {call.Depth}" );

                if ( call is { Kind: FunctionCallKind.Exit, Name: "f" } )
                    returned.Release();
            }
        };

        Assert.AreEqual( 10, await Compile<Func<Task<int>>>( script, debugger, compiler )() );

        // f ends when it returns its task, and calls inner later

        const string call = "Enter f 1|Exit f 1|Enter inner 2|Exit inner 2";
        Assert.AreEqual( $"{call}|{call}", string.Join( "|", calls ) );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public async Task SetVariable_ShouldLastOverAnAwait( CompilerType compiler )
    {
        const string script = """
            async {
                var x = 1;
                await Task.Delay( 5 );
                await Task.Delay( 5 );
                x;
            };
            """;

        var debugger = Stops( stop => stop.SetVariable( "x", 42 ), 4 );

        Assert.AreEqual( 42, await Compile<Func<Task<int>>>( script, debugger, compiler )() );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void SetVariable_ShouldChangeTheVariableOfALoop( CompilerType compiler )
    {
        const string script = """
            var sum = 0;
            foreach ( var x in new int[] { 1, 2, 3 } ) {
                sum += x;
            }
            for ( var i = 0; i < 10; i++ ) {
                sum += 100;
            }
            sum;
            """;

        var debugger = new XsDebugger
        {
            BreakMode = BreakMode.Statements,
            Handler = stop =>
            {
                if ( stop.Line == 3 && (int) stop.Variables["x"] == 2 )
                    stop.SetVariable( "x", 20 );

                if ( stop.Line == 6 )
                    stop.SetVariable( "i", 9 );
            }
        };

        Assert.AreEqual( 124, Run( script, debugger, compiler ) );
    }

    [TestMethod]
    public void SetVariable_ShouldRefuse_AUsingVariable()
    {
        var debugger = Stops( stop =>
        {
            var error = Assert.ThrowsExactly<ArgumentException>( () => stop.SetVariable( "s", new MemoryStream() ) );
            Assert.Contains( "The variable 's' can't be changed.", error.Message );
        }, 2 );

        Assert.AreEqual( 5, Run( "using ( var s = new MemoryStream() ) {\n5; }\n5;", debugger ) );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Debug_ShouldChangeAVariable( CompilerType compiler )
    {
        var debugger = new XsDebugger { BreakMode = BreakMode.Call, Handler = stop => stop.SetVariable( "x", 42 ) };

        Assert.AreEqual( 42, Run( "var x = 1;\ndebug( x == 1 );\nx;", debugger, compiler ) );
    }

    [TestMethod]
    [DataRow( BreakMode.None, BreakMode.Call, "4" )]
    [DataRow( BreakMode.Call, BreakMode.None, "1" )]
    [DataRow( BreakMode.Call, BreakMode.Call, "1,4" )]
    [DataRow( BreakMode.Call, BreakMode.Statements, "1,3,4" )]
    [DataRow( BreakMode.Statements, BreakMode.Call, "1,2,4" )]
    [DataRow( BreakMode.None, BreakMode.None, "" )]
    public void Debug_ShouldFollowTheMode_WhileTheScriptRuns( BreakMode first, BreakMode second, string expected )
    {
        var lines = new List<int>();
        var debugger = new XsDebugger { BreakMode = BreakMode.None, Handler = stop => lines.Add( stop.Line ) };
        var run = Xs.Compile<Action<Action>>( "debug();\nswitchMode();\n1;\ndebug();", ["switchMode"], new XsCompileOptions { Debugger = debugger } );

        debugger.BreakMode = first;
        run( () => debugger.BreakMode = second );

        Assert.AreEqual( expected, string.Join( ",", lines ) );
    }

    [TestMethod]
    [DataRow( BreakMode.Call, 1 )]
    [DataRow( BreakMode.Statements, 0 )]
    [DataRow( BreakMode.None, 0 )]
    public void Debug_ShouldTestItsConditionOnlyWhereItStops( BreakMode mode, int expected )
    {
        var debugger = new XsDebugger { BreakMode = mode, Handler = _ => { } };

        Assert.AreEqual( expected, Run( "var n = 0;\ndebug( n++ > 5 );\nn;", debugger ) );
    }

    [TestMethod]
    public void Debug_ShouldFollowTheBreakpoints()
    {
        var lines = new List<int>();
        var debugger = new XsDebugger { Breakpoints = [new( 2 )], Handler = stop => lines.Add( stop.Line ) };

        Run( "debug();\ndebug();\ndebug();\n1;", debugger );
        debugger.Breakpoints = [new( 3 )];
        Run( "debug();\ndebug();\ndebug();\n1;", debugger );

        CollectionAssert.AreEqual( new[] { 2, 3 }, lines );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Debug_ShouldStop_BesideBreakpoints( CompilerType compiler )
    {
        const string script = "var n = 0;\ndebug();\nn++;\ndebug( n > 5 );\ndebug( n == 1 );\nn;";

        Assert.AreEqual( "2,3,5", StopsOf( script, [new( 3 )], compiler ) );
        Assert.AreEqual( "2,5", StopsOf( script, [], compiler ) );
    }

    [TestMethod]
    [DataRow( "debug();\n1;", "1,2" )]
    [DataRow( "debug( false );\n1;", "1,2" )] // the breakpoint has no condition
    [DataRow( "if ( true ) { debug(); }\n1;", "1,1,2" )] // the if, and the call in it
    [DataRow( "if ( true )\n    debug();\n1;", "1,2" )]
    [DataRow( "var f = ( int x ) => {\n    debug();\n    return x;\n};\nf( 1 );", "1,2" )]
    public void Debug_ShouldStopOnce_WhereABreakpointIs( string script, string expected )
    {
        Assert.AreEqual( expected, StopsOf( script, [new( 1 ), new( 2 )] ) );
    }

    [TestMethod]
    [DataRow( "all" )]
    [DataRow( "none" )]
    [DataRow( "call" )]
    public void Debug_ShouldStopOnce_WhenTheHandlerChangesTheBreakpoints( string change )
    {
        var lines = new List<int>();
        XsDebugger debugger = null;

        debugger = new XsDebugger
        {
            BreakMode = BreakMode.Statements,
            Handler = stop =>
            {
                lines.Add( stop.Line );

                if ( stop.Line != 2 )
                    return;

                if ( change == "call" )
                    debugger.BreakMode = BreakMode.Call;
                else
                    debugger.Breakpoints = change == "none" ? [] : null;
            }
        };

        Run( "1;\ndebug();\n3;", debugger );

        Assert.AreEqual( change == "all" ? "1,2,3" : "1,2", string.Join( ",", lines ) );
    }

    // The calls that lead to a stop, in async code

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public async Task Frame_ShouldLastOverAnAwait( CompilerType compiler )
    {
        const string script = """
            var f = ( int x ) => async {
                await Task.Delay( 5 );
                x + 1;
            };
            async {
                var a = 1;
                a = await f( a );
                a = await f( a );
                a;
            };
            """;

        var stacks = new List<string>();
        var debugger = new XsDebugger { TrackCalls = true, BreakMode = BreakMode.Statements, Handler = stop => { lock ( stacks ) stacks.Add( DescribeFrame( stop.Frame ) ); } };

        Assert.AreEqual( 3, await Compile<Func<Task<int>>>( script, debugger, compiler )() );
        Assert.AreEqual( "1|5|6|7|f 2 < 7|f 3 < 7|8|f 2 < 8|f 3 < 8|9", string.Join( "|", stacks ) );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public async Task Frame_ShouldNotMix_WhenTasksRunSideBySide( CompilerType compiler )
    {
        const string script = """
            var g = ( int x ) => {
                return x;
            };
            var f = ( int x ) => async {
                await Task.Delay( x );
                g( x );
            };
            async {
                var a = f( 5 );
                var b = f( 6 );
                await a + await b;
            };
            """;

        var stacks = new List<string>();
        var debugger = new XsDebugger
        {
            TrackCalls = true,
            BreakMode = BreakMode.Statements,
            Breakpoints = [new( 2 )],
            Handler = stop => { lock ( stacks ) stacks.Add( DescribeFrame( stop.Frame ) ); }
        };

        Assert.AreEqual( 11, await Compile<Func<Task<int>>>( script, debugger, compiler )() );
        Assert.AreEqual( "g 2 < f 6 < 10|g 2 < f 6 < 9", string.Join( "|", stacks.Order() ) );
    }

    private static string DescribeFrame( DebugFrame frame )
    {
        var texts = new List<string>();

        for ( ; frame != null; frame = frame.Caller )
            texts.Add( $"{frame.Name} {frame.Line}".Trim() );

        return string.Join( " < ", texts );
    }

    private static string StopsOf( string script, List<XsDebugger.Breakpoint> breakpoints, CompilerType compiler = CompilerType.System )
    {
        var lines = new List<int>();

        Run( script, new XsDebugger { BreakMode = BreakMode.Statements, Breakpoints = breakpoints, Handler = stop => lines.Add( stop.Line ) }, compiler );
        return string.Join( ",", lines );
    }

    // The checks for the interrupt and for the debugger must not change what a script means

    [TestMethod]
    [DataRow( "Func<int, byte> f = x => 5; f( 1 );" )]
    [DataRow( "Func<int, byte?> f = x => 5; f( 1 );" )]
    [DataRow( "Func<int, DayOfWeek> f = x => 0; f( 1 );" )]
    [DataRow( "Func<int, string> f = x => null; f( 1 ) ?? \"none\";" )]
    [DataRow( "Func<int, int> f = x => throw new ArgumentException( \"a\" ); try { f( 1 ); } catch ( ArgumentException ) { 7; }" )]
    [DataRow( "Func<int, int> f = x => { throw new ArgumentException( \"a\" ); }; try { f( 1 ); } catch ( ArgumentException ) { 7; }" )]
    [DataRow( "Func<int, int> f = x => { x++; throw new ArgumentException( \"a\" ); }; try { f( 1 ); } catch ( ArgumentException ) { 7; }" )]
    [DataRow( "Func<int, int> f = x => { if ( x > 5 ) { throw new ArgumentException( \"a\" ); } else { throw new ArgumentException( \"b\" ); } }; try { f( 1 ); } catch ( ArgumentException ) { 7; }" )]
    [DataRow( "Func<Func<int, int>> f = () => x => x + 1; f()( 4 );" )]
    [DataRow( "Func<int, Func<int, byte>> f = x => y => 5; f( 1 )( 2 );" )]
    [DataRow( "Func<int, long> f = x => { if ( x > 1 ) { return 5; } return 6; }; f( 2 );" )]
    [DataRow( "new List<int> { 1, 2 }.ConvertAll( x => x + 1 ).Count;" )]
    [DataRow( "new int[] { 1, 2 }.Select( x => x > 1 ? x : 0 ).Sum();" )]
    public void Script_ShouldGiveTheSameResult_WithInterruptsOrADebugger( string script )
    {
        var expected = Compile( new XsCompileOptions() );

        Assert.AreEqual( expected, Compile( new XsCompileOptions { Interruptible = true } ) );

        foreach ( var mode in Enum.GetValues<BreakMode>() )
        {
            var debugger = new XsDebugger { BreakMode = mode, Handler = _ => { }, FunctionHandler = _ => { } };

            Assert.AreEqual( expected, Compile( new XsCompileOptions { Debugger = debugger } ) );
            Assert.AreEqual( expected, Compile( new XsCompileOptions { Debugger = debugger, Interruptible = true } ) );
        }

        object Compile( XsCompileOptions options ) => Xs.Compile<Func<CancellationToken, object>>( script, ["cancellation"], options )( CancellationToken.None );
    }

    // A span can't be stored in an object, so the debugger can't show it

    [TestMethod]
    [DataRow( "var x = 5;\nvar s = \"abc\".AsSpan();\nx += s.Length;\nx;", 8, "x|x|x|x" )]
    [DataRow( "Span<int> s = [40, 0, 2];\ns.Length + 39;", 42, "|" )]
    [DataRow( "int F( string t )\n{\n    var s = t.AsSpan( 1 );\n    return s.Length;\n}\nF( \"abc\" );", 2, "F|F,t|F,t" )]
    [DataRow( "var f = () => {\n    var s = \"abc\".AsSpan();\n    return s.Length;\n};\nf();", 3, "f|f||" )]
    [DataRow( "async {\n    var s = \"abc\".AsSpan();\n    var n = s.Length;\n    await Task.Delay( 1 );\n    n;\n}.Result;", 3, "||n|n|n" )]
    public void Stop_ShouldLeaveOutASpan( string script, int expected, string shown )
    {
        foreach ( var compiler in new[] { CompilerType.Hyperbee, CompilerType.System } )
        {
            var names = new List<string>();
            var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Handler = stop => names.Add( string.Join( ",", stop.Variables.Keys.Order() ) ) };

            Assert.AreEqual( expected, Run( script, debugger, compiler ) );
            Assert.AreEqual( shown, string.Join( "|", names ) );
        }
    }

    [TestMethod]
    [DataRow( "var x = 1; using var m = new MemoryStream(); if ( x > 5 ) { return 1; }" )]
    [DataRow( "var x = 1; { using var m = new MemoryStream(); if ( x > 5 ) { return 1; } }" )]
    [DataRow( "var f = ( int x ) => { using var m = new MemoryStream(); if ( x > 5 ) { return 1; } }; f( 1 );" )]
    [DataRow( "async { var x = 1; using var m = new MemoryStream(); if ( x > 5 ) { return 1; } };" )]
    public void Script_ShouldBeRefused_AlsoWithADebugger( string script )
    {
        var expected = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        var actual = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script, new XsDebugger() ) );

        Assert.Contains( "can end without a value", expected.Message );
        Assert.AreEqual( expected.Message, actual.Message );
    }

    [TestMethod]
    public void Break_ShouldStop_AtTheEndOfACase()
    {
        var lines = new List<string>();
        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Handler = stop => lines.Add( $"{stop.Line} {string.Join( ",", stop.Variables.Select( item => $"{item.Key}={item.Value}" ).Order() )}" ) };

        Assert.AreEqual( 7, Run( "var y = 0;\nswitch ( 2 )\n{\n    case 1:\n        break;\n    case 2:\n        var z = 7;\n        y = z;\n        break;\n}\ny;", debugger ) );
        Assert.AreEqual( "1 y=0|2 y=0|7 y=0,z=0|8 y=0,z=7|9 y=7,z=7|11 y=7", string.Join( "|", lines ) );
    }

    private static XsDebugger Stops( Action<DebugBreak> handler, int line ) => new()
    {
        BreakMode = BreakMode.Statements,
        Breakpoints = [new( line )],
        Handler = stop => handler( stop )
    };

    private static int Run( string script, XsDebugger debugger, CompilerType compiler = CompilerType.System ) =>
        Compile<Func<int>>( script, debugger, compiler )();

    public enum CompilerType
    {
        Hyperbee,
        System,
        Interpret
    }

    [TestMethod]
    public void Locations_ShouldHaveTheStatementsOfExtensions()
    {
        var locations = new HashSet<DebugLocation>();

        Xs.Parse( "foreach ( var x in new int[] { 1 } ) {\n    x;\n}\nasync {\n    using var s = new MemoryStream();\n    debug();\n};\n1;", new XsDebugger { Locations = locations } );

        Assert.AreEqual( "1 1,2 5,4 1,5 5,6 5,8 1", string.Join( ",", locations.OrderBy( location => location.Line ).Select( location => $"{location.Line} {location.Column}" ) ) );
    }

    // Every line of these scripts runs, so the script stops at each place that is listed

    [TestMethod]
    [DataRow( "var t = 0;\nvar s = new[] { 1, 2 }.AsSpan();\n\nforeach ( var x in s )\n{\n    t += x;\n    s[0]\n        = 5;\n}\nt;", 3, "1,2,4,5,6,7,10" )]
    [DataRow( "var t = 0;\nvar s = new[] { 1, 2 };\n\nforeach ( var x in s )\n{\n    t += x;\n    s[0]\n        = 5;\n}\nt;", 3, "1,2,4,5,6,7,10" )]
    [DataRow( "Span<int> s = [1, 2];\ns[^1]++;\nif ( s is [1, .. var rest] )\n{\n    s[0] = rest[0];\n}\ns[0];", 3, "1,2,3,4,5,7" )]
    [DataRow( "async\n{\n    ReadOnlySpan<char> s = \"abc\";\n    var n = 0;\n    foreach ( var c in s )\n    {\n        var add = () => {\n            n++;\n        };\n        add();\n    }\n    await Task.Delay( 1 );\n    n;\n}.Result;", 3, "1,3,4,5,6,7,8,10,12,13" )]
    [DataRow( "enumerable {\n    yield 1;\n    {\n        Span<int> s = [1, 2];\n        var x = s[1];\n        yield x;\n    }\n}.Sum();", 3, "1,2,3,4,5,6" )]
    public void Locations_ShouldBeWhereAScriptWithSpansStops( string script, int expected, string lines )
    {
        foreach ( var compiler in new[] { CompilerType.Hyperbee, CompilerType.System } )
        {
            var stops = new HashSet<int>();
            var locations = new HashSet<DebugLocation>();
            var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Locations = locations, Handler = stop => stops.Add( stop.Line ) };

            Assert.AreEqual( expected, Run( script, debugger, compiler ) );
            Assert.AreEqual( lines, string.Join( ",", stops.Order() ) );
            Assert.AreEqual( lines, string.Join( ",", locations.Select( location => location.Line ).Distinct().Order() ) );
        }
    }

    private static T Compile<T>( string script, XsDebugger debugger, CompilerType compiler ) where T : Delegate
    {
        var lambda = Expression.Lambda<T>( Xs.Parse( script, debugger ) );

        return compiler == CompilerType.Hyperbee
            ? HyperbeeCompiler.Compile( lambda )
            : lambda.Compile( preferInterpretation: compiler == CompilerType.Interpret );
    }
}
