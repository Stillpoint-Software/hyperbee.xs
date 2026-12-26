namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// The statements of <see cref="CSharpSyntaxTests"/> for tuples.
/// </summary>
internal static class CSharpTupleCases
{
    private const string Pair = "var t = ( 1, \"a\" );";
    private const string Words = "var d = new Dictionary<string, int> { { \"a\", 1 }, { \"b\", 2 } };";
    private const string Pairs = "var l = new List<(int, string)> { ( 1, \"a\" ), ( 2, \"b\" ) };";

    public static readonly (string Setup, string Result)[] Values =
    [
        ("", "( 1, 2 )"), ("", "( 1, \"a\", 'c', 2.5 )"), ("", "( 1, 2, 3, 4, 5, 6, 7 )"), ("", "( ( 1, 2 ), 3 )"), ("", "( 1, ( 2, ( 3, 4 ) ) )"),
        ("", "( 1, 2 ).Item2"), ("", "( 1, 2 ).ToString()"), (Pair, "t.Item1 + t.Item2"), (Pair + " t.Item1 = 5;", "t"), (Pair + " t.Item1++;", "t.Item1"),
        ("int x = 1;", "( x + 1, x == 1 ? \"a\" : \"b\" )"), ("int x = 1, y = 2;", "( x < y, y > x )"), ("int x = 1, y = 2;", "( x, y )"), ("", "( new List<int> { 1, 2 }.Count, new Dictionary<string, int>() )"),
        ("", "( Math.Max( 1, 2 ), \"a,b)\", ',' )"), ("", "( /* a, b ) */ 1, 2 )"), ("", "$\"{( 1, 2 )}\""), ("", "$\"{( 1, 2 ).Item1}\""),
        ("bool b = true;", "b ? ( 1, 2 ) : ( 3, 4 )"), ("bool b = true;", "b ? ( 1, 2L ) : ( 3, 4L )"), ("", "new[] { ( 1, 2 ), ( 3, 4 ) }"), ("", "new[] { ( 1, \"a\" ) }.Length"),
        ("", "new List<int> { 3, 1 }.Select( x => ( x, x * 2 ) )"), ("", "new List<int> { 3, 1 }.Select( x => ( x, x * 2 ) ).OrderBy( p => p.Item1 ).First().Item2"), ("", "new List<int> { 1 }.Select( ( x, i ) => ( i, x ) ).ToList()"),
        ("Func<int, (int, int)> f = x => ( x, x );", "f( 2 )"), ("Func<(int, int), int> f = p => p.Item1 + p.Item2;", "f( ( 2, 3 ) )"), ("Func<(int, int)> f = () => { return ( 1, 2 ); };", "f()"),
        ("object o = ( 1, 2 );", "o.ToString()"), ("", "( 1, 2 ).Equals( ( 1, 2 ) )"), ("", "( 1, 2 ).GetHashCode() == ( 1, 2 ).GetHashCode()"), ("", "( 1, 2 ).CompareTo( ( 1, 3 ) )"),
        ("var n = 0;", "( n++, n++, n )"), ("int x = 0;", "( x = 5, x )"), ("var h = new HashSet<(int, int)> { ( 1, 2 ), ( 1, 2 ) };", "h.Count"), ("var d = new Dictionary<(int, int), string> { [( 1, 2 )] = \"a\" };", "d[( 1, 2 )]"),
    ];

