using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class LockTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "lock ( 5 ) { }", "'lock' needs an object" )]
    [DataRow( "lock ( Console.WriteLine() ) { }", "" )]
    [DataRow( "lock { }", "lock ( value )" )]
    [DataRow( "var o = new object(); var t = async { lock ( o ) { await System.Threading.Tasks.Task.Delay( 1 ); } };", "'await' can't be used in a lock" )]
    [DataRow( "var o = new object(); var t = enumerable { lock ( o ) { yield 5; } };", "can't be used in a lock" )]
    public void AMistake_ShouldBeExplained( string script, string expected )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.Contains( expected, error.Message );
    }

    [TestMethod]
    [DataRow( "var lock = 1; lock + 1;", 2 )]
    [DataRow( "int lock( int x ) => x * 2; lock( 4 );", 8 )]
    [DataRow( "var x = lock ( \"a\" ) { 5; }; x;", 5 )]
    [DataRow( "lock ( \"a\" ) { return 5; }", 5 )]
    [DataRow( "var o = new object(); await async { lock ( o ) { 5; } };", 5 )]
    [DataRow( "var o = new object(); await async { var x = await System.Threading.Tasks.Task.FromResult( 2 ); lock ( o ) { x += 3; } x; };", 5 )]
    public void AScript_ShouldRun( string script, int expected )
    {
        Assert.AreEqual( expected, System.Linq.Expressions.Expression.Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );
    }

    // Without the lock, some of the steps are lost

    [TestMethod]
    public void ALock_ShouldKeepOtherThreadsOut()
    {
        const string Script = """
            var gate = new object();
            var count = new int[1];
            Action step = () => { for ( var j = 0; j < 20000; j++ ) { lock ( gate ) { count[0] = count[0] + 1; } } };
            ( step, count );
            """;

        var (step, count) = System.Linq.Expressions.Expression.Lambda<Func<(Action, int[])>>( Xs.Parse( Script ) ).Compile()();
        Parallel.For( 0, 8, _ => step() );

        Assert.AreEqual( 160000, count[0] );
    }
}
