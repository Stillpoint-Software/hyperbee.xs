namespace Hyperbee.XS.Extensions.Tests;

// Functions declared inside a script.

public static class CSharpFunctionCases
{
    // Functions directly in a case, and parameters that a function gives back

    public static readonly (string Setup, string Result)[] Places =
    [
        ("var r = 0; switch ( 1 ) { case 1: r = F( 41 ); int F( int x ) => x + 1; break; default: r = 9; break; }", "r"),
        ("var r = 0; switch ( 2 ) { case 1: int F() => 1; r = F(); break; case 2: int G() => H() * 2; int H() => 21; r = G(); break; default: break; }", "r"),
        ("var r = 0; switch ( 3 ) { case 1: r = 1; break; default: var k = 40; int F( int x ) { return x + k; } r = F( 2 ); break; }", "r"),
        ("object o = 41; var r = 0; switch ( o ) { case int n when n > 1: int F( int x ) => x + n; r = F( 1 ); break; default: break; }", "r"),
        ("int Pick( int x ) { switch ( x ) { case 1: return F(); int F() => 42; default: return 0; } }", "Pick( 1 ) + Pick( 2 )"),
        ("void Set( ref int x ) { x = 42; } var a = 1; Set( ref a );", "a"),
        ("void Set( ref int x ) => x++; var a = 1; Set( ref a ); Set( ref a );", "a"),
        ("int Get( out int x ) { x = 40; return 2; } var r = Get( out var y );", "r + y"),
        ("bool Try( string s, out int n ) { n = s.Length; return n > 2; }", "Try( \"abc\", out var n ) ? n : -1"),
        ("bool Try( string s, out int n ) { n = 0; if ( s == \"\" ) return false; n = s.Length; return true; }", "Try( \"\", out int n ) ? n : n - 1"),
        ("int Get( out int x ) { x = 5; return 2; }", "Get( out _ )"),
        ("int F( in int x ) => x * 2; var a = 21;", "F( a ) + F( in a ) + F( 5 )"),
        ("long F( in long x ) => x * 2;", "F( 5 )"),
        ("void Swap( ref int a, ref int b ) { var t = a; a = b; b = t; } var x = 1; var y = 2; Swap( ref x, ref y );", "x * 10 + y"),
        ("void Swap( ref int a, ref int b ) => ( a, b ) = ( b, a ); var x = new[] { 1, 2 }; Swap( ref x[0], ref x[1] );", "x"),
        ("void Add( ref string s, string t ) => s += t; var s = \"a\"; Add( ref s, \"b\" );", "s"),
        ("void Inc( ref int x ) { x++; } void Twice( ref int x ) { Inc( ref x ); Inc( ref x ); } var a = 40; Twice( ref a );", "a"),
        ("void Down( ref int n, ref int s ) { if ( n == 0 ) return; s += n; n--; Down( ref n, ref s ); } var n = 4; var s = 0; Down( ref n, ref s );", "s"),
        ("var h = new Holder(); void Set( ref int x ) => x = 5; int n = 1; Set( ref n ); h.Number = n;", "h.Number"),
        ("void Set( ref int? x ) { x ??= 5; } int? a = null; Set( ref a );", "a"),
        ("void Set( ref ( int id, int n ) t ) { t.id = 40; t.Item2 = 2; } var t = ( id: 1, n: 1 ); Set( ref t );", "t.id + t.n"),
        ("( int id, int n ) Get( ref int x ) => ( x, x++ ); var a = 1;", "Get( ref a ).n + a"),
        ("void Get( out ( int id, int n ) t ) => t = ( 1, 2 ); Get( out var t );", "t.n"),
        ("var f = ( ref int x ) => { x += 2; }; var a = 40; f( ref a );", "a"),
        ("var f = ( ref int x, int y ) => x += y; var a = 40;", "f( ref a, 2 ) + a"),
        ("var f = ( out int x ) => { x = 7; return true; };", "f( out var n ) ? n : 0"),
        ("var f = ( in int x ) => x + 1; var a = 41;", "f( a ) + f( in a ) + f( 1 )"),
        ("Changer c = ( ref int x ) => x *= 2; var a = 21; c( ref a );", "a"),
        ("Changer c = Twice; void Twice( ref int x ) => x *= 2; var a = 21; c( ref a );", "a"),
        ("Filler c = ( out int x ) => x = 42; c( out var a );", "a"),
        ("Filler c = Fill; void Fill( out int x ) { x = 42; } c( out var a );", "a"),
        ("Reader c = ( in int x ) => x + 1;", "c( 41 )"),
        ("Reader c = Read; int Read( in int x ) => x + 1;", "c( 41 )"),
    ];

