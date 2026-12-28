using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

/// <summary>
/// A host that gives no type resolver gets the methods of LINQ, as with TypeResolver.Create.
/// </summary>
[TestClass]
public class DefaultConfigTests
{
    private static T Run<T>( XsParser parser, string script ) => Lambda<Func<T>>( parser.Parse( script ) ).Compile()();

    [TestMethod]
    [DataRow( "new int[] { 1, 2, 3 }.Where( v => v > 1 ).Count();", 2 )]
    [DataRow( "new int[] { 1, 2, 3 }.Select( v => v * 2 ).Sum();", 12 )]
    [DataRow( "\"abc\".Count();", 3 )]
    [DataRow( "Enumerable.Count( new int[] { 1 } );", 1 )]
    public void ExtensionMethods_ShouldWork_WithoutATypeResolver( string script, int expected )
    {
        Assert.AreEqual( expected, Run<int>( new XsParser(), script ) );
        Assert.AreEqual( expected, Run<int>( new XsParser( null ), script ) );
        Assert.AreEqual( expected, Run<int>( new XsParser( new XsConfig() ), script ) );
        Assert.AreEqual( expected, Run<int>( new XsParser( new XsConfig { Extensions = [] } ), script ) );

        var parser = new XsParser( new XsConfig() );
        parser.Reset( null );
        Assert.AreEqual( expected, Run<int>( parser, script ) );
    }

    // these worked before, and don't take the method of LINQ with the same name

    [TestMethod]
    [DataRow( "var a = new List<int> { 1, 2 }; a.Reverse(); a[0];", 2 )]
    [DataRow( "new List<long> { 1 }.Contains( 1 ) ? 1 : 0;", 1 )]
    [DataRow( "new List<object> { 1, \"a\" }.Contains( 1 ) ? 1 : 0;", 1 )]
    [DataRow( "new System.Text.StringBuilder().Append( 1 ).Append( 'c' ).Length;", 2 )]
    [DataRow( "\"abc\".Contains( \"b\" ) ? 1 : 0;", 1 )]
    public void InstanceMethods_ShouldComeFirst_WithoutATypeResolver( string script, int expected ) =>
        Assert.AreEqual( expected, Run<int>( new XsParser(), script ) );
}
