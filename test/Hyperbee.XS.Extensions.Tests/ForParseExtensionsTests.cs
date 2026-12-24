using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class ForParseExtensionTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    public void Compile_ShouldSucceed_WithExtensions()
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            for ( var i = 0; i < 10; i++ )
            {
                x++;
            }
            x;
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var compiled = lambda.Compile();
        var result = compiled();

        Assert.AreEqual( 10, result );
    }

    [TestMethod]
    [DataRow( "for ( ; ; ) { break; }", "for( ; ; )" )]
    [DataRow( "var i = 0; for ( ; i < 5; ) { i++; }", "for( ; i < 5; )" )]
    [DataRow( "for ( var i = 0; ; ) { break; }", "for( var i = 0; ; )" )]
    [DataRow( "var i = 0; for ( ; ; i++ ) { break; }", "for( ; ; i++)" )]
    [DataRow( "for ( ; true; ) { break; }", "for( ; ; )" )]
    [DataRow( "for ( ; false; ) { }", "for( ; false; )" )]
    public void ToXS_ShouldLeaveOutThePartsThatAreNotThere( string script, string expected )
    {
        var text = Xs.Parse( script ).ToXS( new XsVisitorConfig( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] ) );

        Assert.Contains( expected, text );
    }
}
