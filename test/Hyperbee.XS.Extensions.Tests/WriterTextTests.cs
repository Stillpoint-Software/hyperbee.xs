using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// What ToXS() writes: text that gives the same result, and that reads like the script it came from.
/// </summary>
[TestClass]
public class WriterTextTests
{
    private static XsParser Xs => new( new XsConfig( TypeResolver.Create( typeof( Enumerable ).Assembly, typeof( List<> ).Assembly, typeof( Queryable ).Assembly ) ) { Extensions = [.. XsExtensions.Extensions()] } );

    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    private static string Write( string script ) => Xs.Parse( script ).ToXS( WriterConfig );

    // One line, with one space between words

    private static string Line( string text ) => string.Join( " ", text.Split( (char[]) null, StringSplitOptions.RemoveEmptyEntries ) );

    [TestMethod]

    // Nothing says the type of the value, because the type of an anonymous object has no name
    [DataRow( "var a = new[] { new { A = 40 } }.ToLookup( x => x.A ); a = null; a == null ? 42 : 0;" )]
    [DataRow( "var a = new[] { new { A = 40 } }.ToLookup( x => x.A ); var f = () => a[40].First().A + 2; if ( a == null ) a = null; f();" )]
    [DataRow( "var a = new[] { new { A = 40 } }.GroupBy( x => x.A ).ToList(); if ( a == null ) a = null; a[0].Key + 2;" )]
    [DataRow( "var a = new[] { new { A = 42 } }.OrderBy( x => x.A ); if ( a == null ) a = null; a.First().A;" )]
    [DataRow( "var ( a, n ) = ( new[] { new { A = 40 } }.OrderBy( x => x.A ), 2 ); a.First().A + n;" )]
    [DataRow( "var ( a, n ) = ( new[] { new { A = 40 } }.GroupBy( x => x.A ).First(), 2 ); a.Key + n;" )]
    [DataRow( "var ( a, n ) = ( new[] { new { A = 40 } }.ToLookup( x => x.A ), 2 ); a[40].First().A + n;" )]
    [DataRow( "var f = ( int x ) => new { A = x }; f = null; f == null ? 42 : 0;" )]
    [DataRow( "var f = ( int x ) => new { A = x }; if ( f == null ) f = null; f( 42 ).A;" )]
    [DataRow( "var r = 0; if ( true ) { var ( f, n ) = ( ( int x ) => new { A = x }, 2 ); r = f( 40 ).A + n; } r;" )]
    [DataRow( "var t = async { new { A = 1 }; }; t = null; t == null ? 42 : 0;" )]
    [DataRow( "var ( t, n ) = ( Task.FromResult( new { A = 40 } ), 2 ); t.Result.A + n;" )]
    [DataRow( "var ( q, n ) = ( new[] { new { A = 40 } }.AsQueryable(), 2 ); q.First().A + n;" )]
    [DataRow( "var a = [new { A = 1 }, new { A = 2 }]; var b = [.. a, new { A = 42 }]; b[^1].A;" )]
    [DataRow( "var a = new[] { new { A = 1 } }; var b = [new { A = 2 }, .. a, .. a.Where( x => x.A > 0 )]; b[0].A * 20 + b.Count - 1;" )]
    [DataRow( "var a = [new { A = 1 }]; a = []; a.Count == 0 ? 42 : 0;" )]
    [DataRow( "var a = [new { A = 1 }]; var b = a.ToArray(); b = [.. a, new { A = 41 }]; b[0].A + b[1].A;" )]
    [DataRow( "var a = [new { A = 1 }]; var b = a.ToArray(); b = []; b.Length == 0 ? 42 : 0;" )]
    [DataRow( "var a = [new { A = 42 }]; var f = () => { if ( a == null ) return null; return a; }; f()[0].A;" )]

