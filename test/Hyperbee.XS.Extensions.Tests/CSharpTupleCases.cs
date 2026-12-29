namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// The statements of <see cref="CSharpSyntaxTests"/> for tuples.
/// </summary>
internal static class CSharpTupleCases
{
    private const string Pair = "var t = ( 1, \"a\" );";
    private const string Words = "var d = new Dictionary<string, int> { { \"a\", 1 }, { \"b\", 2 } };";
    private const string Pairs = "var l = new List<(int, string)> { ( 1, \"a\" ), ( 2, \"b\" ) };";

    private const string Named = "var l = new List<( int id, string name )> { ( 1, \"a\" ), ( 2, \"b\" ) };";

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

    public static readonly (string Setup, string Result)[] Patterns =
    [
        ("var t = ( 1, 2 );", "t is ( 1, 2 )"),
        ("var t = ( 1, 2 );", "t is ( 1, 3 )"),
        ("var t = ( 1, 2 );", "t is ( > 0, _ )"),
        ("var t = ( 1, 2 );", "t is ( 1, var y ) ? y : 0"),
        ("var t = ( 1, 2 );", "t is var ( a, b ) ? a + b : 0"),
        ("var t = ( 1, ( 2, 3 ) );", "t is var ( a, ( _, c ) ) ? a + c : 0"),
        ("var t = ( 1, ( 2, \"a\" ) );", "t is ( 1, ( > 1, string s ) ) ? s : \"no\""),
        ("var t = ( x: 1, y: 2 );", "t is ( x: 1, y: var v ) ? v : 0"),
        ("var t = ( x: 1, y: 2 );", "t is ( Item1: 1, 2 )"),
        ("var t = ( 1, 2 );", "t is ( 1, 2 ) q ? q.Item2 : 0"),
        ("var t = ( 1, 2 );", "t is ( 1, _ ) { Item2: > 1 }"),
        ("var t = ( 1, 2 );", "t is not ( 1, 3 )"),
        ("var t = ( 1, 2 );", "t is ( 1, 3 ) or ( 1, 2 )"),
        ("var t = ( 1, 2 );", "t is ( 1 or 2, not 5 )"),
        ("var t = ( 1, 2 );", "t is ( 1, 2 ) && t.Item1 == 1"),
        ("var t = ( 1, 2 );", "t is ( (1), (int) 2 )"),
        ("var t = ( 1, 2 );", "t is ( ( 1 + 1 ) - 1, 2 )"),
        ("(int, int)? t = ( 1, 2 );", "t is ( 1, var y ) ? y : 0"),
        ("(int, int)? t = null;", "t is ( 1, 2 )"),
        ("(int, int)? t = null;", "t is ( _, _ )"),
        ("var t = ( 1, (string) null );", "t is ( 1, null )"),
        ("var a = 1; var b = 2;", "( a, b ) is ( 1, 2 )"),
        ("var a = 1; var b = 2;", "( a, b ) switch { ( 1, 1 ) => \"one\", ( 1, var y ) => \"y\" + y, _ => \"other\" }"),
        ("var a = true; var b = false;", "( a, b ) switch { ( true, true ) => 2, ( false, false ) => 0, _ => 1 }"),
        ("var a = true; var b = false;", "( a, b ) switch { ( true, _ ) => 1, ( _, true ) => 2, ( false, false ) => 3 }"),
        ("var t = ( 5, 2 );", "t switch { ( var x, var y ) when x < y => \"less\", ( var x, var y ) => \"more\" + ( x - y ) }"),
        ("var t = ( 5, 2 ); var r = 0; switch ( t ) { case ( 5, 1 ): r = 1; break; case ( 5, var y ) when y > 1: r = y; break; default: r = 9; break; }", "r"),
        ("var a = 5; var b = 2; var r = 0; switch ( a, b ) { case ( 5, 2 ): r = 1; break; default: r = 9; break; }", "r"),
        ("var p = new Point3( 1, 2, 3 );", "p is ( 1, 2 )"),
        ("var p = new Point3( 1, 2, 3 );", "p is ( 1, var y, 3 ) ? y : 0"),
        ("var p = new Point3( 1, 2, 3 );", "p is Point3( > 0, _ )"),
        ("var p = new Point3( 1, 2, 3 );", "p is Point3( var a, var b ) q ? a + b + ( q == p ? 10 : 0 ) : 0"),
        ("var p = new Point3( 1, 2, 3 );", "p is var ( a, b, c ) ? a + b + c : 0"),
        ("var p = new Point3( 1, 2, 3 );", "p is ( a: 1, b: 2 )"),
        ("Point3 p = null;", "p is ( _, _ )"),
        ("object p = new Point3( 1, 2, 3 );", "p is Point3( 1, _, var z ) ? z : 0"),
        ("object p = 5;", "p is Point3( _, _ )"),
        ("object p = new Point3( 1, 2, 3 );", "p switch { Point3( 9, _ ) => 1, Point3( _, 2 ) { } => 2, _ => 3 }"),
        ("object o = ( 1, \"a\" );", "o is ( 1, \"a\" )"),
        ("object o = ( 1, \"a\" );", "o is ( int n, string s ) ? s + n : \"\""),
        ("object o = ( 1, \"a\" );", "o is ( int, int )"),
        ("object o = ( 1, \"a\" );", "o is ( _, _, _ )"),
        ("object o = 5;", "o is ( _, _ )"),
        ("object o = null;", "o is ( _, _ )"),
        ("object o = ( 1, 2 );", "o is ( _, _ ) and var q ? q.ToString() : \"\""),
        ("(int x, int y)? t = ( 1, 2 );", "t is ( x: 1, y: var v ) ? v : 0"),
        ("var t = ( 1, 5 );", "t is ( < 5, > 3 )"),
        ("var t = ( 1, 5 ); var n = 0; while ( t is ( < 4, var y ) ) { n += y; t.Item1++; }", "n"),
        ("object o = ( 1, 2 );", "o switch { ( 1, _, _ ) => 3, ( _, 1 ) => 1, ( _, _ ) => 2, _ => 0 }"),
        ("object o = Tuple.Create( 1, 2 );", "o is ( 1, 2 )"),
        ("object o = ( 1, \"a\" );", "o is ValueTuple<int, string>( 1, var s ) ? s : \"\""),
        ("var t = Tuple.Create( 1, 2 );", "t is ( 1, var y ) ? y : 0"),
        ("var d = new Dictionary<string, int> { [\"a\"] = 1 };", "d.First() is ( \"a\", var v ) ? v : 0"),
        ("var d = new Dictionary<string, ( int x, int y )> { [\"a\"] = ( 1, 2 ) };", "d.First() is ( _, var v ) ? v.y : 0"),
        ("var l = new List<( int id, string name )> { ( 1, \"a\" ), ( 2, \"b\" ) };", "l.Where( r => r is ( > 1, _ ) ).Single().name"),
        ("var l = new List<( int id, string name )> { ( 1, \"a\" ), ( 2, \"b\" ) };", "l.Select( r => r switch { ( 1, var n ) => n, ( _, var n ) => n + n } ).Last()"),
        ("var h = new TupleHost();", "h is { Best: ( 7, var n ) } ? n : \"\""),
        ("var h = new TupleHost();", "h is { Best: ( id: 7, name: \"best\" ) }"),
    ];

