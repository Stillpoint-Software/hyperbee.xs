using System.Linq.Expressions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.Tests;

[TestClass]
public class DebuggerTests
{
    private const CompilerType Hyperbee = CompilerType.Hyperbee;
    private const CompilerType System = CompilerType.System;
    private const CompilerType Interpret = CompilerType.Interpret;

    public TestContext TestContext { get; set; }

    public static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    // Entering and leaving a function

    [TestMethod]
    [DataRow( Hyperbee )]
    [DataRow( System )]
    [DataRow( Interpret )]
    public void Function_ShouldReportEachCall( CompilerType compiler )
    {
        var calls = Calls( compiler, "var twice = ( int x ) => x * 2;\nvar next = ( int x ) => twice( x ) + 1;\nnext( 5 );", out var result );

        Assert.AreEqual( 11, result );
        Assert.AreEqual( "Enter next 1 (2 12)|Enter twice 2 (1 13)|Exit twice 2 (1 13)|Exit next 1 (2 12)", calls );
    }

    [TestMethod]
    [DataRow( Hyperbee )]
    [DataRow( System )]
    [DataRow( Interpret )]
    public void Function_ShouldReportItsDepth_WhenItCallsItself( CompilerType compiler )
    {
        var calls = Calls( compiler, "Func<int, int> down = x => x == 0 ? 0 : down( x - 1 );\ndown( 2 );", out _ );

        Assert.AreEqual( "Enter down 1|Enter down 2|Enter down 3|Exit down 3|Exit down 2|Exit down 1", calls.Replace( " (1 23)", "" ) );
    }

    [TestMethod]
    [DataRow( Hyperbee )]
    [DataRow( System )]
    [DataRow( Interpret )]
    public void Function_ShouldReportItsEnd_WhenItThrows( CompilerType compiler )
    {
        var calls = Calls( compiler,
            "Func<int, int> fail = x => throw new ArgumentException();\nvar outer = () => fail( 1 );\nvar r = 0;\ntry { r = outer(); } catch ( ArgumentException ) { r = 7; }\nvar after = () => r;\nafter();", out var result );

        Assert.AreEqual( 7, result );
        Assert.AreEqual( "Enter outer 1 (2 13)|Enter fail 2 (1 23)|Exit fail 2 (1 23)|Exit outer 1 (2 13)|Enter after 1 (5 13)|Exit after 1 (5 13)", calls );
    }

    [TestMethod]
    [DataRow( Hyperbee )]
    [DataRow( System )]
    [DataRow( Interpret )]
    public void Function_ShouldReportItsEnd_WhenItReturnsEarly( CompilerType compiler )
    {
        var calls = Calls( compiler, "var f = ( int x ) => { if ( x > 1 ) { return 5; } return x; };\nf( 2 ) + f( 1 );", out var result );

        Assert.AreEqual( 6, result );
        Assert.AreEqual( "Enter f 1|Exit f 1|Enter f 1|Exit f 1", calls.Replace( " (1 9)", "" ) );
    }

    [TestMethod]
    public void Function_ShouldHaveTheNameItWasAssignedTo()
    {
        Assert.AreEqual( "Enter f 1 (2 5)|Exit f 1 (2 5)", Calls( System, "Func<int, int> f = null;\nf = x => x;\nf( 1 );", out _ ) );
    }

    [TestMethod]
    public void Function_ShouldKeepItsName_WhenItIsConverted()
    {
        Assert.AreEqual( "Enter f 1 (1 21)|Exit f 1 (1 21)", Calls( System, "Func<int, byte> f = x => 5; int r = f( 1 ); r;", out var result ) );
        Assert.AreEqual( 5, result );
    }

    [TestMethod]
    public void Function_ShouldHaveNoName_WhenItIsAnArgument()
    {
        Assert.AreEqual( "Enter ? 1 (1 28)|Exit ? 1 (1 28)", Calls( System, "new int[] { 5 }.Select(    x => x + 1 ).First();", out var result ) );
        Assert.AreEqual( 6, result );
    }

    [TestMethod]
    public void Function_ShouldBeReported_InEveryMode()
    {
        foreach ( var mode in Enum.GetValues<BreakMode>() )
            Assert.AreEqual( "Enter f 1 (1 9)|Exit f 1 (1 9)", Calls( System, "var f = () => 1; f();", out _, mode ) );
    }

