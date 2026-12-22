using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class XsStringTests
{
    public static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    private static XsVisitorConfig Writers { get; } = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    // Writing a script and parsing it again gives the same script

    [TestMethod]
    [DynamicData( nameof( Statements ) )]
    public void ToXS_ShouldParseBack_ToTheSameScript( string script, int expected )
    {
        var expression = Xs.Parse( script );
        var xs = expression.ToXS( Writers );
        var parsed = Xs.Parse( xs );

        Assert.AreEqual( expected, Lambda<Func<int>>( expression ).Compile()(), script );
        Assert.AreEqual( expected, Lambda<Func<int>>( parsed ).Compile()(), xs );
        Assert.AreEqual( xs, parsed.ToXS( Writers ) );
    }

    public static IEnumerable<object[]> Statements =>
        new (string Script, int Expected)[]
        {
            ("var r = 0; for ( var i = 0; i < 3; i++ ) { r = r + i; } r;", 3),
            ("var r = 0; for ( var i = 0; i < 3; i++ ) { if ( i == 1 ) { continue; } r = r + 1; } r;", 2),
            ("var r = 0; while ( r < 3 ) { r = r + 1; } r;", 3),
            ("var r = 0; while ( r < 3 ) { switch ( r ) { case 0: r = 2; default: r = r + 1; } } r;", 3),
            ("var r = 0; while ( r < 3 ) { try { r++; } finally { r = r + 1; } } r;", 4),
            ("var r = 0; foreach ( var i in new int[] { 1, 2 } ) { r = r + i; } r;", 3),
            ("var r = 0; foreach ( var i in new int[] { 1, 2 } ) { try { r = r + i; } finally { r = r + 10; } } r;", 23),
            ("var r = 0; using ( var d = new Disposable( () => 0 ) ) { r = 3; } r;", 3),
            ("var r = 0; using ( var d = new Disposable( () => 0 ) ) { r = 3; r = r + 1; } r;", 4),
            ("await async { try { await Task.FromResult( 1 ); } catch ( Exception e ) { 2; } };", 1),
            ("( await Task.FromResult( 1 ) ) + 2;", 3),
            ("await Task.FromResult( 1 + 2 );", 3),
            ("await async { var t = 0; try { t = await Task.FromResult( 1 ); } finally { t = t + 1; } t; };", 2)
        }
        .Select( test => new object[] { test.Script, test.Expected } );
}
