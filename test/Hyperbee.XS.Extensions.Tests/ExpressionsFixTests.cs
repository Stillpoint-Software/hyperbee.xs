using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Bugs of Hyperbee.Expressions 1.7.14 that a script can reach.
/// </summary>
[TestClass]
public class ExpressionsFixTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    // Stopping early runs each "finally" around the last item, and nothing else

    [TestMethod]
    [DataRow( "enumerable { yield 1; n = 1; yield 2; n = 2; }.Take( 1 ).Count();", 0 )]
    [DataRow( "enumerable { yield 1; n = 1; yield 2; n = 2; }.Take( 2 ).Count();", 1 )]
    [DataRow( "enumerable { yield 1; n = 1; }.First();", 0 )]
    [DataRow( "foreach ( var x in enumerable { yield 1; n = 1; yield 2; n = 2; } ) { break; }", 0 )]
    [DataRow( "foreach ( var x in enumerable { yield 1; n = 1; yield 2; n = 2; yield 3; n = 3; } ) { if ( x == 2 ) break; }", 1 )]
    [DataRow( "enumerable { try { yield 1; n = 1; yield 2; } finally { n = n + 10; } n = 100; }.First();", 10 )]
    [DataRow( "enumerable { try { try { yield 1; n = 1; } finally { n = n + 10; } n = 2; } finally { n = n + 100; } }.First();", 110 )]
    [DataRow( "enumerable { try { yield 1; } finally { n = n + 1; n = n + 10; } }.First();", 11 )]
    [DataRow( "enumerable { yield 1; try { yield 2; } finally { n = 5; } }.First();", 0 )]
    [DataRow( "enumerable { foreach ( var i in new[] { 1, 2, 3 } ) { try { yield i; } finally { n = n + i; } } n = 100; }.Take( 2 ).Count();", 3 )]
    [DataRow( "enumerable { try { yield 1; } finally { n = n + 1; } n = n + 10; }.Count();", 11 )]
    [DataRow( "try { enumerable { try { yield 1; yield 2; } finally { n = 1; throw new InvalidOperationException( \"x\" ); } }.First(); } catch ( InvalidOperationException ) { n = n + 10; }", 11 )]
    public void Enumerable_ShouldRunOnlyItsFinally_WhenItStopsEarly( string script, int expected ) =>
        AssertResult( $"var n = 0; {script} n;", expected );

    [TestMethod]
    [DataRow( "async { var s = \"abc\".AsSpan(); s.Length; }.Result;", 3 )]
    [DataRow( "async { var s = \"abc\".AsSpan(); var l = s.Length; await Task.Delay( 1 ); l; }.Result;", 3 )]
    [DataRow( "async { await Task.Delay( 1 ); var s = \"abc\".AsSpan( 1 ); s.Length; }.Result;", 2 )]
    public void Async_ShouldHoldASpan_BetweenAwaits( string script, int expected ) => AssertResult( script, expected, interprets: false ); // .NET's interpreter takes no span

    [TestMethod]
    [DataRow( "await HostTask.Start( 42 );" )]
    [DataRow( "async { await HostTask.Start( 42 ); }.Result;" )]
    [DataRow( "async { var r = await HostTask.Start( 40 ); r + 2; }.Result;" )]
    public void Await_ShouldGiveTheResult_OfATypeDerivedFromTask( string script ) => AssertResult( script, 42 );

    [TestMethod]
    public void Json_ShouldRead_ATypeDerivedFromStream() =>
        AssertResult( "var s = new HostStream( \"[40, 2]\" ); var l = json<List<int>> s; l[0] + l[1];", 42 );

    [TestMethod]
    [DataRow( "using Hyperbee.XS.Extensions.Tests; inject<HostSetting>.Value;" )]
    [DataRow( "using Hyperbee.XS.Extensions.Tests; var s = inject<HostSetting>; s.Value;" )]
    public void Inject_ShouldGiveAStruct( string script )
    {
        var lambda = Lambda<Func<int>>( Xs.Parse( script ) );
        Assert.AreEqual( 42, lambda.Compile( ServiceProvider.GetServiceProvider() )() );
    }

    private static void AssertResult( string script, int expected, bool interprets = true )
    {
        Assert.AreEqual( expected, HyperbeeCompiler.Compile( Lambda() )(), script );
        Assert.AreEqual( expected, Lambda().Compile()(), script );

        if ( interprets )
            Assert.AreEqual( expected, Lambda().Compile( preferInterpretation: true )(), script );

        Expression<Func<int>> Lambda() => Lambda<Func<int>>( Xs.Parse( script ) );
    }
}

public class HostTask( Func<int> work ) : Task<int>( work )
{
    public static HostTask Start( int value )
    {
        var task = new HostTask( () => value );
        task.Start();
        return task;
    }
}

public class HostStream( string text ) : MemoryStream( System.Text.Encoding.UTF8.GetBytes( text ) );

public readonly record struct HostSetting( int Value );
