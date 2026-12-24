using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class CompileTests
{
    public record Order( decimal Price, decimal Quantity );

    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    // Compile

    [TestMethod]
    public void Compile_ShouldRunAScript()
    {
        Assert.AreEqual( 3, Xs.Compile<Func<int>>( "1 + 2;" )() );
    }

    [TestMethod]
    public void Compile_ShouldRunAScript_WithNoResult()
    {
        var list = new List<int>();

        Xs.Compile<Action<List<int>>>( "list.Add( 42 ); list.Count;", "list" )( list );

        Assert.AreEqual( 42, list.Single() );
    }

    [TestMethod]
    public void Compile_ShouldReadInputs()
    {
        var total = Xs.Compile<Func<Order, int, decimal>>( "var scale = 1; if ( times > 1 ) { scale = times; } order.Price * order.Quantity;", "order", "times" );

        Assert.AreEqual( 21m, total( new Order( 10.5m, 2m ), 2 ) );
        Assert.AreEqual( 6m, total( new Order( 2m, 3m ), 1 ) );
    }

    [TestMethod]
    public void Compile_ShouldReadInputs_InNestedScopes()
    {
        var run = Xs.Compile<Func<int, int>>( "var add = ( int a ) => { return a + x; }; var total = 0; for ( var i = 0; i < 2; i++ ) { total += add( x ); } return total;", "x" );

        Assert.AreEqual( 20, run( 5 ) );
    }

    [TestMethod]
    public void Compile_ShouldLetAScriptAssignAnInput_WithoutKeepingIt()
    {
        var run = Xs.Compile<Func<int, int>>( "x = x + 1; x;", "x" );

        Assert.AreEqual( 2, run( 1 ) );
        Assert.AreEqual( 2, run( 1 ) );
    }

    [TestMethod]
    public void Compile_ShouldNotKeepVariables_BetweenScripts()
    {
        Xs.Compile<Func<int>>( "var kept = 1; kept;" )();

        Assert.Throws<Exception>( () => Xs.Compile<Func<int>>( "kept;" ) );
    }

    [TestMethod]
    public void Compile_ShouldConvertTheResult_WhenTheValueIsKept()
    {
        Assert.AreEqual( 3, Xs.Compile<Func<object>>( "1 + 2;" )() );
        Assert.AreEqual( 3, Xs.Compile<Func<int?>>( "1 + 2;" )() );
        Assert.AreEqual<IComparable>( "a", Xs.Compile<Func<IComparable>>( "\"a\";" )() );
    }

    [TestMethod]
    public void Compile_ShouldSayWhatTheScriptReturns_WhenItDoesNotFit()
    {
        var ex = Assert.ThrowsExactly<InvalidOperationException>( () => Xs.Compile<Func<int>>( "1.5D;" ) );

        StringAssert.Contains( ex.Message, "returns System.Double" );
    }

    [TestMethod]
    [DataRow( "a" )]
    [DataRow( "a,b,c" )]
    [DataRow( "a,a" )]
    [DataRow( "a," )]
    public void Compile_ShouldRefuseInputNames_ThatDoNotFitTheDelegate( string names )
    {
        Assert.ThrowsExactly<ArgumentException>( () => Xs.Compile<Func<int, int, int>>( "1;", names.Split( ',' ) ) );
    }

    [TestMethod]
    public void Compile_ShouldReportInputsToTheDebugger()
    {
        var seen = new List<object>();
        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Handler = x => seen.Add( x.Variables["x"] ) };

        Xs.Compile<Func<int, int>>( "return x;", ["x"], new XsCompileOptions { Debugger = debugger } )( 42 );

        Assert.AreEqual( 42, seen.Single() );
    }

    [TestMethod]
    public void ParseLambda_ShouldWorkWithAnotherCompiler()
    {
        var run = HyperbeeCompiler.Compile( Xs.ParseLambda<Func<int, int>>( "x + 1;", ["x"] ) );

        Assert.AreEqual( 42, run( 41 ) );
    }

    // Interrupt

    [TestMethod]
    [DataRow( "loop { }" )]
    [DataRow( "while ( true ) { }" )]
    [DataRow( "for ( var i = 0; true; i++ ) { }" )]
    [DataRow( "foreach ( var x in new int[1000] ) { Thread.Sleep( 20 ); }" )]
    [DataRow( "var i = 0; again: i++; goto again;" )]
    [DataRow( "CompileTests.Repeat( ( int a ) => a + 1 );" )]
    [DataRow( "loop { try { Thread.SpinWait( 100 ); } catch ( Exception ) { } }" )]
    [DataRow( "try { loop { } } catch ( Exception ) { }" )]
    [DataRow( "try { loop { } } catch ( OperationCanceledException ) { }" )]
    [DataRow( "for ( ; ; ) { }" )]
    [DataRow( "for ( ; ; ) { try { Thread.SpinWait( 100 ); } catch { } }" )]
    [DataRow( "loop { try { loop { } } catch when ( true ) { } }" )]
    [DataRow( "try { loop { } } catch { }" )]
    [DataRow( "try { 1; } finally { loop { } }" )]
    [DataRow( "await async { await Task.Delay( 60000, cancel ); };" )]
    [DataRow( "await async { loop { await Task.Delay( 1 ); } };" )]
    [DataRow( "await async { while ( true ) { await Task.Delay( 1 ); } };" )]
    [DataRow( "CompileTests.Repeat( a => a + 1 );" )]
    [DataRow( "var i = 0; while ( i is int n ) { i = n + 1; }" )]
    [DataRow( "using var s = new System.IO.MemoryStream(); loop { }" )]
    [DataRow( "switch ( 5 ) { case > 3: loop { } }" )]
    [DataRow( "string s = null; loop { try { s ?? throw new Exception(); } catch ( Exception ) { } }" )]
    public void Interrupt_ShouldStopTheScript( string script )
    {
        var run = CreateParser().Compile<Action<CancellationToken>>( script, ["cancel"], new XsCompileOptions { Interruptible = true } );
        using var source = new CancellationTokenSource( 100 );

        var task = Task.Run( () => run( source.Token ) );

        Assert.IsTrue( Task.WaitAny( [task], 10_000 ) == 0, "The script is still running." );
        Assert.IsInstanceOfType<OperationCanceledException>( task.Exception?.InnerException ?? new TaskCanceledException( task ) );
        Assert.AreNotEqual( TaskStatus.RanToCompletion, task.Status );
    }

    [TestMethod]
    public void Interrupt_ShouldStopRecursion()
    {
        // Each call makes two more, so this never ends in practice but never gets deep.
        var run = CreateParser().Compile<Action<CompileTests.Holder, CancellationToken>>(
            "holder.Next = ( int depth ) => { if ( depth < 60 ) { holder.Next.Invoke( depth + 1 ); holder.Next.Invoke( depth + 1 ); } 0; }; holder.Next.Invoke( 0 );",
            ["holder", "cancel"], new XsCompileOptions { Interruptible = true } );

        using var source = new CancellationTokenSource( 100 );

        Assert.ThrowsExactly<OperationCanceledException>( () => run( new Holder(), source.Token ) );
    }

    [TestMethod]
    public void Interrupt_ShouldRunFinallyBlocks()
    {
        var list = new List<int>();
        var run = Xs.Compile<Action<List<int>, CancellationToken>>( "try { loop { } } finally { list.Add( 42 ); }", ["list", "cancel"], new XsCompileOptions { Interruptible = true } );
        using var source = new CancellationTokenSource( 50 );

        Assert.ThrowsExactly<OperationCanceledException>( () => run( list, source.Token ) );
        Assert.AreEqual( 42, list.Single() );
    }

    [TestMethod]
    public void Interrupt_ShouldApplyToOneRunOnly()
    {
        var run = Xs.Compile<Func<CancellationToken, int>>( "var i = 0; while ( i < 42 ) { i++; } i;", ["cancel"], new XsCompileOptions { Interruptible = true } );

        Assert.ThrowsExactly<OperationCanceledException>( () => run( new CancellationToken( true ) ) );
        Assert.AreEqual( 42, run( CancellationToken.None ) );
    }

    [TestMethod]
    public void Interrupt_ShouldBeOff_ByDefault()
    {
        var run = Xs.Compile<Func<CancellationToken, int>>( "var i = 0; while ( i < 42 ) { i++; } i;", "cancel" );

        Assert.AreEqual( 42, run( new CancellationToken( true ) ) );
    }

    [TestMethod]
    public void Interrupt_ShouldNeedOneToken()
    {
        var options = new XsCompileOptions { Interruptible = true };

        Assert.ThrowsExactly<ArgumentException>( () => Xs.Compile<Func<int>>( "1;", [], options ) );
        Assert.ThrowsExactly<ArgumentException>( () => Xs.Compile<Func<CancellationToken, CancellationToken, int>>( "1;", ["a", "b"], options ) );
    }

    // Used by the scripts

    public static void Repeat( Func<int, int> next )
    {
        while ( true )
            next( 1 );
    }

    public class Holder
    {
        public Func<int, int> Next { get; set; }
    }

    private static XsParser CreateParser() => new( new XsConfig( TypeResolver.Create( typeof( CompileTests ).Assembly, typeof( Task ).Assembly, typeof( Thread ).Assembly ) )
    {
        Extensions = [.. Hyperbee.Xs.Extensions.XsExtensions.Extensions()]
    } );
}