    // Lists with the items of others
    [DataRow( "var a = [1, 2]; var b = [.. a, 39]; b.Sum();" )]
    [DataRow( "var a = [1, 2]; int[] b = [.. a, 39]; b.Sum();" )]
    [DataRow( "var a = [1, 2]; long[] b = [.. a, 39]; (int) b.Sum();" )]
    [DataRow( "var a = [1, 2]; HashSet<int> b = [.. a, 39, 1]; b.Sum();" )]
    [DataRow( "var a = [1, 2]; [.. a, 39].Sum();" )]
    [DataRow( "int[] a = [1]; var b = new int[][] { a, [.. a, 40] }; b[0][0] + b[1].Sum();" )]
    [DataRow( "var a = [1, 2]; IEnumerable<int> b = [.. a, 39]; b.Sum();" )]

    // Values that are taken apart
    [DataRow( "var ( a, b ) = ( 40, 2 ); a + b;" )]
    [DataRow( "( int a, long b ) = ( 40, 2 ); a + (int) b;" )]
    [DataRow( "( int a, var b ) = ( 40, \"ab\" ); a + b.Length;" )]
    [DataRow( "( string a, var b ) = ( null, 42 ); a == null ? b : 0;" )]
    [DataRow( "( Func<int, int> f, var b ) = ( x => x + 2, 40 ); f( b );" )]
    [DataRow( "( int[] a, var b ) = ( [40, 1], 2 ); a[0] + b;" )]
    [DataRow( "var a = 2; var b = 40; ( a, b ) = ( b, a ); a + b * ( a == 40 ? 1 : 0 );" )]
    [DataRow( "var a = 1; ( a, var b ) = ( 40, 2 ); a + b;" )]
    [DataRow( "var ( a, ( b, _ ) ) = ( 40, ( 2, 9 ) ); a + b;" )]
    [DataRow( "( var a, ( int b, var _ ) ) = ( 40, ( 2, 9 ) ); a + b;" )]
    [DataRow( "var i = 0; var x = new[] { 1, 2 }; ( x[i++], x[i++] ) = ( 40, 0 ); x[0] + i;" )]
    [DataRow( "var x = [1, 2]; ( x[0], x[1] ) = ( x[1], x[0] ); x[0] * 20 + x[1] * 2;" )]
    [DataRow( "var p = new KeyValuePair<int, string>( 40, \"ab\" ); var ( k, v ) = p; k + v.Length;" )]
    [DataRow( "var t = ( 40, 2 ); var ( a, b ) = t; a + b;" )]
    [DataRow( "var t = ( ( int a, int b ) = ( 40, 2 ) ); t.Item1 + t.Item2 + a - 40;" )]
    [DataRow( "var r = 0; { var ( a, b ) = ( 1, 2 ); r = a; } { var ( a, b ) = ( 41, 2 ); r += a; } r;" )]
    [DataRow( "var ( a, b ) = ( 1, 2 ); { var ( a, c ) = ( 40, 3 ); b = a; } a + b + 1;" )]
    [DataRow( "var r = 0; if ( true ) { r = 1; } ( r, var q ) = ( 40, 2 ); r + q;" )]
    [DataRow( "var ( a, b ) = ( 40, 2 ); var f = () => a + b; f();" )]
    [DataRow( "async { var ( a, b ) = ( await Task.FromResult( 40 ), 2 ); a + b; }.Result;" )]
    [DataRow( "var s = 0; foreach ( var ( a, b ) in new[] { ( 1, 20 ), ( 1, 20 ) } ) { s += a + b; } s;" )]
    [DataRow( "( ( int, int ) a, var b ) = ( ( 40, 1 ), 2 ); a.Item1 + b;" )]
    [DataRow( "var ( a, b ) = ( id: 40, n: 2 ); a + b;" )]
    [DataRow( "( ( int id, int n ) a, var b ) = ( ( 40, 1 ), 2 ); a.id + b;" )]

