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

    // Each pass has a new variable for one in the condition, the step or the body. All passes share one in
    // the first part of a "for".

    [DataRow( "var fs = new List<Func<int>>(); var n = 0; while ( ( var y = n + 1 ) < 4 ) { fs.Add( () => y ); n = y; } fs.Sum( f => f() );", "6" )]
    [DataRow( "var fs = new List<Func<int>>(); for ( var i = 0; ( var y = i ) < 3; i++ ) { fs.Add( () => y ); } fs.Sum( f => f() );", "3" )]
    [DataRow( "var fs = new List<Func<int>>(); var q = new Queue<int>( [1, 2, 3] ); while ( q.TryPeek( out var v ) ) { fs.Add( () => v ); q.Dequeue(); } fs.Sum( f => f() );", "6" )]
    [DataRow( "var fs = new List<Func<int>>(); var q = new Queue<int>( [1, 2, 3] ); while ( q.TryDequeue( out var v ) ) fs.Add( () => v ); string.Join( \",\", fs.Select( f => f() ) );", "1,2,3" )]
    [DataRow( "var fs = new List<Func<int>>(); var q = new Queue<int>( [1, 2, 3, 4] ); while ( q.TryDequeue( out var v ) ) { if ( v == 2 ) continue; if ( v == 4 ) break; fs.Add( () => v ); } string.Join( \",\", fs.Select( f => f() ) );", "1,3" )]
    [DataRow( "var fs = new List<Func<int>>(); var q = new Queue<int>( [1, 2, 3] ); for ( ; q.TryDequeue( out var v ); ) { fs.Add( () => v ); } string.Join( \",\", fs.Select( f => f() ) );", "1,2,3" )]
    [DataRow( "var fs = new List<Func<int>>(); for ( var i = 0; i < 3; i++ ) { fs.Add( () => i ); } string.Join( \",\", fs.Select( f => f() ) );", "3,3,3" )]
    [DataRow( "var fs = new List<Func<int>>(); var q = new Queue<int>( [1, 2, 3] ); for ( q.TryDequeue( out var v ); q.TryDequeue( out v ); ) { fs.Add( () => v ); } string.Join( \",\", fs.Select( f => f() ) );", "0,0" )]
    [DataRow( "var fs = new List<Func<int>>(); for ( var i = 0; i < 3; i = ( var z = i + 1 ), fs.Add( () => z ) ) { } string.Join( \",\", fs.Select( f => f() ) );", "1,2,3" )]
    [DataRow( "var fs = new List<Func<int>>(); var n = 0; do { n++; } while ( ( ( var y = n ) < 3 ) && fs.Append( () => y ).Any() ); n;", "3" )]
    [DataRow( "var fs = new List<Func<int>>(); bool Keep( Func<int> f ) { fs.Add( f ); return true; } var q = new Queue<int>( [1, 2, 3] ); do { } while ( q.TryDequeue( out var v ) && Keep( () => v ) ); string.Join( \",\", fs.Select( f => f() ) );", "1,2,3" )]
    [DataRow( "var fs = new List<Func<int>>(); object[] a = [1, 2, \"x\"]; var k = 0; while ( a[k++] is int p ) fs.Add( () => p ); string.Join( \",\", fs.Select( f => f() ) );", "1,2" )]
    [DataRow( "async { var fs = new List<Func<int>>(); var q = new Queue<int>( [1, 2, 3] ); while ( q.TryDequeue( out var v ) ) { await Task.Yield(); fs.Add( () => v ); } string.Join( \",\", fs.Select( f => f() ) ); }.Result;", "1,2,3" )]
    [DataRow( "async { var fs = new List<Func<int>>(); var n = 0; for ( ; ( var v = await Task.FromResult( n ) ) < 3; n = v + 1 ) { await Task.Yield(); fs.Add( () => v ); } string.Join( \",\", fs.Select( f => f() ) ); }.Result;", "0,1,2" )]
    [DataRow( "string.Join( \",\", enumerable { var q = new Queue<int>( [1, 2, 3] ); while ( q.TryDequeue( out var v ) ) { yield () => v; } }.ToList().Select( f => f() ) );", "1,2,3" )]

    // One that the text of the tree can't declare where the condition first names it

    [DataRow( "var fs = new List<Func<string>>(); object[] a = [\"a\", \"b\", 1]; var k = 0; for ( ; a[k] is string { Length: 1 } s; k++, s = s + k ) fs.Add( () => s ); string.Join( \",\", fs.Select( f => f() ) );", "a1,b2" )]
    [DataRow( "object[] a = [1, 2, \"x\"]; var k = 0; var t = 0; do { k++; } while ( a[k - 1] is int p && ( t += p ) > 0 ); t;", "3" )]
    [DataRow( "var fs = new List<Func<int>>(); object o = 5; for ( var i = 0; i < 2; i += o is int p ? 1 : 2, fs.Add( () => p ) ) { } fs.Sum( f => f() );", "10" )]
    [DataRow( "var k = 0; var t = 0; while ( ( k < 3 ? new { Id = k } : null ) is { } r ) { t += r.Id; k++; } t;", "3" )]

    // The step of a "for" can use a variable of the condition, also after a "continue"

    [DataRow( "var q = new Queue<int>( [1, 2, 3] ); var n = 0; for ( ; q.TryDequeue( out var v ); n += v ) { } n;", "6" )]
    [DataRow( "var q = new Queue<int>( [1, 2, 3] ); var n = 0; var t = 0; for ( ; q.TryDequeue( out var v ); n += v, t++ ) { if ( v == 2 ) continue; n += 10; } n + t;", "29" )]
    [DataRow( "var q = new Queue<int>( [1, 2, 3] ); var n = 0; for ( ; q.TryDequeue( out var v ); n += v ) { if ( v == 2 ) break; } n;", "1" )]
    [DataRow( "var n = 0; for ( var i = 0; ( var y = i ) < 3; i++ ) { for ( ; ( var z = n - y ) < 4; n++ ) { if ( z == 1 ) continue; } } n;", "6" )]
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
    [DataRow( "do { } while ( var y = false ); y;" )]
    [DataRow( "do { } while ( int.TryParse( \"x\", out var y ) ); y;" )]
    [DataRow( "foreach ( var x in ( var y = new[] { 1 } ) ) { } y;" )]
    [DataRow( "using ( var x = ( var y = new System.IO.MemoryStream() ) ) { } y;" )]
    public void Declaration_ShouldBeUnknown_AfterTheStatement( string script )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        Assert.Contains( "The name 'y' does not exist.", error.Message );
        Assert.AreEqual( script.Length - 2, error.Offset );
    }
}
