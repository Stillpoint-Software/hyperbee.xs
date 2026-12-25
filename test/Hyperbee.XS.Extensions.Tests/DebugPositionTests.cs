using System.Linq.Expressions;
using System.Net;
using System.Net.Sockets;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class DebugPositionTests
{
    public TestContext TestContext { get; set; }

    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    public void Statement_ShouldReportWhereItStarts_WhenItSpansLines()
    {
        var hits = Run( "var x = 1;\nx =\n    x +\n    1;\nx;" );

        Assert.AreEqual( "1:var x = 1;|2:x =|5:x;", Describe( hits ) );
    }

    [TestMethod]
    public void Statement_ShouldReportItsOwnLine_AfterCommentsAndBlankLines()
    {
        var hits = Run( "var x = 1; // one\n\n// two\n// lines\n  x = 2;\r\n\r\n    x;" );

        Assert.AreEqual( "1:var x = 1; // one|5:  x = 2;|7:    x;", Describe( hits ) );
        Assert.AreEqual( 3, hits[1].Column );
        Assert.AreEqual( 5, hits[2].Column );
    }

    [TestMethod]
    public void Statement_ShouldReportEachColumn_WhenTheyShareALine()
    {
        var hits = Run( "var x = 1; x = 2; x;" );

        Assert.AreEqual( "1,12,19", string.Join( ",", hits.Select( x => x.Column ) ) );
    }

    [TestMethod]
    public void Breakpoint_ShouldHitOnce_OnTheFirstLineOfAStatement()
    {
        var hits = Run( "var x = 1;\nx =\n    x +\n    1;\nx;", breakpoints: [new( 2 )] );

        Assert.AreEqual( "2:x =", Describe( hits ) );
        Assert.AreEqual( 1, hits[0].Variables["x"] );
    }

    [TestMethod]
    public void Statement_ShouldReportNestedStatements_InTheOrderTheyRun()
    {
        var hits = Run( "var x = 0;\nif ( x == 0 )\n{\n    x = 5;\n}\nx;" );

        Assert.AreEqual( "1:var x = 0;|2:if ( x == 0 )|3:{|4:    x = 5;|6:x;", Describe( hits ) );
    }

    [TestMethod]
    [DataRow( "var x = 0;\nif ( x == 0 ) {\n    x = 5;\n} else {\n    x = 6;\n}\nx;", "1|2|3|7" )]
    [DataRow( "var x = 1;\nif ( x == 0 ) {\n    x = 5;\n} else {\n    x = 6;\n}\nx;", "1|2|4|5|7" )]
    [DataRow( "var x = 0;\nwhile ( x < 2 ) {\n    x++;\n}\nx;", "1|2|3|3|5" )]
    [DataRow( "var x = 0;\nforeach ( var y in new[] { 1, 2 } ) {\n    x = y;\n}\nx;", "1|2|3|3|5" )]
    [DataRow( "var x = 0;\ntry {\n    x = 1;\n} finally {\n    x = 2;\n}\nx;", "1|2|3|4|5|7" )]
    [DataRow( "var x = 0; {\n    x = 1;\n}\nx;", "1|1|2|4" )]
    [DataRow( "{ { 1; } }\n2;", "1|1|2" )]
    public void Block_ShouldNotBreakAgain_OnTheLineOfItsStatement( string script, string lines )
    {
        Assert.AreEqual( lines, string.Join( "|", Run( script ).Select( x => x.Line ) ) );
    }

    [TestMethod]
    public void Breakpoint_ShouldHitOnce_OnTheFirstLineOfATry()
    {
        Assert.HasCount( 1, Run( "var x = 0;\ntry {\n    x = 1;\n} finally { x = 2; }\nx;", breakpoints: [new( 2 )] ) );
    }

    [TestMethod]
    public void Return_ShouldBreak_WithTheVariablesInScope()
    {
        var hits = Run( "var x = 42;\nreturn x;", out var result );

        Assert.AreEqual( "1:var x = 42;|2:return x;", Describe( hits ) );
        Assert.AreEqual( 42, hits[1].Variables["x"] );
        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    public void Return_ShouldBreak_InsideALambda()
    {
        var hits = Run( "var f = ( int a ) => {\n    return a + 1;\n};\nf( 41 );", out var result );

        Assert.AreEqual( "1:var f = ( int a ) => {|4:f( 41 );|2:    return a + 1;", Describe( hits ) );
        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    public void Throw_ShouldBreak()
    {
        var hits = Run( "var x = 0;\ntry\n{\n    throw new ArgumentException();\n}\ncatch ( ArgumentException )\n{\n    x = 42;\n}\nx;", out var result );

        Assert.AreEqual( "1:var x = 0;|2:try|3:{|4:    throw new ArgumentException();|7:{|8:    x = 42;|10:x;", Describe( hits ) );
        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    public void Jumps_ShouldBreak()
    {
        var hits = Run( "var x = 0;\nloop\n{\n    x++;\n    if ( x < 2 )\n    {\n        continue;\n    }\n    break;\n}\ngoto end;\nend:\nx;", out var result );

        Assert.AreEqual( "1,2,4,5,6,7,4,5,9,11,13", string.Join( ",", hits.Select( x => x.Line ) ) );
        Assert.AreEqual( 2, result );
    }

    [TestMethod]
    public void DebugCall_ShouldReportWhereTheCallStarts()
    {
        var hits = Run( "var x = 1;\n  debug(\n    x == 1\n  );\nx;", mode: BreakMode.Call );

        Assert.AreEqual( "2:  debug(", Describe( hits ) );
        Assert.AreEqual( 3, hits[0].Column );
    }

    [TestMethod]
    public void DebugCall_ShouldReportWhereTheCallStarts_WhenTheConditionHoldsStatements()
    {
        var hits = Run( "var x = 1;\ndebug( if ( x == 1 )\n{\n    true;\n}\nelse\n{\n    false;\n} );\nx;", mode: BreakMode.Call );

        Assert.AreEqual( 2, hits.Single().Line );
    }

    [TestMethod]
    [DataRow( BreakMode.None )]
    [DataRow( BreakMode.Call )]
    public void Statement_ShouldNotBreak_InOtherModes( BreakMode mode )
    {
        Assert.IsEmpty( Run( "var x = 1;\nreturn x;", mode: mode ) );
    }

    // Cancellation

    [TestMethod]
    public void Parse_ShouldThrow_WhenAlreadyCancelled()
    {
        Assert.ThrowsExactly<OperationCanceledException>( () => Xs.Parse( "1 + 2;", new CancellationToken( true ) ) );
    }

    [TestMethod]
    public void Parse_ShouldStop_WhenCancelledPartWay()
    {
        using var source = new CancellationTokenSource();
        var probe = new ProbeExtension();
        var parser = new XsParser( new XsConfig( TypeResolver.Create( typeof( DebugPositionTests ).Assembly ) ) { Extensions = [probe] } );

        probe.Action = () =>
        {
            if ( probe.Count == 3 )
                source.Cancel();
        };

        var script = string.Concat( Enumerable.Repeat( "probe;\n", 1000 ) );

        Assert.Throws<OperationCanceledException>( () => parser.Parse( script, source.Token ) );
        Assert.IsLessThan( 100, probe.Count ); // Parlot checks the token every few parsers
    }

#if !NETSTANDARD_ASSET
    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task Parse_ShouldStop_WhenCancelledDuringAPackageDownload()
    {
        // A package source that accepts a request and never answers it.
        using var listener = new TcpListener( IPAddress.Loopback, 0 );
        listener.Start();

        using var source = new CancellationTokenSource();
        var resolver = TypeResolver.Create( typeof( DebugPositionTests ).Assembly );
        resolver.ReferenceManager.AddSource( $"http://127.0.0.1:{((IPEndPoint) listener.LocalEndpoint).Port}/index.json" );

        var parser = new XsParser( new XsConfig( resolver ) { Extensions = [new PackageParseExtension()] } );
        var parse = Task.Run( () => parser.Parse( "package Never.Arrives;\n1;", source.Token ), TestContext.CancellationToken );

        using var client = await listener.AcceptTcpClientAsync( TestContext.CancellationToken );
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>( () => parse );
    }
#endif

    [TestMethod]
    public void Parse_ShouldGiveTheSameResult_WithATokenThatIsNotCancelled()
    {
        using var source = new CancellationTokenSource();

        Assert.AreEqual( 3, Expression.Lambda<Func<int>>( Xs.Parse( "1 + 2;", source.Token ) ).Compile()() );
    }

    // The README examples

    [TestMethod]
    public void Readme_ShouldRun()
    {
        var config = new XsConfig { Extensions = [.. XsExtensions.Extensions()] };
        var parser = new XsParser( config );

        var expression = parser.Parse(
            """
            var array = new int[] { 1,2,3 };
            var x = 0;

            foreach ( var item in array )
            {
                x = x + item;
            }

            async
            {
                await Task.Delay( 1000 );
            }

            x;
            """ );

        Assert.AreEqual( 6, Expression.Lambda<Func<int>>( expression ).Compile()() );

        expression = parser.Parse(
            """
            var array = new int[] { 1,2,3 };
            var x = 0;

            foreach ( var item in array )
            {
              x += item;
            }

            x + 12; // return the last expression
            """ );

        Assert.AreEqual( 18, Expression.Lambda<Func<int>>( expression ).Compile()() );
    }

    [TestMethod]
    [DataRow( BreakMode.Statements )]
    [DataRow( BreakMode.None )]
    public void StopPoint_ShouldNotAllocate_WhenTheDebuggerDoesNotStop( BreakMode mode )
    {
        const int Turns = 10_000;

        var stops = 0;
        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Breakpoints = [new( 98 ), new( 99, new( 1, 5 ) )], Handler = _ => stops++ };
        var run = Expression.Lambda<Func<int>>( Xs.Parse( $"var t = 0;\nfor ( var i = 0; i < {Turns}; i++ )\n{{\n t += i;\n t -= 1;\n}}\nt;", debugger ) ).Compile();

        debugger.BreakMode = mode;
        run();

        var before = GC.GetAllocatedBytesForCurrentThread();
        run();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual( 0, stops );
        Assert.IsLessThan( Turns, allocated );
    }

    [TestMethod]
    public void StopPoint_ShouldGiveTheVariables_WhereABreakpointIs()
    {
        var hits = Run( "var a = 1;\nvar b = a + 1;\nb;", out var result, breakpoints: [new( 3 )] );

        Assert.AreEqual( 2, result );
        Assert.HasCount( 1, hits );
        Assert.AreEqual( "a=1,b=2", string.Join( ",", hits[0].Variables.OrderBy( item => item.Key ).Select( item => $"{item.Key}={item.Value}" ) ) );
    }

    [TestMethod]
    [DataRow( BreakMode.None, true, 1, 1, false )]
    [DataRow( BreakMode.Statements, false, 1, 1, false )]
    [DataRow( BreakMode.Statements, true, 1, 1, false )]
    [DataRow( BreakMode.Statements, true, 2, 3, true )]
    [DataRow( BreakMode.Call, true, 2, 3, true )]
    [DataRow( BreakMode.Statements, true, 4, 4, false )]
    [DataRow( BreakMode.Statements, true, 4, 5, true )]
    [DataRow( BreakMode.Statements, true, 4, 7, true )]
    [DataRow( BreakMode.Statements, true, 4, 8, false )]
    public void StopsAt_ShouldFollowTheModeAndTheBreakpoints( BreakMode mode, bool hasHandler, int line, int column, bool expected )
    {
        var debugger = new XsDebugger { BreakMode = mode, Breakpoints = [new( 2 ), new( 4, new( 5, 7 ) )], Handler = hasHandler ? _ => { } : null };

        Assert.AreEqual( expected, debugger.StopsAt( line, column ) );
        Assert.AreEqual( expected, debugger.TryBreak( line, column, [], "" ) );
    }

    // Helpers

    private static List<DebugBreak> Run( string script, BreakMode mode = BreakMode.Statements, List<XsDebugger.Breakpoint> breakpoints = null )
        => Run( script, out _, mode, breakpoints );

    private static List<DebugBreak> Run( string script, out int result, BreakMode mode = BreakMode.Statements, List<XsDebugger.Breakpoint> breakpoints = null )
    {
        var hits = new List<DebugBreak>();
        var debugger = new XsDebugger { BreakMode = mode, Breakpoints = breakpoints, Handler = hits.Add };

        result = Expression.Lambda<Func<int>>( Xs.Parse( script, debugger ) ).Compile()();
        return hits;
    }

    private static string Describe( IEnumerable<DebugBreak> hits ) => string.Join( "|", hits.Select( x => $"{x.Line}:{x.SourceLine}" ) );

    private sealed class ProbeExtension : IParseExtension
    {
        public ExtensionType Type => ExtensionType.Terminated;
        public string Key => "probe";
        public int Count { get; private set; }
        public Action Action { get; set; }

        public Parser<Expression> CreateParser( ExtensionBinder binder )
            => Terms.Char( ';' ).Then<Expression>( _ =>
            {
                Count++;
                Action?.Invoke();
                return Expression.Empty();
            } );
    }
}
