namespace Hyperbee.XS.Extensions.Tests;

// A constant calculation goes to a smaller type when its result fits

public static class CSharpConstantCases
{
    public static readonly (string Setup, string Result)[] Constants =
    [
        ("byte b = 1 + 2;", "b"),
        ("byte b = 1 + 2 * 3 - 4;", "b"),
        ("sbyte b = -( 1 + 2 );", "b"),
        ("short s = 1000 * 3;", "s"),
        ("ushort s = 1 << 4;", "s"),
        ("uint u = 1 + 2;", "u"),
        ("ulong u = 1 + 2;", "u"),
        ("ulong u = 1L + 2L;", "u"),
        ("const int k = 5; byte b = k + 1;", "b"),
        ("byte? b = 1 + 2;", "b"),
        ("byte b = 0; b = 1 + 2;", "b"),
        ("var c = 2; byte b = c switch { 1 => 1, 2 => 7, _ => 3 };", "b"),
        ("byte F() => 1 + 2;", "F()"),
        ("byte F() { return 1 + 2; }", "F()"),
        ("Func<byte> f = () => 1 + 2;", "f()"),
        ("byte[] a = { 1 + 2, 3 };", "a[0]"),
        ("List<byte> l = [ 1 + 2, 3 ];", "l[0]"),
        ("( byte, short ) t = ( 1 + 2, 3 * 4 );", "t"),
        ("byte F( byte x ) => x;", "F( 1 + 2 )"),
        ("", "new List<byte> { 1 + 2 }[0]"),
        ("var l = new List<byte>(); l.Add( 1 + 2 );", "l[0]"),
        // The type of these stays
        ("byte? n = null;", "( n ?? 3 + 4 ).ToString()"),
        ("byte b = 5; b += 1 + 2;", "b"),
        ("var c = true; byte b = 5;", "( c ? b : 1 + 2 ).ToString()"),
        ("string F( byte x ) => \"b\"; string G( long x ) => \"l\";", "F( 1 + 2 ) + G( 1 + 2 )"),
        ("ulong u = 5;", "u + 3"),
        ("var x = 1 + 2;", "x"),
        ("long l = 1 + 2;", "l"),
        ("double d = 1 + 2;", "d"),
        ("", "Math.Abs( 1 - 2 )"),
        ("", "Convert.ToString( 1 + 2 )"),
    ];
}
