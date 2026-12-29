using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class SmallSyntaxTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "sizeof( string );", "'sizeof' needs a type" )]
    [DataRow( "sizeof( KeyValuePair<int, string> );", "'sizeof' needs a type" )]
    [DataRow( "sizeof( void );", "" )]
    [DataRow( "var x = 5; sizeof( x );", "" )]
    [DataRow( "+true;", "'+'" )]
    [DataRow( "+\"a\";", "'+'" )]
    [DataRow( "+DayOfWeek.Friday;", "'+'" )]
    [DataRow( "1.5 >>> 1;", "'>>>'" )]
    [DataRow( "\"a\" >>> 1;", "'>>>'" )]
    [DataRow( "null >>> 1;", "'>>>'" )]
    [DataRow( "const int k = 5; k >>>= 1;", "cannot be changed" )]
    [DataRow( "var a = true; var b = true; a ! = b;", "" )]
    [DataRow( "Console.WriteLine()!;", "" )]
    public void AMistake_ShouldBeExplained( string script, string expected )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.Contains( expected, error.Message );
    }

    [TestMethod]
    [DataRow( "var sizeof = 1; sizeof + 1;", 2 )]
    [DataRow( "var x = 0; var c = true; if ( c ) { x = 5; } !c; x;", 5 )]
    [DataRow( "var x = 0; if ( true ) { x = 5; }; +x; x;", 5 )]
    [DataRow( "sizeof( DateTime );", 8 )]
    [DataRow( "sizeof( ( int, int ) );", 8 )]
    public void AScript_ShouldRun( string script, int expected )
    {
        Assert.AreEqual( expected, System.Linq.Expressions.Expression.Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );
    }
}
