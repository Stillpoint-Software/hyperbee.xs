using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A declaration in a statement that has no block of its own, such as in the condition of a loop.
/// </summary>
[TestClass]
public class DeclarationPlaceTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]

    // In the head of a statement

    [DataRow( "while ( var y = false ) { } 1;", "1" )]
    [DataRow( "while ( bool y = false ) { } 1;", "1" )]
    [DataRow( "var n = 0; while ( ( var y = n + 1 ) < 4 ) { n = y; } n;", "3" )]
    [DataRow( "var n = 0; while ( ( int y = n + 1 ) < 4 ) n = y; n;", "3" )]
    [DataRow( "var n = 0; while ( ( const int k = 3 ) > n ) n++; n;", "3" )]
    [DataRow( "var n = 0; while ( ( var ( a, b ) = ( n, 3 ) ).Item1 < 3 ) { n = a + 1; } n;", "3" )]
    [DataRow( "var n = 0; do { n++; } while ( ( var y = n ) < 3 ); n;", "3" )]
    [DataRow( "var r = 0; for ( var i = 0; ( var y = i * 2 ) < 6; i++ ) { r += y; } r;", "6" )]
    [DataRow( "var r = 0; for ( var i = 0; i < 3; i = ( var z = i + 1 ) ) { r += i; } r;", "3" )]
    [DataRow( "var t = 0; foreach ( var x in ( var l = new List<int> { 1, 2 } ) ) { t += x + l.Count; } t;", "7" )]
    [DataRow( "var t = 0; foreach ( var ( a, b ) in ( var l = new[] { ( 1, 2 ) } ) ) { t += a + b + l.Length; } t;", "4" )]
    [DataRow( "using ( var m = ( var k = new System.IO.MemoryStream() ) ) { k.Length; }", "0" )]
    [DataRow( "var r = 0; switch ( var y = 2 ) { case 2: r = y + 1; break; } r;", "3" )]
    [DataRow( "var r = 0; switch ( 2 ) { case 2 when ( var y = 5 ) > 3: r = y; break; } r;", "5" )]
    [DataRow( "2 switch { 2 when ( var y = 5 ) > 3 => y, _ => 0 };", "5" )]
    [DataRow( "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( ( var y = e.Message ) == \"a\" ) { y; }", "a" )]

    // As the whole body, without braces

    [DataRow( "var n = 0; while ( n < 3 ) var x = n++; n;", "3" )]
    [DataRow( "var n = 0; while ( n < 3 ) int x = n++; n;", "3" )]
    [DataRow( "var n = 0; while ( n < 3 ) int x = n++, z = n++; n;", "4" )]
    [DataRow( "var n = 0; do var x = n++; while ( n < 3 ); n;", "3" )]
    [DataRow( "var t = 0; for ( var i = 0; i < 3; i++ ) var x = t += i; t;", "3" )]
    [DataRow( "var t = 0; foreach ( var i in new[] { 1, 2 } ) var x = t += i; t;", "3" )]
    [DataRow( "using ( var m = new System.IO.MemoryStream() ) var x = m.Length; 1;", "1" )]
    [DataRow( "lock ( new object() ) var x = 5; 1;", "1" )]

    // Its scope ends with the statement, and a nested or a later one can use the name again

    [DataRow( "var y = 5; { while ( ( var y = 1 ) < 0 ) { } } y;", "5" )]
    [DataRow( "while ( ( var y = 1 ) < 0 ) { } while ( ( var y = \"a\" ) == \"b\" ) { } var y = 9; y;", "9" )]
    [DataRow( "var n = 0; while ( ( var y = n + 1 ) < 4 ) { while ( ( var z = y ) < 0 ) { } n = y; } n;", "3" )]
    [DataRow( "var n = 0; while ( ( var y = n + 1 ) < 4 ) { { var y = 7; n += y; } } n;", "7" )]
    [DataRow( "int F( int n ) { while ( ( var y = n - 1 ) > 0 ) { return F( y ) + y; } return 0; } F( 4 );", "6" )]
    [DataRow( "Func<int, int> f = n => { while ( ( var y = n + 1 ) < 4 ) { n = y; } return n; }; f( 0 );", "3" )]
    [DataRow( "async { var n = 0; while ( ( var y = await Task.FromResult( n + 1 ) ) < 4 ) { n = y; await Task.Yield(); } n; }.Result;", "3" )]
    [DataRow( "enumerable { var n = 0; while ( ( var y = n + 1 ) < 4 ) { yield y; n = y; } }.Sum();", "6" )]

    // All passes of a loop share a variable of its head, as those of a "for" do, and a lambda sees the change.
    // One in the body is a new one in each pass.

    [DataRow( "var fs = new List<Func<int>>(); var n = 0; while ( ( var y = n + 1 ) < 4 ) { fs.Add( () => y ); n = y; } fs.Sum( f => f() );", "12" )]
    [DataRow( "var fs = new List<Func<int>>(); for ( var i = 0; ( var y = i ) < 3; i++ ) { fs.Add( () => y ); } fs.Sum( f => f() );", "9" )]
    [DataRow( "var fs = new List<Func<int>>(); var q = new Queue<int>( [1, 2, 3] ); while ( q.TryPeek( out var v ) ) { fs.Add( () => v ); q.Dequeue(); } fs.Sum( f => f() );", "0" )]
    [DataRow( "var fs = new List<Func<int>>(); var n = 0; while ( n < 3 ) { var y = n++; fs.Add( () => y ); } fs.Sum( f => f() );", "3" )]
    [DataRow( "var n = 0; Func<int> f = null; while ( ( var y = n ) < 1 ) { f = () => y++; f(); n = y; } f(); f();", "2" )]

    public void Declaration_ShouldWork_InAnyStatement( string script, string expected )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        foreach ( var parsed in new[] { tree, Xs.Parse( text ), Xs.Parse( script, new XsDebugger() ) } )
        {
            var lambda = Expression.Lambda<Func<object>>( Expression.Convert( parsed, typeof( object ) ) );

            Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )().ToString(), text );
            Assert.AreEqual( expected, lambda.Compile()().ToString(), text );
            Assert.AreEqual( expected, lambda.Compile( preferInterpretation: true )().ToString(), text );
        }
    }

    [TestMethod]
    [DataRow( "while ( var y = false ) { } y;" )]
    [DataRow( "while ( false ) var y = 1; y;" )]
    [DataRow( "for ( ; var y = false; ) { } y;" )]
    [DataRow( "foreach ( var x in ( var y = new[] { 1 } ) ) { } y;" )]
    [DataRow( "using ( var x = ( var y = new System.IO.MemoryStream() ) ) { } y;" )]
    public void Declaration_ShouldBeUnknown_AfterTheStatement( string script )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        Assert.Contains( "The name 'y' does not exist.", error.Message );
        Assert.AreEqual( script.Length - 2, error.Offset );
    }
}