    public static readonly (string Setup, string Result)[] Functions =
    [
        ("int F( int x ) { return x + 1; }", "F( 41 )"),
        ("int F( int x ) => x + 1;", "F( 41 )"),
        ("int F() => 42;", "F()"),
        ("var x = 1; void F( int n ) { x += n; } F( 2 ); F( 3 );", "x"),
        ("var x = 1; void F() => x++; F(); F();", "x"),
        ("var r = F( 41 ); int F( int x ) => x + 1;", "r"),
        ("int Fact( int n ) => n < 2 ? 1 : n * Fact( n - 1 );", "Fact( 5 )"),
        ("bool Even( int n ) => n == 0 || Odd( n - 1 ); bool Odd( int n ) => n != 0 && Even( n - 1 );", "Even( 10 ) && Odd( 7 )"),
        ("long F( int x ) { if ( x > 0 ) return x; return -1; }", "F( 5 ) + F( -5 )"),
        ("double F( int x ) { if ( x > 0 ) return 1; else return 2.5; }", "F( 0 )"),
        ("object F( bool b ) { if ( b ) return 1; return \"a\"; }", "F( false )"),
        ("int? F( bool b ) { if ( b ) return null; return 5; }", "F( true ) == null && F( false ) == 5"),
        ("byte F() => 5;", "F()"),
        ("byte F() { return 5; }", "F()"),
        ("int[] F() => [1, 2];", "F()"),
        ("int[] F( bool b ) { if ( b ) return []; return [1]; }", "F( true ).Length + F( false ).Length"),
        ("( int id, string name ) F() => ( 1, \"a\" );", "F().name"),
        ("( int id, int n ) F() { return ( 40, 2 ); } var ( a, b ) = F();", "a + b"),
        ("Func<int, int> F( int k ) => v => v + k;", "F( 40 )( 2 )"),
        ("int F( int x ) { int G( int y ) => y * 2; return G( x ) + 1; }", "F( 20 )"),
        ("int F( int x ) { switch ( x ) { case 1: return 10; default: return 20; } }", "F( 1 ) + F( 2 )"),
        ("int F( int x ) { while ( true ) { x++; if ( x > 9 ) return x; } }", "F( 1 )"),
        ("int F( int x ) { try { return 10 / x; } catch ( DivideByZeroException ) { return -1; } }", "F( 0 ) + F( 5 )"),
        ("int F( int x ) { throw new InvalidOperationException(); }", "F( 1 )"),
        ("int F( int x ) => throw new InvalidOperationException();", "F( 1 )"),
        ("int F( int x ) => x > 0 ? x : throw new InvalidOperationException();", "F( 0 )"),
        ("var l = new List<int> { 1, 2, 3 }; bool Big( int x ) => x > 1;", "l.Where( Big ).Count()"),
        ("var l = new List<int> { 1, 2, 3 }; bool Big( int x ) => x > 1;", "l.FindAll( Big ).Count"),
        ("int F( int x ) => x + 1; Func<int, int> g = F;", "g( 41 )"),
        ("int F( int x ) => x + 1; var l = new List<int> { 1, 2 };", "l.Select( F ).Sum()"),
        ("int F( int x ) => x + 1;", "nameof( F )"),
        ("void F( Action a ) => a(); var x = 0; void G() { x = 5; } F( G );", "x"),
        ("var s = 0; { int F() => 1; s += F(); } { int F() => 2; s += F(); }", "s"),
        ("var s = 0; if ( s == 0 ) { s = F( 2 ); int F( int x ) { return x * 3; } }", "s"),
        ("int F( int a, int b ) { return a - b; }", "F( 5, 3 )"),
        ("List<int> F( int n ) { var l = new List<int>(); for ( var i = 0; i < n; i++ ) l.Add( i ); return l; }", "F( 3 )"),
        ("Dictionary<string, int> F() => new Dictionary<string, int> { [\"a\"] = 1 };", "F()[\"a\"]"),
        ("int[][] F() => new[] { new[] { 1 } };", "F()[0][0]"),
        ("int F( object o ) => o is string s ? s.Length : 0;", "F( \"abc\" )"),
        ("int F( string s ) { return int.TryParse( s, out var n ) ? n : -1; }", "F( \"7\" ) + F( \"x\" )"),
        ("int F( long x ) => (int) x;", "F( 5 )"),
    ];
}

public delegate void Changer( ref int x );
public delegate void Filler( out int x );
public delegate int Reader( in int x );
