namespace Hyperbee.XS.Extensions.Tests;

// Functions declared inside a script.

public static class CSharpFunctionCases
{
    // Functions directly in a case

    public static readonly (string Setup, string Result)[] Places =
    [
        ("var r = 0; switch ( 1 ) { case 1: r = F( 41 ); int F( int x ) => x + 1; break; default: r = 9; break; }", "r"),
        ("var r = 0; switch ( 2 ) { case 1: int F() => 1; r = F(); break; case 2: int G() => H() * 2; int H() => 21; r = G(); break; default: break; }", "r"),
        ("var r = 0; switch ( 3 ) { case 1: r = 1; break; default: var k = 40; int F( int x ) { return x + k; } r = F( 2 ); break; }", "r"),
        ("object o = 41; var r = 0; switch ( o ) { case int n when n > 1: int F( int x ) => x + n; r = F( 1 ); break; default: break; }", "r"),
        ("int Pick( int x ) { switch ( x ) { case 1: return F(); int F() => 42; default: return 0; } }", "Pick( 1 ) + Pick( 2 )"),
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