    // Choices
    [DataRow( "var x = 5; var y = x > 3 ? 42 : 2; y;" )]
    [DataRow( "var x = 5; 40 + ( x > 3 ? 2 : 1 );" )]
    [DataRow( "var x = 5; ( x > 3 ? \"ab\" : \"b\" ).Length + 40;" )]
    [DataRow( "var x = 5; var y = x > 9 ? 1 : x > 4 ? 42 : 3; y;" )]
    [DataRow( "var x = 5; var y = ( x > 4 ? x > 9 : false ) ? 1 : 42; y;" )]
    [DataRow( "var x = 5; string s = x > 9 ? \"a\" : null; s == null ? 42 : 0;" )]
    [DataRow( "var x = 5; string s = x > 9 ? null : \"ab\"; s.Length + 40;" )]
    [DataRow( "var x = 5; Func<int, int> f = x > 9 ? y => y : y => y + 2; f( 40 );" )]
    [DataRow( "var x = 5; var y = 0; var z = x > 3 ? y = 40 : 1; z + 2;" )]
    [DataRow( "var x = 5; object o = x > 3 ? 42 : \"a\"; o as int;" )]
    [DataRow( "var x = 5; int? n = x > 3 ? 42 : null; n ?? 0;" )]
    [DataRow( "var x = 5; var n = x > 3 ? 42 : 1L; (int) n;" )]
    [DataRow( "int F( int n ) => n < 1 ? 0 : 2 + F( n - 1 ); F( 21 );" )]
    [DataRow( "var x = 5; `{( x > 3 ? \"a\" : \"b\" )}`.Length + 41;" )]
    [DataRow( "var x = 5; var y = x switch { > 3 => 42, 1 => 2, _ => 3 }; y;" )]
    [DataRow( "string s = \"ab\"; ( s?.Length ?? 0 ) + 40;" )]
    [DataRow( "string s = null; s?.Trim()?.Length ?? 42;" )]
    [DataRow( "var y = if ( 1 < 2 ) { var z = 40; z + 2; } else { 3; }; y;" )]
    [DataRow( "Math.Max( 1 < 2 ? 42 : 1, 2 );" )]

