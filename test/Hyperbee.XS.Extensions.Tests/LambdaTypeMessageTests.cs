namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A lambda whose parameters have no type is refused with a text about the lambda, wherever it stands.
/// </summary>
[TestClass]
public class LambdaTypeMessageTests
{
    private static XsParser Xs => field ??= new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "-x => x;" )]
    [DataRow( "~x => x;" )]
    [DataRow( "?x => x;" )]
    [DataRow( "!?x => x;" )]
    [DataRow( "throw x => x;" )]
    [DataRow( "new int[] { x => x };" )]
    [DataRow( "new int[ x => x ];" )]
    [DataRow( "true ? x => x : 1;" )]
    [DataRow( "true ? 1 : x => x;" )]
    [DataRow( "var a = new int[] { 1 }; a[ x => x ];" )]
    [DataRow( "async { await x => x; };" )]
    [DataRow( "foreach ( var q in x => x ) { }" )]
    [DataRow( "foreach ( int q in x => x ) { }" )]
    [DataRow( "for ( ; ; x => x ) { break; }" )]
    [DataRow( "for ( var i = 0; ; i++, x => x ) { break; }" )]
    [DataRow( "for ( x => x; ; ) { break; }" )]
    [DataRow( "new Dictionary<int, int> { [ x => x ] = 1 };" )]
    [DataRow( "new Dictionary<int, int>()[ x => x ];" )]
    [DataRow( "using ( var q = x => x ) { }" )]
    [DataRow( "enumerable { yield 1; yield x => x; };" )]
    [DataRow( "enumerable { yield x => x; };" )]
    [DataRow( "enumerable { yield true ? x => x : 1; };" )]
    [DataRow( "async { await ( true ? x => x : 1 ); };" )]
    public void Lambda_ShouldBeRefused_WhenItsParametersHaveNoType( string script )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        Assert.Contains( "The types of the parameters of 'x => ...' can't be inferred here", error.Message );
        Assert.AreEqual( 1, error.Line );
    }

    [TestMethod]
    [DataRow( "Func<int, int> f = true ? x => x : null; f( 5 );", 5 )]
    [DataRow( "Func<int, int> f = false ? x => x : x => x + 1; f( 5 );", 6 )]
    [DataRow( "var a = new Func<int, int>[] { x => x + 1 }; a[ 0 ]( 5 );", 6 )]
    public void Lambda_ShouldTakeItsTypes_FromWhereItStands( string script, int expected )
    {
        Assert.AreEqual( expected, Xs.Compile<Func<int>>( script )() );
    }
}