    public static readonly (string Setup, string Result)[] Names =
    [
        ("", "( x: 1, y: 2 ).x"),
        ("var t = ( id: 1, name: \"a\" );", "t.name + t.id"),
        ("var t = ( id: 1, name: \"a\" );", "t.Item1 + t.Item2"),
        ("( int id, string name ) t = ( 1, \"a\" );", "t.name + t.id"),
        ("( int id, string ) t = ( 1, \"a\" );", "t.id + t.Item2"),
        ("var t = ( id: 1, 2 );", "t.id + t.Item2"),
        ("var t = ( id: 1, n: 2 ); t.id = 5; t.n += 2;", "t"),
        ("var t = ( id: 1, n: 2 ); t.id++;", "t.id"),
        ("var t = ( id: 1, n: 2 ); var u = t;", "u.n"),
        ("( long id, object n ) t = ( 1, \"a\" );", "t.id"),
        ("var t = ( id: 1, p: ( x: 2, y: 3 ) );", "t.p.y"),
        ("( int id, ( int x, int y ) p ) t = ( 1, ( 2, 3 ) );", "t.p.x"),
        ("( int x, int y )? t = ( 1, 2 );", "t.Value.y"),
        ("( int x, int y )? t = ( 1, 2 );", "t?.y"),
        ("( int x, int y )? t = null;", "t?.y"),
        ("( int x, int y )[] a = { ( 1, 2 ), ( 3, 4 ) };", "a[1].x"),
        ("var a = new[] { ( x: 1, y: 2 ), ( x: 3, y: 4 ) };", "a[1].y"),
        ("var x = 5; var y = 6; var t = ( x, y );", "t.x * t.y"),
        ("var h = new Holder { Number = 4 }; var t = ( h.Number, h.Next );", "t.Number"),
        ("var s = \"abc\"; var t = ( s.Length, s );", "t.Length + t.s"),
        ("var s = \"abc\"; var t = ( n: s.Length, s );", "t.n"),
        ("var x = 1; var t = ( x, x );", "t.Item2"),
        ("var a = new int[2]; var t = ( a.Length, a.Length );", "t.Item1"),
        ("var b = true; var t = b ? ( x: 1, y: 2 ) : ( x: 3, y: 4 );", "t.y"),
        ("var b = true; var t = b ? ( x: 1, y: 2 ) : ( x: 3, z: 4 );", "t.x"),
        ("( int x, int y )? n = null; var t = n ?? ( x: 1, y: 2 );", "t.y"),
        ("object o = ( 1, 2 );", "( ( ( int x, int y ) ) o ).y"),
        ("", "default( ( int x, string y ) ).x"),
        ("( int x, int y ) p = ( 1, 2 ); ( int a, int b ) q = p;", "q.b"),
        ("( int x, int y ) p = ( 1, 2 ); p = ( 3, 4 );", "p.y"),
        ("var ( a, b ) = ( id: 1, p: ( x: 2, y: 3 ) );", "b.y"),
        ("( int a, ( int x, int y ) b ) = ( 1, ( 2, 3 ) );", "b.y"),
        ("var t = ( id: 1, n: 2 );", "t == ( 1, 2 )"),
        ("var t = ( id: 1, n: 2 );", "t.ToString()"),
        ("var t = ( Item1: 1, Item2: 2 );", "t.Item2"),
        ("var t = ( id: 1, f: (Func<int, int>) ( v => v + 1 ) ); var f = t.f;", "f( t.id )"),
        ("var t = ( id: 1, n: 2 );", "$\"{t.id}\""),
        ("var t = ( id: 1, n: 2 );", "nameof( t.id )"),
        (Named, "l.First().name"),
        (Named, "l[1].id"),
        (Named, "l.Select( r => r.id ).Sum()"),
        (Named, "l.Where( r => r.id > 1 ).First().name"),
        (Named, "l.Where( r => r.id > 1 ).Select( r => r.name ).Single()"),
        (Named, "l.OrderByDescending( r => r.id ).ThenBy( r => r.name ).First().name"),
        (Named, "l.Select( r => ( r.id, upper: r.name.ToUpper() ) ).Last().upper"),
        (Named, "l.Select( r => ( r.id, twice: r.id * 2 ) ).Where( q => q.twice > 2 ).First().id"),
        (Named, "l.Select( ( r, i ) => ( r.name, i ) ).Last().i"),
        (Named, "l.ToDictionary( r => r.id )[2].name"),
        (Named, "l.ToDictionary( r => r.id, r => r.name )[2]"),
        (Named, "l.GroupBy( r => r.name ).Select( g => ( g.Key, count: g.Count() ) ).First().count"),
        (Named, "l.GroupBy( r => r.name ).First().First().id"),
        (Named, "l.GroupBy( r => ( r.id, r.name ) ).First().Key.name"),
        (Named, "l.Zip( l, ( a, b ) => a.id + b.id ).Sum()"),
        (Named, "l.Join( l, a => a.id, b => b.id, ( a, b ) => a.name + b.name ).First()"),
        (Named, "l.SelectMany( r => l, ( r, s ) => ( r.id, s.name ) ).Last().name"),
        (Named, "l.Aggregate( ( a, b ) => a.id > b.id ? a : b ).name"),
        (Named, "l.Aggregate( ( sum: 0, n: 0 ), ( a, r ) => ( a.sum + r.id, a.n + 1 ) ).sum"),
        (Named, "l.Find( r => r.id == 2 ).name"),
        (Named, "l.Exists( r => r.name == \"b\" )"),
        (Named, "l.ToArray()[0].name"),
        (Named, "l.Concat( l ).Distinct().ToList()[0].id"),
        (Named, "l.Any( r => l.Any( q => q.id > r.id ) )"),
        (Named, "l.Select( r => l.Where( q => q.id == r.id ).First().name ).Last()"),
        (Named + " var s = 0; l.ForEach( r => s += r.id );", "s"),
        (Named + " l.Sort( ( a, b ) => b.id - a.id );", "l[0].id"),
        (Named, "l.Select( r => { var q = ( twice: r.id * 2, r.name ); return q; } ).First().twice"),
        (Named, "l.Select( r => { if ( r.id == 1 ) return ( a: 1, b: 2 ); return ( a: 3, b: 4 ); } ).Last().b"),
        (Named, "l.Max( r => r.id )"),
        (Named, "l.Select( r => r ).ToList()[1].name"),
        (Named, "l.FirstOrDefault( r => r.id > 5 ).name"),
        (Named, "l.AsEnumerable().Reverse<( int id, string name )>().First().name"),
        (Named + " var s = \"\"; foreach ( var r in l ) s += r.name;", "s"),
        ("var s = 0; foreach ( ( int a, int b ) t in new[] { ( 1, 2 ) } ) s += t.b;", "s"),
        (Named + " var s = \"\"; foreach ( var ( i, n ) in l ) s += n + i;", "s"),
        ("var d = new Dictionary<string, ( int x, int y )> { [\"a\"] = ( 1, 2 ) };", "d[\"a\"].y"),
        ("var d = new Dictionary<string, ( int x, int y )> { [\"a\"] = ( 1, 2 ) };", "d.Values.First().x"),
        ("var d = new Dictionary<string, ( int x, int y )> { [\"a\"] = ( 1, 2 ) };", "d.First().Value.y"),
        ("var d = new Dictionary<string, ( int x, int y )> { [\"a\"] = ( 1, 2 ) }; d.TryGetValue( \"a\", out var t );", "t.y"),
        ("var d = new Dictionary<( int x, int y ), string> { [( 1, 2 )] = \"a\" };", "d.Keys.First().y"),
        ("var d = new Dictionary<( int x, int y ), string> { [( 1, 2 )] = \"a\" };", "d.Select( p => p.Key.x + p.Value ).First()"),
        ("Func<int, ( int id, int n )> f = v => ( v, v * 2 );", "f( 2 ).n"),
        ("Func<( int id, int n ), int> f = r => r.id + r.n;", "f( ( 1, 2 ) )"),
        ("var f = ( ( int id, int n ) r ) => r.id - r.n;", "f( ( 1, 2 ) )"),
        ("var f = ( int v ) => ( v, twice: v * 2 );", "f( 2 ).twice"),
        ("Func<( int id, int n ), int> f; f = r => r.n;", "f( ( 1, 2 ) )"),
        ("Func<int, ( int id, int n )> f = v => ( v, v * 2 );", "new[] { 1, 2 }.Select( f ).Last().n"),
        ("", "TupleHost.Pair().name"),
        ("var h = new TupleHost();", "h.Best.id"),
        ("var h = new TupleHost();", "h.All().First().name"),
        ("var h = new TupleHost();", "h.All().Select( r => r.name ).First()"),
        ("var h = new TupleHost();", "h.Pick( r => r.id )"),
        ("", "new TupleBox<( int x, int y )>( ( 1, 2 ) ).Value.y"),
        ("var h = new TupleHost();", "h.Nested.Values.First().Item2.deep"),
        ("TupleHost.Try( out var t );", "t.name"),
        ("var h = new TupleHost();", "h.With( r => r.id + r.name )"),
        ("object o = new List<( int id, int n )> { ( 1, 2 ) };", "o is List<( int id, int n )> l ? l[0].n : 0"),
        ("var t = ( id: 1, n: 2 );", "t is { id: 1 }"),
        ("var t = ( id: 1, n: 2 );", "t is var q ? q.n : 0"),
        ("var t = ( id: 1, n: 2 );", "t switch { { n: 2 } => \"two\", _ => \"other\" }"),
        ("var t = ( id: 1, n: 2 );", "( t switch { { n: 2 } => ( a: 1, b: 2 ), _ => ( a: 3, b: 4 ) } ).b"),
    ];