    // Types
    [DataRow( "int? n = null; n ??= 42; n.Value;" )]
    [DataRow( "int? n = 40; object o = n; ( o as int? ?? 5 ) + 2;" )]
    [DataRow( "object o = 40; ( o as? int ?? 5 ) + 2;" )]
    [DataRow( "var l = new List<( int, int )>(); l.Add( ( 40, 2 ) ); l[0].Item1 + l[0].Item2;" )]
    [DataRow( "var d = new Dictionary<string, int?>(); d[\"a\"] = 42; d[\"a\"] ?? 0;" )]
    [DataRow( "( int, int ) t = default( ( int, int ) ); t.Item1 + 42;" )]
    [DataRow( "( int, int )? t = null; t == null ? 42 : 0;" )]
    [DataRow( "Func<( int, int ), int?> f = t => t.Item1 + t.Item2; f( ( 40, 2 ) ).Value;" )]
    [DataRow( "object o = ( 40, 2 ); o is ( int, int ) ? 42 : 0;" )]
    [DataRow( "typeof( ( int, int ) ).IsValueType && typeof( int? ).IsValueType ? 42 : 0;" )]
    [DataRow( "var a = new ( int, int )[2]; a[0].Item1 + 42;" )]
    [DataRow( "var a = new int?[2]; a[0] ?? 42;" )]
    public void Text_ShouldGiveTheSameResult( string script )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );
        var again = Xs.Parse( text );

        foreach ( var parsed in new[] { tree, again, Xs.Parse( again.ToXS( WriterConfig ) ) } )
        {
            var lambda = Lambda<Func<int>>( parsed );
            Assert.AreEqual( 42, HyperbeeCompiler.Compile( lambda )(), text );
            Assert.AreEqual( 42, lambda.Compile()(), text );
        }
    }

    // A script that has no value, and whose text would have one without its last braces

    [TestMethod]
    [DataRow( "int x = 2; var r = 0; switch ( x ) { case 1: r = 1; break; case 2: r = 5; break; default: r = 6; break; }" )]
    [DataRow( "int x = 5; var r = 0; switch ( x ) { case > 3: r = 1; break; }" )]
    [DataRow( "int i = 0; var r = 0; switch ( i++ ) { case > 3: r = 1; break; case 1: r = 2; break; case < 1: r = 3; break; }" )]
    [DataRow( "object v = 5; var r = 0; switch ( v ) { case 5: r = 1; break; case \"a\": r = 2; break; }" )]
    [DataRow( "int[] x = [1, 2, 3]; var r = 0; switch ( x ) { case [_, .. var rest] when rest.Length > 5: r = 1; break; case [.. var rest]: r = rest.Length; break; default: break; }" )]
    [DataRow( "void Set( ref int x ) { x = 42; } var a = 1; Set( ref a );" )]
    [DataRow( "void Set( ref int x ) => x++; var a = 1; Set( ref a ); Set( ref a );" )]
    [DataRow( "void Set( ref int? x ) { x ??= 5; } int? a = null; Set( ref a );" )]
    [DataRow( "void Get( out ( int id, int n ) t ) => t = ( 1, 2 ); Get( out var t );" )]
    [DataRow( "void F( ref int a, int b ) { a += b; } var x = 1; F( b: 5, a: ref x );" )]
    [DataRow( "void F( int a ) { a++; } F( 1 );" )]
    [DataRow( "Action<int> f = x => x++; f( 1 );" )]
    [DataRow( "async { var x = 1; switch ( x ) { case 1: x = 5; break; } };" )]
    [DataRow( "async { var x = await Task.FromResult( 1 ); switch ( x ) { case 1: x = 5; break; } };" )]
    [DataRow( "var f = () => { var x = 1; switch ( x ) { case 1: x = 5; break; } }; f();" )]
    public void Text_ShouldHaveNoValue_WhenTheScriptHasNone( string script )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        Assert.AreEqual( tree.Type, Xs.Parse( text ).Type, text );
    }

    [TestMethod]
    [DataRow( "var a = 1; var b = 2; ( a, b ) = ( b, a ); a;", "( a, b ) = ( b, a );" )]
    [DataRow( "var ( a, b ) = ( 1, 2 ); a + b;", "var ( a, b ) = ( 1, 2 ); a + b;" )]
    [DataRow( "var ( a, ( b, _ ) ) = ( 1, ( 2, 3 ) ); a + b;", "var ( a, ( b, _ ) ) = ( 1, ( 2, 3 ) );" )]
    [DataRow( "( int a, long b ) = ( 1, 2 ); a + b;", "( int a, long b ) = ( 1, 2 );" )]
    [DataRow( "var x = 5; var y = x > 3 ? 1 : 2; y;", "var y = x > 3 ? 1 : 2;" )]
    [DataRow( "int F( int n ) => n < 2 ? 1 : n * F( n - 1 ); F( 5 );", "n < 2 ? 1 : n * F(n - 1)" )]
    [DataRow( "int? n = null; n;", "default(int?)" )]
    [DataRow( "( int, int ) t; t = ( 1, 2 ); t;", "( 1, 2 )" )]
    [DataRow( "List<( int, string )> l = null; l;", "default(List<( int, string )>)" )]
    [DataRow( "var a = [1]; var b = [.. a, 2]; b;", "var b = [.. a, 2];" )]
    [DataRow( "var x = 5; if ( x > 3 ) { 1; } else { 2; }", "if(x > 3) { 1; } else { 2; }" )]
    [DataRow( "5 is void ? 1 : 2;", "5 is void" )]
    public void Text_ShouldReadLikeTheScript( string script, string expected ) =>
        Assert.Contains( expected, Line( Write( script ) ) );
}