    public static readonly (string Setup, string Result)[] Types =
    [
        ("( int, string ) t = ( 1, \"a\" );", "t"), ("(int, string) t = ( 1, null );", "t"), ("( long, object ) t = ( 1, \"a\" );", "t"), ("( byte, float ) t = ( 1, 2 );", "t"), ("( int?, string ) t = ( null, null );", "t"),
        ("( int, int )? t = ( 1, 2 );", "t"), ("( int, int )? t = null;", "t"), ("( int, int )? t = ( 1, 2 );", "t.Value.Item1"), ("( int, int )[] t = { ( 1, 2 ), ( 3, 4 ) };", "t"), ("( int, int )[] t = { ( 1, 2 ), ( 3, 4 ) };", "t[1].Item1"),
        ("( ( int, int ), string ) t = ( ( 1, 2 ), \"a\" );", "t.Item1.Item2"), ("( int[], List<string> ) t = ( new[] { 1 }, new List<string>() );", "t.Item1.Length"), ("( Func<int, int>, int ) t = ( x => x + 1, 2 ); var f = t.Item1;", "f( t.Item2 )"),
        ("var t = ( 1, 2 ); ( long, double ) u = t;", "u"), ("var t = ( 1, ( 2, 3 ) ); ( long, ( long, int ) ) u = t;", "u"), ("var t = ( 1, 2 ); ( long, long )? u = t;", "u"), ("( int, int )? t = ( 1, 2 ); ( long, long )? u = t;", "u"), ("( int, int )? t = null; ( long, long )? u = t;", "u"),
        ("var t = ( 1, \"a\" ); object o = t;", "( ( int, string ) ) o"), ("var x = 300L;", "( ( int, byte ) ) ( x, x )"), ("var t = ( 2.7, 'a' );", "( ( int, int ) ) t"), ("", "( ( long, long ) ) ( 1, 2 )"),
        ("", "new List<( int, string )>()"), ("", "new List<( int, string )> { ( 1, \"a\" ) }"), ("", "new Dictionary<string, ( int, int )> { { \"a\", ( 1, 2 ) } }[\"a\"].Item2"), ("", "new ( int, int )[2]"), ("", "new ( int, string )[] { ( 1, \"a\" ) }"), ("", "new List<( int, ( int, int )[] )>().Count"),
        ("", "default( ( int, string ) )"), ("", "typeof( ( int, string ) ) == typeof( ValueTuple<int, string> )"), ("", "typeof( ( int, string )[] ).Name"), ("List<( int, string )> l = new List<( int, string )>();", "l.Count"), ("Func<( int, int ), int> f = ( ( int, int ) p ) => p.Item2;", "f( ( 1, 2 ) )"),
        ("( int, int ) a = ( 1, 2 ), b = ( 3, 4 );", "b"), ("( int, int ) t; t = ( 5, 6 );", "t"), ("var t = ( 1L, 2L ); t = ( 5, 6 );", "t"), ("ValueTuple<int, int> t = ( 1, 2 );", "t"), ("( DateTime, DayOfWeek ) t = ( default( DateTime ), 0 );", "t.Item2"),
        ("const int k = 5; ( long, int ) t = ( k, k );", "t"), ("( int, string )\n  t = ( 1, \"a\" );", "t"), ("( int /* a, b */, string ) t = ( 1, \"a\" );", "t"), ("", "new List<( int, int )> { ( 3, 1 ), ( 1, 2 ) }.Select( p => new Dictionary<int, ( int, int )>() ).Count()"),
    ];

    public static readonly (string Setup, string Result)[] Comparisons =
    [
        ("", "( 1, 2 ) == ( 1, 2 )"), ("", "( 1, 2 ) != ( 1, 2 )"), ("", "( 1, 2 ) == ( 1, 3 )"), ("", "( 1, 2 ) != ( 1, 3 )"), (Pair, "t == ( 1, \"a\" )"), (Pair, "( 1, \"b\" ) == t"), (Pair, "t == t"), (Pair, "t != t"),
        ("", "( 1, 2 ) == ( 1L, 2.0 )"), ("( long, int ) a = ( 1, 2 ); ( int, long ) b = ( 1, 2 );", "a == b"), ("string s = null;", "( 1, s ) == ( 1, null )"), ("int? n = null;", "( n, 1 ) == ( null, 1 )"), ("", "( ( 1, 2 ), 3 ) == ( ( 1, 2 ), 3 )"), ("", "( ( 1, 2 ), 3 ) != ( ( 1, 4 ), 3 )"),
        ("", "( double.NaN, 1 ) == ( double.NaN, 1 )"), ("", "( double.NaN, 1 ) != ( double.NaN, 1 )"), ("( int, int )? a = ( 1, 2 );", "a == ( 1, 2 )"), ("( int, int )? a = null;", "a == ( 1, 2 )"), ("( int, int )? a = null;", "a == null"), ("( int, int )? a = ( 1, 2 );", "a != null"), ("( int, int )? a = null, b = null;", "a == b"), ("( int, int )? a = null; ( long, long )? b = ( 1, 2 );", "a != b"),
        ("var n = 0; var b = ( n++, n++ ) == ( 5, n++ );", "n"), ("var n = 0; Func<int> f = () => ++n; var b = ( f(), f() ) == ( f(), f() );", "n"), ("", "( DayOfWeek.Friday, 1 ) == ( DayOfWeek.Friday, 1 )"), ("", "( 1, 2 ) == ( 1, 2 ) && true"), ("", "!( ( 1, 2 ) == ( 1, 2 ) )"),
        ("var d = DateTime.MinValue;", "( d, 1 ) == ( DateTime.MinValue, 1 )"),
    ];

