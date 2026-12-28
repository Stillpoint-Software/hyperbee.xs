namespace Hyperbee.XS.Extensions.Tests;

// checked and unchecked

public static class CSharpCheckedCases
{
    private static (string, string) Try( string setup, string value ) =>
        ($"object r = null; {setup} try {{ r = {value}; }} catch ( OverflowException ) {{ r = \"overflow\"; }}", "r");

    private static (string, string) Do( string setup, string statements, string value ) =>
        ($"object r = null; {setup} try {{ {statements} r = {value}; }} catch ( OverflowException ) {{ r = \"overflow\" + {value}; }}", "r");

    public static readonly (string Setup, string Result)[] Checked =
    [
        Try( "var a = int.MaxValue;", "checked( a + 1 )" ),
        Try( "var a = int.MaxValue;", "unchecked( a + 1 )" ),
        Try( "var a = int.MaxValue;", "a + 1" ),
        Try( "var a = int.MaxValue;", "checked( a - 1 )" ),
        Try( "var a = int.MinValue;", "checked( a - 1 )" ),
        Try( "var a = int.MaxValue;", "checked( a * 2 )" ),
        Try( "var a = int.MaxValue;", "checked( 1 + unchecked( a * 2 ) )" ),
        Try( "var a = int.MaxValue;", "checked( unchecked( a + 1 ) - 1 )" ),
        Try( "var a = int.MinValue;", "checked( -a )" ),
        Try( "var a = int.MinValue;", "-a" ),
        Try( "var a = long.MaxValue;", "checked( a + 1 )" ),
        Try( "var a = long.MinValue;", "checked( -a )" ),
        Try( "uint a = 0;", "checked( a - 1 )" ),
        Try( "ulong a = ulong.MaxValue;", "checked( a * 2 )" ),
        Try( "byte a = 255;", "checked( a + 1 )" ),
        Try( "byte a = 255;", "checked( (byte) ( a + 1 ) )" ),
        Try( "byte a = 255;", "(byte) ( a + 1 )" ),
        Try( "var a = 300;", "checked( (byte) a )" ),
        Try( "var a = -1;", "checked( (uint) a )" ),
        Try( "var a = -1;", "checked( (char) a )" ),
        Try( "var a = 1e20;", "checked( (int) a )" ),
        Try( "var a = 5.9;", "checked( (int) a )" ),
        Try( "float a = 300;", "checked( (byte) a )" ),
        Try( "var a = -1L;", "checked( (ulong) a )" ),
        Try( "var a = 5;", "checked( (long) a )" ),
        Try( "int? a = int.MaxValue;", "checked( a + 1 )" ),
        Try( "int? a = null;", "checked( a + 1 )" ),
        Try( "int? a = 300;", "checked( (byte?) a )" ),
        Try( "var a = 1e308;", "checked( a * 10 )" ),
        Try( "var a = 300;", "checked( (CheckedSmall) a )" ),
        Try( "var a = CheckedSmall.Last;", "checked( a + 1 )" ),
        Try( "var a = CheckedSmall.First;", "checked( a + 1 )" ),
        Try( "var a = Int128.MaxValue;", "checked( a + 1 )" ),
        Try( "var a = Int128.MaxValue;", "unchecked( a + 1 ) == Int128.MinValue" ),
        Try( "var a = Int128.MinValue;", "checked( -a )" ),
        Try( "Int128 a = 300;", "checked( (byte) a )" ),
        Try( "Int128 a = 300;", "(byte) a" ),
        Try( "Int128 a = 300; Int128 b = 5;", "checked( a * b )" ),
        Try( "var a = int.MaxValue; Func<int, int> f = checked( x => x + 1 );", "f( a )" ),
        Try( "var a = int.MaxValue; Func<int, int> f = x => x + 1;", "checked( f( a ) )" ),
        Try( "var a = int.MaxValue;", "checked( new[] { a }.Select( x => x + 1 ).First() )" ),
        Try( "var a = int.MaxValue;", "checked( new[] { a }.Select( x => unchecked( x + 1 ) ).First() )" ),
        Try( "var a = int.MaxValue;", "checked( a + 1 == 5 ? 1 : 2 )" ),
        Try( "var a = int.MaxValue;", "checked( $\"{a + 1}\" )" ),
        Try( "var a = 5;", "checked( a + 1 ).ToString()" ),
        Try( "var a = 5;", "checked( a + 1 ) * 2 + unchecked( a )" ),
        Do( "var a = int.MaxValue;", "checked { a++; }", "a" ),
        Do( "var a = int.MaxValue;", "checked { ++a; }", "a" ),
        Do( "var a = int.MinValue;", "checked { a--; }", "a" ),
        Do( "var a = 5;", "checked { a++; ++a; a--; }", "a" ),
        Do( "var a = 5; var b = 0;", "checked { b = a++; b += ++a; }", "a * 100 + b" ),
        Do( "var a = int.MaxValue;", "checked { a += 1; }", "a" ),
        Do( "var a = int.MaxValue;", "checked { a *= 2; }", "a" ),
        Do( "var a = int.MinValue;", "checked { a -= 1; }", "a" ),
        Do( "var a = 7;", "checked { a /= 2; a %= 2; a <<= 3; a |= 1; }", "a" ),
        Do( "byte a = 255;", "checked { a++; }", "a" ),
        Do( "byte a = 255;", "checked { a += 1; }", "a" ),
        Do( "byte a = 255;", "a += 1;", "a" ),
        Do( "var a = new[] { int.MaxValue }; var i = 0;", "checked { a[i++] += 1; }", "a[0] + i" ),
        Do( "var a = new[] { 1, 2 }; var i = 0;", "checked { a[i++]++; }", "a[0] + i" ),
        Do( "var a = Int128.MaxValue;", "checked { a++; }", "a.ToString()" ),
        Do( "var a = Int128.MaxValue;", "checked { a += 1; }", "a.ToString()" ),
        Do( "var a = \"x\";", "checked { a += 1; }", "a" ),
        Do( "var a = 1.5;", "checked { a += 1; a++; }", "a" ),
        Do( "var a = 1.5m;", "checked { a += 1; a++; }", "a" ),
        Do( "var a = int.MaxValue;", "checked { unchecked { a++; } }", "a" ),
        Do( "var a = int.MaxValue;", "checked { if ( a > 0 ) { while ( a > 0 ) { a += 1; } } }", "a" ),
        Do( "var a = int.MaxValue;", "checked { int Next( int x ) => x + 1; a = Next( a ); }", "a" ),
        Do( "var a = 0;", "checked { for ( var i = 0; i < 5; i++ ) a += i; } a += 1;", "a" ),
        ("int? a = null; checked { a++; a += 5; }", "a"),
        ("", "checked( 1 + 2 )"),
        ("", "unchecked( int.MaxValue + 1 )"),
        ("", "unchecked( (byte) 300 )"),
        Do( "int? a = int.MaxValue;", "checked { a++; }", "a" ),
        Do( "var a = new CheckedHost(); a.Point.Number = int.MaxValue; a.Point.Big = 4;", "a.Point.Big++; ++a.Point.Big; a.Point.Maybe++; checked { a.Point.Big--; a.Point.Number++; }", "a.Point.Big + \" \" + a.Point.Number + a.Point.Maybe" ),
        ("const int k = checked( 5 * 2 );", "k"),
    ];
}

public struct CheckedPoint { public int Number; public int? Maybe; public Int128 Big; }

public class CheckedHost { public CheckedPoint Point; }

public enum CheckedSmall : byte { First = 0, Last = 255 }