    [TestMethod]
    public void Function_ShouldMatchStartAndEnd_WhenTheHandlerChangesDuringACall()
    {
        var calls = new List<string>();
        XsDebugger debugger = null;

        debugger = new XsDebugger
        {
            BreakMode = BreakMode.Statements,
            Breakpoints = [new( 2 )],
            Handler = _ => debugger.FunctionHandler = call => calls.Add( $"{call.Kind} {call.Name} {call.Depth}" )
        };

        // It starts to listen inside f, so it hears of g and not of the end of f

        Assert.AreEqual( 5, Run( System, "var g = () => 5; var f = () => {\n g(); };\nf();", debugger ) );
        Assert.AreEqual( "Enter g 1|Exit g 1", string.Join( "|", calls ) );
    }

    [TestMethod]
    public void Function_ShouldKeepItsDepth_OnEachThread()
    {
        var depths = new global::System.Collections.Concurrent.ConcurrentBag<int>();
        var debugger = new XsDebugger { FunctionHandler = call => depths.Add( call.Depth ) };
        var run = Expression.Lambda<Func<int>>( Xs.Parse( "var g = () => 5; var f = () => g(); f();", debugger ) ).Compile();

        Parallel.For( 0, 200, _ => run() );

        Assert.HasCount( 800, depths );
        Assert.AreEqual( 400, depths.Count( depth => depth == 1 ) );
        Assert.AreEqual( 400, depths.Count( depth => depth == 2 ) );
    }

    // Changing a variable

    [TestMethod]
    [DataRow( Hyperbee, "var x = 1;\nx;" )]
    [DataRow( System, "var x = 1;\nx;" )]
    [DataRow( Interpret, "var x = 1;\nx;" )]
    [DataRow( Hyperbee, "var x = 1;\nvar f = () => x;\nx = 2;\nf();" )]
    [DataRow( System, "var x = 1;\nvar f = () => x;\nx = 2;\nf();" )]
    [DataRow( Interpret, "var x = 1;\nvar f = () => x;\nx = 2;\nf();" )]
    [DataRow( Hyperbee, "var f = ( int x ) => {\n return x;\n};\nf( 1 );" )]
    [DataRow( System, "var f = ( int x ) => {\n return x;\n};\nf( 1 );" )]
    [DataRow( Interpret, "var f = ( int x ) => {\n return x;\n};\nf( 1 );" )]
    [DataRow( Hyperbee, "int? x = null;\nx ?? 5;" )]
    [DataRow( System, "int? x = null;\nx ?? 5;" )]
    [DataRow( Interpret, "int? x = null;\nx ?? 5;" )]
    [DataRow( System, "object x = \"a\";\nx is int n ? n : 0;" )]
    [DataRow( System, "var x = 1;\nif ( x == 42 ) {\n x; } else { 0; }" )]
    public void SetVariable_ShouldChangeWhatTheScriptReads( CompilerType compiler, string script )
    {
        var last = script.Count( character => character == '\n' ) + 1;
        var debugger = Stops( stop =>
        {
            if ( stop.Variables.ContainsKey( "x" ) && (stop.Line == last || stop.Line == 2) )
            {
                stop.SetVariable( "x", 42 );
                Assert.AreEqual( 42, stop.Variables["x"] );
            }
        } );

        Assert.AreEqual( 42, Run( compiler, script, debugger ) );
    }

    [TestMethod]
    public void SetVariable_ShouldChangeAnInput()
    {
        var debugger = Stops( stop => stop.SetVariable( "x", 42 ) );
        var run = Xs.Compile<Func<int, int>>( "x + 1;", ["x"], new XsCompileOptions { Debugger = debugger } );

        Assert.AreEqual( 43, run( 1 ) );
    }

    [TestMethod]
    public void SetVariable_ShouldChangeOnlyThatVariable()
    {
        var debugger = Stops( stop => stop.SetVariable( "b", 40 ), 3 );

        Assert.AreEqual( 41, Run( System, "var a = 1;\nvar b = 2;\na + b;", debugger ) );
    }

    [TestMethod]
    public void SetVariable_ShouldTakeNull()
    {
        var debugger = Stops( stop => stop.SetVariable( "s", null ), 2 );

        Assert.AreEqual( 7, Run( System, "var s = \"abc\";\ns?.Length ?? 7;", debugger ) );
    }

