using System.Linq.Expressions;

namespace Hyperbee.XS.Tests;

[TestClass]
public class LargeIndexTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    // An index that is too large for an int must never give another item

    [TestMethod]
    [DataRow( "var a = new int[] { 1, 2 }; var i = 4294967296L; a[i];" )]
    [DataRow( "var a = new int[] { 1, 2 }; var i = 4294967296UL; a[i];" )]
    [DataRow( "var a = new int[] { 1, 2 }; var i = 4294967297L; a[i] = 5; a[1];" )]
    [DataRow( "var a = new int[] { 1, 2 }; var i = 4294967297L; a[i]++; a[1];" )]
    [DataRow( "var a = new int[2, 2]; var i = 4294967297L; a[1, i];" )]
    [DataRow( "var a = new int[] { 1, 2 }; var i = -4294967296L; a[i];" )]
    public void Index_ShouldThrow_WhenItIsTooLarge( string script )
    {
        var run = Expression.Lambda<Func<int>>( Xs.Parse( script ) ).Compile();
        Assert.ThrowsExactly<OverflowException>( () => run() );
    }

    [TestMethod]
    [DataRow( "var a = new int[] { 1, 2 }; var i = 1L; a[i];", 2 )]
    [DataRow( "var a = new int[] { 1, 2 }; var i = 1UL; a[i];", 2 )]
    [DataRow( "var a = new int[] { 1, 2 }; a[1L];", 2 )]
    [DataRow( "var a = new int[] { 1, 2 }; var i = 1L; a[i] += 5; a[1];", 7 )]
    public void Index_ShouldTakeALong( string script, int expected ) =>
        Assert.AreEqual( expected, Expression.Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );
}
