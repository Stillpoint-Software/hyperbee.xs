using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

// What differs from C#, and stays that way

[TestClass]
public class KeptBehaviorTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "var list = new int[] { 1, 2 }; var sum = 0; foreach ( var x in list ) { x = x * 10; sum += x; } sum + list[0] + list[1];", 33 )]
    [DataRow( "var list = new List<int> { 1, 2 }; var sum = 0; foreach ( var x in list ) { x++; sum += x; } sum * 10 + list.Sum();", 53 )]
    [DataRow( "var list = new string[] { `a`, `b` }; foreach ( var x in list ) { x = `c`; } list[0] == `a` && list[1] == `b` ? 1 : 0;", 1 )]
    [DataRow( "var n = 0; foreach ( var x in new int[] { 1, 2 } ) { if ( n == 0 ) { x = 9; } n = n * 10 + x; } n;", 92 )] // each pass starts with the item
    public void Foreach_ShouldChangeOnlyItsVariable( string script, int expected )
    {
        Assert.AreEqual( expected, Xs.Compile<Func<int>>( script )() );
    }

    [TestMethod]
    public void Foreach_ShouldRefuseAnotherTypeForItsVariable()
    {
        Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( "foreach ( var x in new int[1] ) { x = `a`; }" ) );
    }

    [TestMethod]
    public void VarNull_ShouldBeAnObject()
    {
        Assert.AreEqual( typeof( object ), Xs.Parse( "var x = null; x;" ).Type );
        Assert.IsNull( Xs.Compile<Func<object>>( "var x = null; x;" )() );
        Assert.AreEqual( "five", Xs.Compile<Func<object>>( "var x = null; x = 5; x = `five`; x;" )() );
    }

    [TestMethod]
    public void VarNull_ShouldHaveOnlyTheMembersOfAnObject()
    {
        Assert.AreEqual( 0, Xs.Compile<Func<int>>( "var x = null; x = 5; x.ToString().Length - 1;" )() );

        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( "var x = null; x = `five`; x.Length;" ) );
        Assert.Contains( "System.Object", error.Message );
    }
}