    // More than seven values, which .NET nests in the last one

    public static readonly (string Setup, string Result)[] Long =
    [
        ("", "( 1, 2, 3, 4, 5, 6, 7, 8 )"),
        ("", "( 1, 2, 3, 4, 5, 6, 7, 8, 9 )"),
        ("", "( 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 )"),
        ("", "( 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 )"),
        ("", "( 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 )"),
        ("", "( 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22 )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "t.Item8"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 );", "t.Item7 + t.Item8 * 10 + t.Item14 * 100 + t.Item15 * 1000 + t.Item16 * 10000"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "t.Rest"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "t.Rest.Item2"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "t.GetType() == typeof( ValueTuple<int, int, int, int, int, int, int, ValueTuple<int, int>> )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "typeof( ( int, int, int, int, int, int, int, int ) ) == t.GetType()"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, \"h\" );", "t.ToString()"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, \"h\" ); t.Item8 += \"!\"; t.Item1++;", "t"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 ); t.Item16++; t.Item15 = 5; t.Item8 *= 2;", "t"),
        ("( int, int, int, int, int, int, int, string ) t = ( 1, 2, 3, 4, 5, 6, 7, null );", "t"),
        ("( long, int, int, int, int, int, byte, long, object ) t = ( 1, 2, 3, 4, 5, 6, 7, 8, \"i\" );", "t"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 ); ( long, long, long, long, long, long, long, long, double ) u = t;", "u"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 ); ( int, int, int, int, int, int, int, int, int )? u = t;", "u.Value.Item9"),
        ("( int, int, int, int, int, int, int, int )? t = null; ( long, long, long, long, long, long, long, long )? u = t;", "u"),
        ("object o = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "( ( int, int, int, int, int, int, int, int ) ) o"),
        ("var t = ( 1.5, 2, 3, 4, 5, 6, 7, 8.7 );", "( ( int, int, int, int, int, int, int, int ) ) t"),
        ("( int, int, int, int, int, int, int, Func<int, int> ) t = ( 1, 2, 3, 4, 5, 6, 7, x => x + 1 );", "t.Item8( 2 )"),
        ("( int, int, int, int, int, int, int, int )[] l = { ( 1, 2, 3, 4, 5, 6, 7, 8 ) };", "l[0].Item8"),
        ("( int, int, int, int, int, int, int, int )[] l = { ( 1, 2, 3, 4, 5, 6, 7, 8 ) }; l[0].Item8 = 9;", "l[0]"),
        ("", "new List<( int, int, int, int, int, int, int, string )> { ( 1, 2, 3, 4, 5, 6, 7, \"a\" ) }"),
        ("", "new[] { ( 1, 2, 3, 4, 5, 6, 7, 8, 9 ) }.Select( t => t.Item9 )"),
        ("", "default( ( int, int, int, int, int, int, int, string ) )"),
        ("Func<( int, int, int, int, int, int, int, int )> f = () => { return ( 1, 2, 3, 4, 5, 6, 7, 8 ); };", "f().Item8"),
        ("Func<( int, int, int, int, int, int, int, int ), int> f = p => p.Item1 + p.Item8;", "f( ( 1, 2, 3, 4, 5, 6, 7, 8 ) )"),
        ("", "( 1, 2, 3, 4, 5, 6, 7, 8 ) == ( 1, 2, 3, 4, 5, 6, 7, 8 )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "t == ( 1, 2, 3, 4, 5, 6, 7, 8, 9L )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "t != ( 1, 2, 3, 4, 5, 6, 7, 8, 0 )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 ); var u = t; u.Item16 = 0;", "( t == t, t == u, t.Equals( t ), t.Equals( u ) )"),
        ("var d = new Dictionary<( int, int, int, int, int, int, int, int ), string> { [( 1, 2, 3, 4, 5, 6, 7, 8 )] = \"a\" };", "d[( 1, 2, 3, 4, 5, 6, 7, 8 )]"),
        ("var n = 0;", "( n++, n++, n++, n++, n++, n++, n++, n++, n++ )"),
        ("var ( a, b, c, d, e, f, g, h ) = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "a + h * 10"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 ); var ( a, _, _, _, _, _, _, h, i ) = t;", "( a, h, i )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 ); var ( a, _, _, _, _, _, _, h, _, _, _, _, _, n, o, p ) = t;", "( a, h, n, o, p )"),
        ("int a = 1, b = 2, c = 3, d = 4, e = 5, f = 6, g = 7, h = 8; ( a, b, c, d, e, f, g, h ) = ( h, g, f, e, d, c, b, a );", "( a, b, c, d, e, f, g, h )"),
        ("int a = 0, h = 0; var t = ( a, _, _, _, _, _, _, h ) = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "t"),
        ("var s = 0; foreach ( var ( a, _, _, _, _, _, _, h ) in new[] { ( 1, 2, 3, 4, 5, 6, 7, 8 ) } ) s += a + h;", "s"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, ( 8, 9 ) ); var ( a, _, _, _, _, _, _, ( x, y ) ) = t;", "a + x * y"),
        ("var ( a, _, _, _, _, _, _, h, i ) = Tuple.Create( 1, 2, 3, 4, 5, 6, 7, 8 ).ToValueTuple() is var q ? ( q.Item1, 0, 0, 0, 0, 0, 0, q.Item8, 3 ) : ( 0, 0, 0, 0, 0, 0, 0, 0, 0 );", "a + h + i"),
        ("var ( a, _, _, _, _, _, _, h ) = Tuple.Create( 1, 2, 3, 4, 5, 6, 7, 8 );", "a + h"),
        ("var r = new Tuple<int, int, int, int, int, int, int, Tuple<int, int>>( 1, 2, 3, 4, 5, 6, 7, Tuple.Create( 8, 9 ) ); var ( a, _, _, _, _, _, _, h, i ) = r;", "( a, h, i )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "t is ( 1, _, _, _, _, _, _, var h ) ? h : 0"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "t is ( 1, 2, 3, 4, 5, 6, 7, 8, > 9 )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "t is { Item9: 9, Item8: > 7 }"),
        ("object o = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "o is ( _, _, _, _, _, _, _, var h, 9 ) ? h : 0"),
        ("object o = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "o is ( _, _, _, _, _, _, _, _ )"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "t switch { ( 1, _, _, _, _, _, _, 7 ) => \"seven\", ( _, _, _, _, _, _, _, 8 ) => \"eight\", _ => \"none\" }"),
        ("( int, int, int, int, int, int, int, int )? t = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "t is ( _, _, _, _, _, _, _, var h ) ? h : 0"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "t is var ( a, b, c, d, e, f, g, h ) ? a + h : 0"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" );", "t is ( a: 1, _, _, _, _, _, _, h: 8, i: var i ) ? i : \"\""),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8 );", "t.a + t.h"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" ); t.h = 5; t.i += \"x\"; t.h++;", "t"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" ); var u = t;", "u.i + u.Item9 + u.h"),
        ("( int a, int, int, int, int, int, int, int h, string name ) t = ( 1, 2, 3, 4, 5, 6, 7, 8, \"n\" );", "t.name + t.h + t.Item7"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" );", "new[] { t }.Select( r => r.i ).First()"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" );", "new[] { t }.ToList().Where( r => r.h == 8 ).First().i"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" );", "new[] { t }.ToDictionary( r => r.h, r => r )[8].i"),
        ("var t = ( 1, 2, 3, 4, 5, 6, 7, p: ( x: 8, y: 9 ), q: ( z: 10, 11 ) );", "t.p.y + t.q.z + t.Item8.x"),
        ("var l = new List<( int a, int b, int c, int d, int e, int f, int g, int h, ( int x, int y ) p )> { ( 1, 2, 3, 4, 5, 6, 7, 8, ( 9, 10 ) ) }; var s = 0; foreach ( var r in l ) s += r.h * r.p.y;", "s"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" );", "t is { h: 8, i: \"i\" }"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" );", "nameof( t.i )"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" ); var ( a, b, c, d, e, f, g, h, i ) = t;", "( a, b, c, d, e, f, g, h, i ).i"),
        ("var t = ( a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7, h: 8, i: \"i\" ); var f = ( ( int a, int b, int c, int d, int e, int f, int g, int h, string i ) p ) => p.i + p.h;", "f( t )"),
        ("var h = new LongTupleHost();", "h.Row.id + h.Row.name + h.Row.last.y"),
        ("var h = new LongTupleHost();", "h.Rows.First().last.x + h.Rows.First().name"),
        ("var h = new LongTupleHost();", "h.Get().p.a + h.Get().p.i + h.Get().other"),
        ("var h = new LongTupleHost();", "h.Row is ( id: 1, _, _, _, _, _, _, name: var n, last: ( x: 5, _ ) ) ? n : \"\""),
    ];
}

public class TupleHost
{
    public delegate string Joined( (int id, string name) row );

    public (int id, string name) Best { get; set; } = (7, "best");
    public Dictionary<string, (int, (int deep, int other))> Nested { get; } = new() { ["a"] = (1, (2, 3)) };

    public static (int id, string name) Pair() => (1, "pair");
    public static bool Try( out (int id, string name) row ) { row = (3, "tried"); return true; }

    public IEnumerable<(int id, string name)> All() => [(1, "a"), (2, "b")];
    public int Pick( Func<(int id, string name), int> pick ) => pick( Best );
    public string With( Joined join ) => join( Best );
}

public class LongTupleHost
{
    public (int id, int, int, int, int, int, int, string name, (int x, int y) last) Row { get; set; } = (1, 2, 3, 4, 5, 6, 7, "eight", (5, 6));

    public IEnumerable<(int id, int, int, int, int, int, int, string name, (int x, int y) last)> Rows => [Row];

    public ((int a, int b, int c, int d, int e, int f, int g, int h, string i) p, int other) Get() => ((1, 2, 3, 4, 5, 6, 7, 8, "i"), 9);
}

public class TupleBox<T>( T value )
{
    public T Value => value;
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
