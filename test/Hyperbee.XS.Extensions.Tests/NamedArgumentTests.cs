using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class NamedArgumentTests
{
    [TestMethod]
    [DataRow( "NamedHost.Show( x: 1 );", "'Show' has no parameter 'x'" )]
    [DataRow( "NamedHost.Show( a: 1, a: 2 );", "don't fit the parameters of 'Show': ( a, b, c, d )" )]
    [DataRow( "NamedHost.Show( 1, a: 2 );", "don't fit the parameters" )]
    [DataRow( "NamedHost.Show( c: 1, 2 );", "don't fit the parameters" )]
    [DataRow( "NamedHost.Show( b: \"x\" );", "can't be called with" )]
    [DataRow( "NamedHost.Show( a: \"x\" );", "can't be called with" )]
    [DataRow( "NamedHost.Show( a: );", "needs a value" )]
    [DataRow( "NamedHost.Missing( a: 1 );", "not found" )]
    [DataRow( "new NamedThing( x: 1 );", "has no parameter 'x'" )]
    [DataRow( "new NamedThing( size: \"x\" );", "No constructor" )]
    [DataRow( "int F( int a, int b ) => a; F( b: 1 );", "The function needs a value for 'a'." )]
    [DataRow( "int F( int a, int b ) => a; F( a: 1 );", "This function takes" )]
    [DataRow( "int F( int a, int b ) => a; F( 1, c: 1 );", "'F' has no parameter 'c'" )]
    [DataRow( "void F( ref int a, int b ) { } var x = 1; F( b: 1, a: x );", "'a' needs 'ref'" )]
    public void AWrongName_ShouldBeExplained( string script, string expected )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => new XsParser( ScriptConfig() ).Parse( script ) );

        Assert.Contains( expected, error.Message );
    }

    private static XsConfig ScriptConfig() => new( TypeResolver.Create( typeof( NamedHost ).Assembly, typeof( Enumerable ).Assembly, typeof( object ).Assembly ) );
}
