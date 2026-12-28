using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class RangeTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "async { var a = new[] { 1, 2, 42 }; a[^await Task.FromResult( 1 )]; }.Result;" )]
    [DataRow( "async { var a = new[] { 1, 2, 3 }; ( await Task.FromResult( a ) )[^1] = await Task.FromResult( 42 ); await Task.Yield(); a[2]; }.Result;" )]
    [DataRow( "async { var a = new List<int> { 1, 40, 1 }; var b = a[await Task.FromResult( 1 )..]; await Task.Yield(); b.Sum() + 1; }.Result;" )]
    [DataRow( "var s = 0; foreach ( var x in enumerable { var a = new[] { 1, 2, 3 }; yield a[^1]; yield a[..2].Sum(); } ) s += x; s * 7;" )]
    [DataRow( "var a = new[] { ( x: 1, y: 42 ) }; a[^1].y;" )]
    [DataRow( "var a = new[] { ( x: 1, y: 42 ), ( x: 2, y: 3 ) }; a[..1][0].y;" )]
    [DataRow( "var a = new[] { new { V = 42 } }; a[^1].V;" )]
    [DataRow( "var a = new[] { new { V = 42 } }.ToList(); a[0..][0].V;" )]
    [DataRow( "int Last( int[] a ) => a[^1]; Last( [1, 42] );" )]
    [DataRow( "var x = 1; var y = x is 1 ? new[] { 42 }[^1] : 0; y;" )]
    [DataRow( "var a = new[] { 1, 2, 3 }; a // comment\n [ /* from the end */ ^ 1 ] + 39;" )]
    [DataRow( "var d = new Dictionary<string, int> { [\"abc\"[^1..]] = 42 }; d[\"c\"];" )]
    [DataRow( "var d = new Dictionary<Range, int> { [1..2] = 42 }; d[1..2];" )]
    public void Range_ShouldWork_WithEveryCompiler_AndAsText( string script )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            var lambda = Expression.Lambda<Func<int>>( parsed );

            Assert.AreEqual( 42, HyperbeeCompiler.Compile( lambda )() );
            Assert.AreEqual( 42, lambda.Compile()() );
            Assert.AreEqual( 42, lambda.Compile( preferInterpretation: true )() );
        }
    }

    [TestMethod]
    [DataRow( "var a = new[] { 1 }; a[^\"x\"];", "'^' needs a whole number, but found a 'System.String'" )]
    [DataRow( "var a = new[] { 1 }; a[1.5..];", "'..' needs a whole number or a '^' on each side, but found a 'System.Double'" )]
    [DataRow( "var d = new Dictionary<string, int>(); d[^1];", "System.Collections.Generic.Dictionary" )]
    [DataRow( "var e = new[] { 1 }.Select( x => x ); e[^1];", "has no 'Length' or 'Count' to count from" )]
    [DataRow( "5[^1];", "has no 'Length' or 'Count' to count from" )]
    [DataRow( "var a = new[] { 1, 2 }; a[..1] = a;", "" )]
    [DataRow( "var a = new[] { 1, 2 }; int.TryParse( \"1\", out a.ToArray()[^1] );", "Put what comes before the '[' in a variable first" )]
    [DataRow( "const int[] a = null; 1..2..3;", "" )]
    public void Mistake_ShouldSayWhatIsWrong( string script, string message )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        StringAssert.Contains( error.Message, message );
    }
}