    [TestMethod]
    [DataRow( "x", "a", "The variable 'x' is an 'int' and can't be set to a 'string'." )]
    [DataRow( "x", 5L, "The variable 'x' is an 'int' and can't be set to a 'long'." )]
    [DataRow( "x", null, "The variable 'x' is an 'int' and can't be set to null." )]
    [DataRow( "y", 5, "There is no variable 'y' where the script stopped." )]
    [DataRow( null, 5, "There is no variable '' where the script stopped." )]
    [DataRow( "k", 5, "The variable 'k' can't be changed." )]
    public void SetVariable_ShouldRefuse( string name, object value, string message )
    {
        var debugger = Stops( stop => Assert.Contains( message, Assert.ThrowsExactly<ArgumentException>( () => stop.SetVariable( name, value ) ).Message ), 3 );

        Assert.AreEqual( 3, Run( System, "var x = 1;\nconst int k = 2;\nx + k;", debugger ) );
    }

    [TestMethod]
    public void SetVariable_ShouldRefuse_AfterTheStop()
    {
        var kept = default( DebugBreak );

        Run( System, "var x = 1;\nx;", Stops( stop => kept = stop, 2 ) );

        Assert.ThrowsExactly<InvalidOperationException>( () => kept.SetVariable( "x", 5 ) );
        Assert.ThrowsExactly<InvalidOperationException>( () => default( DebugBreak ).SetVariable( "x", 5 ) );
    }

    // On and off while the script runs

    [TestMethod]
    [DataRow( BreakMode.None, BreakMode.Statements, "3,4" )]
    [DataRow( BreakMode.Call, BreakMode.Statements, "3,4" )]
    [DataRow( BreakMode.Statements, BreakMode.None, "1,2" )]
    [DataRow( BreakMode.Statements, BreakMode.Call, "1,2" )]
    [DataRow( BreakMode.None, BreakMode.None, "" )]
    [DataRow( BreakMode.Statements, BreakMode.Statements, "1,2,3,4" )]
    public void BreakMode_ShouldCount_WhileTheScriptRuns( BreakMode first, BreakMode second, string expected )
    {
        var lines = new List<int>();
        var debugger = new XsDebugger { BreakMode = BreakMode.None, Handler = stop => lines.Add( stop.Line ) };
        var run = Xs.Compile<Action<Action>>( "1;\nswitchMode();\n2;\n3;", ["switchMode"], new XsCompileOptions { Debugger = debugger } );

        debugger.BreakMode = first;
        run( () => debugger.BreakMode = second );

        Assert.AreEqual( expected, string.Join( ",", lines ) );
    }

    [TestMethod]
    public void Script_ShouldHaveNoStopPoints_WithoutADebugger()
    {
        var text = Xs.Parse( "var f = ( int x ) => x; f( 1 );" ).ToString();

        Assert.IsFalse( new PointFinder().Has( Xs.Parse( "var f = ( int x ) => x; f( 1 );" ) ), text );
        Assert.IsTrue( new PointFinder().Has( Xs.Parse( "var f = ( int x ) => x; f( 1 );", new XsDebugger() ) ) );
    }

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task Breakpoints_ShouldChange_WhileAnotherThreadRunsTheScript()
    {
        using var stop = new CancellationTokenSource();

        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Breakpoints = [new( 99 )], Handler = _ => { } };
        var run = Expression.Lambda<Func<int>>( Xs.Parse( "var t = 0;\nt += 1;\nt += 1;\nt;", debugger ) ).Compile();

        var change = Task.Run( () =>
        {
            while ( !stop.IsCancellationRequested )
            {
                debugger.Breakpoints = null;
                debugger.Breakpoints = [new( 99 )];
            }
        }, TestContext.CancellationToken );