    public static readonly (string Setup, string Result)[] Parts =
    [
        ("var ( a, b ) = ( 1, \"x\" );", "a + b"), (Pair + " var ( a, b ) = t;", "b + a"), ("( int a, string b ) = ( 1, \"x\" );", "a + b"), ("( long a, object b ) = ( 1, \"x\" );", "( a, b )"), ("( var a, var b ) = ( 1, 2 );", "a + b"), ("( int a, var b ) = ( 1, 2 );", "a - b"),
        ("int a = 1, b = 2; ( a, b ) = ( b, a );", "( a, b )"), ("int a = 1, b = 2, c = 3; ( a, b, c ) = ( c, a, b );", "( a, b, c )"), ("int a; string b; ( a, b ) = ( 1, \"x\" );", "a + b"), ("int a = 0; ( a, var b ) = ( 1, 2 );", "a + b"), ("long a = 0; int b = 0; ( a, b ) = ( 1, 2 );", "( a, b )"), ("byte a; ( a, _ ) = ( 1, 2 );", "a"),
        ("var ( a, _ ) = ( 1, 2 );", "a"), ("var ( _, _, c ) = ( 1, 2, 3 );", "c"), ("( _, var b ) = ( 1, 2 );", "b"), ("( int _, int b ) = ( 1, 2 );", "b"), ("( var _, var b ) = ( 1, 2 );", "b"), ("var n = 0; ( _, _ ) = ( n++, n++ );", "n"),
        ("var ( a, ( b, c ) ) = ( 1, ( 2, 3 ) );", "a + b * c"), ("( int a, ( long b, var c ) ) = ( 1, ( 2, 3 ) );", "( a, b, c )"), ("( var a, var ( b, c ) ) = ( 1, ( 2, 3 ) );", "a + b * c"), ("var t = ( 1, ( 2, 3 ) ); var ( a, ( b, _ ) ) = t;", "a + b"), ("int a = 1, b = 2, c = 3; ( a, ( b, c ) ) = ( c, ( a, b ) );", "( a, b, c )"),
        ("var x = new[] { 1, 2, 3 }; ( x[0], x[2] ) = ( x[2], x[0] );", "x"), ("var i = 0; var x = new int[3]; ( x[i++], x[i++] ) = ( i, i * 10 );", "x"), ("var h = new Holder(); ( h.Number, _ ) = ( 5, 6 );", "h.Number"), ("var h = new Holder(); ( h.Read().Number, h.Read().Next ) = ( 5, null );", "h.Reads * 10 + h.Number"), ("var p = new Pair(); ( p.A, p.B ) = ( 1, 2 );", "p.A * 10 + p.B"),
        ("var k = new KeyValuePair<string, int>( \"a\", 1 ); var ( key, value ) = k;", "key + value"), ("var ( a, b ) = Tuple.Create( 1, \"x\" );", "a + b"), ("var ( a, b, c ) = new Point3( 1, 2, 3 );", "a + b * c"), ("var ( a, b ) = new Point3( 1, 2, 3 );", "a + b"), ("( long a, _, var c ) = new Point3( 1, 2, 3 );", "a + c"), ("var ( a, ( b, c ) ) = ( 1, new Point3( 4, 5, 6 ) );", "a + b + c"), ("var ( a, b ) = new Extended { Number = 4 };", "a + b"),
        (Words + " var s = \"\"; foreach ( var ( k, v ) in d ) s += k + v;", "s"), (Words + " var s = 0; foreach ( var ( _, v ) in d ) { s += v; }", "s"), (Words + " var s = \"\"; foreach ( ( string k, var v ) in d ) { s += k + v; }", "s"), (Pairs + " var s = \"\"; foreach ( ( int a, string b ) in l ) { s += a + b; }", "s"), ("var s = 0; foreach ( var ( a, ( b, c ) ) in new[] { ( 1, ( 2, 3 ) ) } ) s += a + b * c;", "s"),
        (Pairs + " var s = 0; foreach ( ( int, string ) t in l ) s += t.Item1;", "s"), (Words + " var f = new List<Func<int>>(); foreach ( var ( _, v ) in d ) f.Add( () => v );", "f.Select( x => x() )"), (Pairs + " var s = 0; foreach ( var ( a, b ) in l ) { if ( a == 1 ) continue; s += a; break; }", "s"), ("long a = 0; var s = 0L; foreach ( ( long x, _ ) in new[] { ( 1, 2 ), ( 3, 4 ) } ) { a = x; s += a; }", "s"),
        ("var n = 0; for ( var ( i, j ) = ( 0, 10 ); i < j; i++, j-- ) n++;", "n"), ("var n = 0; int i, j; for ( ( i, j ) = ( 0, 4 ); i < j; ( i, j ) = ( i + 1, j - 1 ) ) n++;", "n"), ("int a = 0, b = 1; for ( var i = 0; i < 10; i++ ) ( a, b ) = ( b, a + b );", "a"),
        ("int a = 0, b = 0; var t = ( a, b ) = ( 1, 2 );", "t"), ("int a = 0, b = 0, c = 0, d = 0; ( a, b ) = ( c, d ) = ( 1, 2 );", "( a, b, c, d )"), ("long a = 0; int b = 0; var t = ( a, b ) = ( 1, 2 );", "t"), ("var x = 1; if ( x == 1 ) ( x, _ ) = ( 5, 6 ); else x = 7;", "x"), ("var x = 1; if ( x == 1 ) { x = 2; } ( x, _ ) = ( 5, 6 );", "x"),
        ("Func<int, int, int> f = ( a, b ) => { var ( x, y ) = ( b, a ); return x - y; };", "f( 1, 5 )"), ("var l = new List<int> { 1, 2 };", "l.Select( v => { var ( a, b ) = ( v, v * 2 ); return a + b; } ).Sum()"), ("int a = 0; Action f = () => ( a, _ ) = ( 5, 6 ); f();", "a"), ("var ( f, g ) = ( (Func<int, int>) ( v => v + 1 ), 2 );", "f( g )"), ("Func<int, int> f; int g; ( f, g ) = ( v => v + 1, 2 );", "f( g )"),
        ("string a = \"q\"; int b = 0; ( a, b ) = ( null, 1 );", "a"), ("int? a = 0; ( a, _ ) = ( null, 1 );", "a"), ("var ( a, b, c, d, e, f, g ) = ( 1, 2, 3, 4, 5, 6, 7 );", "a + g"), ("( ( int, int ) a, int b ) = ( ( 1, 2 ), 3 );", "a.Item2 + b"), ("var _ = 5; ( _, var b ) = ( 1, 2 );", "_ + b"),
    ];
}

public class Point3( int x, int y, int z )
{
    public void Deconstruct( out int a, out int b, out int c ) => (a, b, c) = (x, y, z);
    public void Deconstruct( out int a, out int b ) => (a, b) = (x, y);
}

public class Extended
{
    public int Number { get; set; }
}

public static class ExtendedExtensions
{
    public static void Deconstruct( this Extended value, out int half, out int twice ) => (half, twice) = (value.Number / 2, value.Number * 2);
}
