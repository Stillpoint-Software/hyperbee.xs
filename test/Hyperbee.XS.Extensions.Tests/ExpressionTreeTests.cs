using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class ExpressionTreeTests
{
    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create(
        typeof( object ).Assembly, typeof( Enumerable ).Assembly, typeof( Queryable ).Assembly, typeof( Expression ).Assembly, typeof( ExpressionTreeTests ).Assembly ) )
    {
        Extensions = [.. XsExtensions.Extensions()]
    } );

    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "new TreeHost().Either( x => x + 1 ) == \"runs\" ? 42 : 0;" )]
    [DataRow( "async { var n = 1; var q = new[] { 1, 2, 3 }.AsQueryable(); await Task.Delay( 1 ); n = 2; q.Where( x => x >= n ).Sum() + 37; }.Result;" )]
    [DataRow( "enumerable { var n = 2; foreach ( var x in new[] { 1, 40, 2 }.AsQueryable().Where( v => v >= n ) ) yield x; }.Sum();" )]
    [DataRow( "int F( int n ) => new[] { 1, 40, 2 }.AsQueryable().Where( v => v >= n ).Sum(); F( 2 );" )]
    [DataRow( "var r = 0; foreach ( var n in new[] { 1, 2 } ) r += new[] { 14, 0 }.AsQueryable().Select( v => v * n ).Sum(); r;" )]
    [DataRow( "new[] { 41 }.AsQueryable().Select( x => { var y = x; return y + 1; } ).First();" )]
    public void Tree_ShouldWork_WithEveryCompiler_AndAsText( string script )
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

    // What reads the tree finds only what the script says

    [TestMethod]
    public void Tree_ShouldNotHoldTheChecksOfTheHost()
    {
        const string Script = "new TreeHost().Text( x => new[] { x }.Any( y => y.Number > 1 ) );";
        var plain = Xs.ParseLambda<Func<string>>( Script ).Compile()();
        var checkedText = Xs.ParseLambda<Func<CancellationToken, string>>( Script, ["token"], new XsCompileOptions { Interruptible = true } ).Compile()( default );

        Assert.AreEqual( "x => new [] {x}.Any(y => (y.Number > 1))", plain );
        Assert.AreEqual( plain, checkedText );
    }

    [TestMethod]
    [DataRow( "System.Linq.Expressions.Expression<Func<int, int>> e = x => \"a\";", "can't be a" )]
    [DataRow( "new TreeHost().Text( x => x.Nope );", "Nope" )]
    public void Mistake_ShouldSayWhatIsWrong( string script, string message ) =>
        Assert.Contains( message, Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) ).Message );
}