        try
        {
            for ( var i = 0; i < 300_000; i++ )
                Assert.AreEqual( 2, run() );
        }
        finally
        {
            await stop.CancelAsync();
            await change;
        }
    }

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task FunctionHandler_ShouldChange_WhileAnotherThreadRunsTheScript()
    {
        using var stop = new CancellationTokenSource();

        var debugger = new XsDebugger();
        var run = Expression.Lambda<Func<int>>( Xs.Parse( "var f = () => 1;\nf() + f();", debugger ) ).Compile();

        var change = Task.Run( () =>
        {
            while ( !stop.IsCancellationRequested )
            {
                debugger.FunctionHandler = _ => { };
                debugger.FunctionHandler = null;
            }
        }, TestContext.CancellationToken );

        try
        {
            for ( var i = 0; i < 300_000; i++ )
                Assert.AreEqual( 2, run() );
        }
        finally
        {
            await stop.CancelAsync();
            await change;
        }
    }

    // The calls that lead to a stop

    [TestMethod]
    [DataRow( Hyperbee )]
    [DataRow( System )]
    [DataRow( Interpret )]
    public void Frame_ShouldSayWhereEachCallerIs( CompilerType compiler )
    {
        const string script = "var twice = ( int x ) => {\n    return x * 2;\n};\nvar next = ( int x ) => {\n    var y = 1;\n    return twice( x ) + y;\n};\nvar a = 0;\na = next( 5 );\na;";

        var stacks = Stacks( compiler, script, out var result );

        Assert.AreEqual( 11, result );
        Assert.AreEqual( "1|4|8|9|next 5 < 9|next 6 < 9|twice 2 < next 6 < 9|10", stacks );
    }

    [TestMethod]
    [DataRow( Hyperbee )]
    [DataRow( System )]
    [DataRow( Interpret )]
    public void Frame_ShouldHaveEachCall_WhenAFunctionCallsItself( CompilerType compiler )
    {
        const string script = "Func<int, int> down = null;\ndown = x => {\n    if ( x == 0 ) { return 0; }\n    return down( x - 1 );\n};\ndown( 2 );";

        var stacks = Stacks( compiler, script, out _, [new( 3, new( 21, 21 ) )] );

        Assert.AreEqual( "down 3 < down 4 < down 4 < 6", stacks );
    }

    [TestMethod]
    [DataRow( Hyperbee )]
    [DataRow( System )]
    [DataRow( Interpret )]
    public void Frame_ShouldBeTheCallerAgain_AfterAFunctionThrows( CompilerType compiler )
    {
        const string script = "var fail = ( int x ) => {\n    throw new ArgumentException();\n};\nvar r = 0;\ntry {\n    fail( 1 );\n} catch ( ArgumentException ) {\n    r = 7;\n}\nr;";

        var stacks = Stacks( compiler, script, out _, [new( 2 ), new( 8 ), new( 10 )] );

        Assert.AreEqual( "fail 2 < 6|8|10", stacks );
    }

    [TestMethod]
    public void Frame_ShouldKeepItsId_UntilTheCallEnds()
    {
        var frames = new List<DebugFrame>();
        var debugger = new XsDebugger { TrackCalls = true, BreakMode = BreakMode.Statements, Handler = stop => frames.Add( stop.Frame ) };

        Run( System, "var f = () => {\n    1;\n    return 2;\n};\nf();\nf();", debugger );

        var ids = frames.Select( frame => frame.Id ).Distinct().ToList();

        Assert.AreEqual( "0,0,1,1,0,2,2", string.Join( ",", frames.Select( frame => ids.IndexOf( frame.Id ) ) ) );
        Assert.AreEqual( "0,0,1,1,0,1,1", string.Join( ",", frames.Select( frame => frame.Depth ) ) );
        Assert.AreEqual( frames[1].Id, frames[2].Caller.Id );
    }

    [TestMethod]
    public void Frame_ShouldBeNull_WhenCallsAreNotTracked()
    {
        var debugger = Stops( stop => Assert.IsNull( stop.Frame ) );

        Assert.AreEqual( 1, Run( System, "var f = () => 1;\nf();", debugger ) );
        Assert.IsNull( debugger.CurrentFrame );
    }

    [TestMethod]
    public void CurrentFrame_ShouldSayWhereTheScriptIs_WhenItIsNotStopped()
    {
        var debugger = new XsDebugger { TrackCalls = true, BreakMode = BreakMode.None };
        var where = "";

        var run = Xs.Compile<Action<Action>>( "1;\nvar f = () => {\n    look();\n};\nf();", ["look"], new XsCompileOptions { Debugger = debugger, ScriptName = "a.xs" } );
        run( () => where = $"{debugger.CurrentFrame.ScriptName} {DescribeFrame( debugger.CurrentFrame )}" );

        Assert.AreEqual( "a.xs f 3 < 5", where );
        Assert.AreEqual( "5", DescribeFrame( debugger.CurrentFrame ) );
    }

    [TestMethod]
    public void Frame_ShouldNotMix_OnEachThread()
    {
        var stacks = new global::System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        var debugger = new XsDebugger
        {
            TrackCalls = true,
            BreakMode = BreakMode.Statements,
            Breakpoints = [new( 2 ), new( 5 )],
            Handler = stop => stacks.AddOrUpdate( DescribeFrame( stop.Frame ), 1, ( _, count ) => count + 1 )
        };

        var run = Expression.Lambda<Func<int>>( Xs.Parse( "var g = () => {\n    return 5;\n};\nvar f = () => {\n    return g();\n};\nf();", debugger ) ).Compile();

        Parallel.For( 0, 500, _ => run() );

        Assert.AreEqual( "f 5 < 7=500,g 2 < f 5 < 7=500", string.Join( ",", stacks.OrderBy( item => item.Key ).Select( item => $"{item.Key}={item.Value}" ) ) );
    }

    // Stops that the host decides about

    [TestMethod]
    [DataRow( Hyperbee )]
    [DataRow( System )]
    [DataRow( Interpret )]
    public void StopCondition_ShouldStop_BesideTheBreakpoints( CompilerType compiler )
    {
        var lines = new List<int>();
        var asked = new List<int>();

        var debugger = new XsDebugger
        {
            BreakMode = BreakMode.Statements,
            Breakpoints = [new( 1 )],
            Handler = stop => lines.Add( stop.Line ),
            StopCondition = frame =>
            {
                asked.Add( frame.Line );
                return frame.Line == 3;
            }
        };

        Run( compiler, "1;\n2;\n3;\n4;", debugger );

        Assert.AreEqual( "1,3", string.Join( ",", lines ) );
        Assert.AreEqual( "2,3,4", string.Join( ",", asked ) ); // a breakpoint stops without asking
    }

    [TestMethod]
    [DataRow( BreakMode.None )]
    [DataRow( BreakMode.Call )]
    public void StopCondition_ShouldNotBeAsked_InOtherModes( BreakMode mode )
    {
        var debugger = new XsDebugger { BreakMode = mode, Handler = _ => Assert.Fail(), StopCondition = _ => throw new InvalidOperationException() };

        Assert.AreEqual( 1, Run( System, "1;", debugger ) );
    }

    [TestMethod]
    public void StopCondition_ShouldGetTheCallers_WhenCallsAreTracked()
    {
        var stacks = new List<string>();
        var debugger = new XsDebugger
        {
            TrackCalls = true,
            BreakMode = BreakMode.Statements,
            Breakpoints = [],
            Handler = _ => { },
            StopCondition = frame =>
            {
                stacks.Add( DescribeFrame( frame ) );
                return false;
            }
        };

        Run( System, "var f = () => {\n    return 1;\n};\nf();", debugger );

        Assert.AreEqual( "1|4|f 2 < 4", string.Join( "|", stacks ) );
    }

    // The variables of a stop

    [TestMethod]
    public void VariableDefinitions_ShouldHaveTheTypes()
    {
        var types = "";
        var debugger = Stops( stop => types = string.Join( ",", stop.VariableDefinitions.OrderBy( item => item.Key ).Select( item => $"{item.Key} {item.Value.Type.Name}" ) ), 4 );

        Run( System, "object a = \"text\";\nlong b = 5;\nstring c = null;\n1;", debugger );

        Assert.AreEqual( "a Object,b Int64,c String", types );
        Assert.IsEmpty( default( DebugBreak ).VariableDefinitions );
    }

    private static string Stacks( CompilerType compiler, string script, out int result, List<XsDebugger.Breakpoint> breakpoints = null )
    {
        var stacks = new List<string>();
        var debugger = new XsDebugger { TrackCalls = true, BreakMode = BreakMode.Statements, Breakpoints = breakpoints, Handler = stop => stacks.Add( DescribeFrame( stop.Frame ) ) };

        result = Run( compiler, script, debugger );
        return string.Join( "|", stacks );
    }

    private static string DescribeFrame( DebugFrame frame )
    {
        var texts = new List<string>();

        for ( ; frame != null; frame = frame.Caller )
            texts.Add( $"{frame.Name} {frame.Line}".Trim() );

        return string.Join( " < ", texts );
    }

    // Which script

    [TestMethod]
    public void Stop_ShouldSayWhichScriptItIsIn()
    {
        var stops = new List<string>();
        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Handler = stop => stops.Add( $"{stop.ScriptName ?? "?"}:{stop.Line}" ), FunctionHandler = call => stops.Add( $"{call.Kind} {call.ScriptName}" ) };

        Xs.Compile<Func<int>>( "var f = () => 1; f();", [], new XsCompileOptions { Debugger = debugger, ScriptName = "a.xs" } )();
        Expression.Lambda<Func<int>>( Xs.Parse( "1;", null, new XsCompileOptions { Debugger = debugger, ScriptName = "b.xs" } ) ).Compile()();
        Run( System, "1;", debugger );

        Assert.AreEqual( "a.xs:1,a.xs:1,Enter a.xs,Exit a.xs,b.xs:1,?:1", string.Join( ",", stops ) );
    }

    [TestMethod]
    [DataRow( "a.xs", "a.xs" )]
    [DataRow( "b.xs", "b.xs" )]
    [DataRow( "c.xs", "" )]
    [DataRow( null, "a.xs,b.xs" )]
    public void Breakpoint_ShouldCountForItsScript( string name, string expected )
    {
        var stops = new List<string>();
        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Breakpoints = [new( 2 ) { ScriptName = name }], Handler = stop => stops.Add( stop.ScriptName ) };

        foreach ( var script in new[] { "a.xs", "b.xs" } )
            Xs.Compile<Func<int>>( "1;\n2;", [], new XsCompileOptions { Debugger = debugger, ScriptName = script } )();

        Assert.AreEqual( expected, string.Join( ",", stops ) );
    }

    // Helpers

    private static XsDebugger Stops( Action<DebugBreak> handler, int? line = null ) => new()
    {
        BreakMode = BreakMode.Statements,
        Breakpoints = line == null ? null : [new( line.Value )],
        Handler = stop => handler( stop )
    };

    // Where a script can stop

    [TestMethod]
    public void Locations_ShouldHaveThePlacesWhereTheScriptStops()
    {
        const string script = "var x = 1; // one\n\nx =\n    x +\n    1;\nif ( x > 5 ) {\n    x = 7;\n} else { x = 8; }\nvar f = ( int y ) => {\n    return y;\n};\nx;";

        var locations = new HashSet<DebugLocation>();
        var debugger = new XsDebugger { Locations = locations };

        Xs.Compile<Func<int>>( script, [], new XsCompileOptions { Debugger = debugger, ScriptName = "a.xs" } );

        Assert.AreEqual( "1 1,3 1,6 1,7 5,8 8,8 10,9 1,10 5,12 1", Describe( locations ) );
        Assert.IsTrue( locations.All( location => location.ScriptName == "a.xs" ) );
    }

    [TestMethod]
    [DataRow( "var x = 0;\ntry\n{\n    throw new ArgumentException();\n}\ncatch ( ArgumentException )\n{\n    x = 42;\n}\nx;" )]
    [DataRow( "var x = 0;\nloop\n{\n    x++;\n    if ( x < 2 )\n    {\n        continue;\n    }\n    break;\n}\ngoto end;\nend:\nx;" )]
    [DataRow( "var n = new int[] { 1, 2 }.Select( x => { var y = x; return y; } ).Sum();\nn;" )] // read once for each overload
    [DataRow( "Func<int, long> f = x => {\n    return x;\n};\nf( 1 );\n1;" )]
    [DataRow( "{ { 1; } }\n2;" )]
    public void Locations_ShouldBeWhereTheTreeHasStops( string script )
    {
        var locations = new HashSet<DebugLocation>();
        var tree = Xs.Parse( script, new XsDebugger { Locations = locations } );

        Assert.AreEqual( Describe( new PointFinder().FindStops( tree ) ), Describe( locations ) );
    }

    private static string Describe( IEnumerable<DebugLocation> locations ) =>
        string.Join( ",", locations.OrderBy( location => location.Line ).ThenBy( location => location.Column ).Select( location => $"{location.Line} {location.Column}" ) );

    private static int Run( CompilerType compiler, string script, XsDebugger debugger ) =>
        Expression.Lambda<Func<int>>( Xs.Parse( script, debugger ) ).Compile( compiler )();

    private static string Calls( CompilerType compiler, string script, out int result, BreakMode mode = BreakMode.None )
    {
        var calls = new List<string>();
        var debugger = new XsDebugger { BreakMode = mode, FunctionHandler = call => calls.Add( $"{call.Kind} {call.Name ?? "?"} {call.Depth} ({call.Line} {call.Column})" ) };

        result = Run( compiler, script, debugger );
        return string.Join( "|", calls );
    }

    private sealed class PointFinder : ExpressionVisitor
    {
        private bool _found;
        private readonly HashSet<DebugLocation> _stops = [];

        public HashSet<DebugLocation> FindStops( Expression expression )
        {
            Visit( expression );
            return _stops;
        }

        public bool Has( Expression expression )
        {
            Visit( expression );
            return _found;
        }

        protected override Expression VisitConstant( ConstantExpression node )
        {
            _found |= node.Type.Name is "StopPoint" or "FunctionPoint";

            if ( node.Value is StopPoint point )
                _stops.Add( new DebugLocation( point.ScriptName, point.Line, point.Column ) );

            return node;
        }
    }
}
