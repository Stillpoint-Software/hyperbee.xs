namespace Hyperbee.XS.Extensions.Tests;

// Spans as C# has them. .NET's interpreter can't hold one, so these run with the compilers.

public static class CSharpSpanCases
{
    private const string Numbers = "var a = new[] { 1, 2, 3 }; var s = a.AsSpan(); ";

    public static readonly (string Setup, string Result)[] Items =
    [
        (Numbers, "s[0]"),
        (Numbers, "s[1] + s[2]"),
        (Numbers, "s[^1]"),
        (Numbers, "s[s.Length - 1]"),
        (Numbers + "byte i = 1;", "s[i]"),
        (Numbers + "s[0] = 5;", "a[0]"),
        (Numbers + "s[^1] = 5;", "a[2]"),
        (Numbers + "var x = s[1] = 7;", "x + a[1]"),
        (Numbers + "s[0]++; ++s[1]; s[2]--;", "a"),
        (Numbers + "var x = s[0]++;", "x * 10 + a[0]"),
        (Numbers + "var x = ++s[^1];", "x * 10 + a[2]"),
        (Numbers + "s[0] += 4; s[1] *= 3; s[^1] <<= 2;", "a"),
        (Numbers + "var i = 0; s[i++] += 4; s[i++] = 9;", "a[0] * 100 + a[1] * 10 + i"),
        (Numbers + "s[1..][0] = 8;", "a[1]"),
        (Numbers + "s[1..][^1]++;", "a[2]"),
        (Numbers + "( s[0], s[2] ) = ( s[2], s[0] );", "a"),
        (Numbers, "s[5]"),
        (Numbers + "s[5] = 1;", "a[0]"),
        (Numbers, "a.AsSpan( 1 )[0]"),
        ("var s = \"abc\".AsSpan();", "s[1]"),
        ("var s = \"abc\".AsSpan();", "s[^1]"),
        ("var s = \"abc\".AsSpan();", "s[0] == 'a' && s[1] > 'a'"),
        ("var s = \"abc\".AsSpan();", "\"x\" + s[0] + s[2]"),
        ("var b = new byte[] { 250 }; var s = b.AsSpan(); s[0] += 10;", "b[0]"),
        ("var b = new byte[] { 250 }; var s = b.AsSpan(); s[0]++;", "b[0]"),
        ("var t = new string[] { null, \"b\" }; var s = t.AsSpan(); s[0] ??= \"q\"; s[1] ??= \"z\";", "t"),
        ("var t = new object[1]; var s = t.AsSpan(); s[0] = 5;", "t[0]"),
        ("var t = new long[1]; var s = t.AsSpan(); s[0] = 5;", "t[0]"),
        ("var t = new[] { ( id: 1, name: \"a\" ) }; var s = t.AsSpan();", "s[0].name + s[0].id"),
        ("var t = new[] { ( id: 1, name: \"a\" ) }; var s = t.AsSpan(); s[0].id = 5;", "t[0].id"),
        ("var t = new NestPoint[2]; var s = t.AsSpan(); s[1].X = 5; s[1].Y += 2; s[^1].X++;", "t[1].X * 10 + t[1].Y"),
        ("var t = new SpanStep[2]; var s = t.AsSpan(); s[1].Move(); s[1].Move();", "t[1].At"),
        ("var t = new SpanStep[2]; var s = t.AsSpan(); var x = s[1].Next() + s[^1].Next();", "x * 10 + t[1].At"),
        ("var t = new SpanStep[2]; SpanStep[] Get() => t; Get()[^1].Move(); Get().AsSpan()[1..][^1].Move();", "t[1].At"),
        ("var t = new SpanPair[2]; var s = t.AsSpan(); s[1].First.Move(); s[^1].First.Move(); s[1].Second.Move();", "t[1].First.At * 10 + t[1].Second.At"),
        ("var t = new[] { new[] { 1, 2 }, new[] { 3 } }; var s = t.AsSpan();", "s[0][1] + s[1][^1]"),
        ("Span<int> s = [4, 5];", "s[0] * s[1]"),
        ("Span<int> s = new int[2]; s[1] = 4;", "s[0] + s[1]"),
        ("int F( int[] a ) { var s = a.AsSpan(); return s[1]; }", "F( new[] { 1, 2 } )"),
        ("Func<int[], int> f = a => { var s = a.AsSpan(); return s[^1]; };", "f( new[] { 1, 2 } )"),
        ("var a = new[] { 1, 2 }; void Add( ref int x ) { x += 5; } var s = a.AsSpan(); Add( ref s[1] );", "a[1]"),
        ("var a = new[] { 1, 2 }; var s = a.AsSpan(); int.TryParse( \"42\", out s[0] );", "a[0]"),
        ("var s = \"a=1\".AsSpan(); var at = s.IndexOf( '=' );", "int.Parse( s[( at + 1 )..] ) + s[..at].ToString()"),
    ];

    public static readonly (string Setup, string Result)[] Loops =
    [
        (Numbers + "var t = 0; foreach ( var x in s ) { t += x; }", "t"),
        (Numbers + "var t = 0; foreach ( var x in s[1..] ) t += x;", "t"),
        (Numbers + "var t = 0L; foreach ( long x in s ) { t += x; }", "t"),
        (Numbers + "var t = 0; foreach ( var x in s ) { if ( x == 2 ) continue; t += x; }", "t"),
        (Numbers + "var t = 0; foreach ( var x in s ) { if ( x == 3 ) break; t += x; }", "t"),
        (Numbers + "var t = 0; foreach ( var x in s ) { foreach ( var y in s ) { if ( y > x ) break; t += x * y; } }", "t"),
        (Numbers + "var t = 0; foreach ( var x in s[3..] ) { t++; }", "t"),
        (Numbers + "var t = 0; for ( var i = 0; i < s.Length; i++ ) { t += s[i]; }", "t"),
        (Numbers + "var i = 0; while ( i < s.Length ) { s[i] = s[i] * 2; i++; }", "a"),
        (Numbers + "var t = 0; foreach ( var x in s ) { s[2] = 10; t += x; }", "t"),
        (Numbers + "var t = 0; foreach ( var x in s ) { s = s[..0]; t += x; }", "t"),
        (Numbers + "var l = new List<Func<int>>(); foreach ( var x in s ) { l.Add( () => x ); }", "l[0]() * 100 + l[1]() * 10 + l[2]()"),
        ("var t = \"\"; foreach ( var c in \"abc\".AsSpan() ) { t = c + t; }", "t"),
        ("var t = \"\"; foreach ( var c in \"a b c\".AsSpan() ) { t += char.ToUpper( c ); }", "t"),
        ("var t = 0; var p = new[] { ( a: 1, b: 2 ), ( a: 3, b: 4 ) }; foreach ( var ( x, y ) in p.AsSpan() ) { t += x * y; }", "t"),
        ("var t = 0; var p = new[] { ( a: 1, b: 2 ), ( a: 3, b: 4 ) }; foreach ( var x in p.AsSpan() ) { t += x.a * x.b; }", "t"),
        ("var t = 0; ReadOnlySpan<int> s = [1, 2]; foreach ( var x in s ) { t += x; }", "t"),
        ("int F( int[] a ) { foreach ( var x in a.AsSpan() ) { if ( x > 1 ) return x; } return 0; }", "F( new[] { 1, 2, 3 } )"),
        ("var t = 0; foreach ( var x in new List<int> { 1, 2 }.ToArray().AsSpan() ) { t += x; }", "t"),
        ("var t = \"\"; foreach ( string x in new object[] { \"a\", \"b\" }.AsSpan() ) { t += x; }", "t"),
        ("var t = \"\"; foreach ( string x in new object[] { \"a\", 1 }.AsSpan() ) { t += x; }", "t"),
        ("var n = 0; int[] Next() { n++; return new[] { 1, 2, 3 }; } foreach ( var x in Next().AsSpan() ) { }", "n"),
        ("var t = 0; try { foreach ( var x in new[] { 1, 0 }.AsSpan() ) { t += 4 / x; } } catch ( DivideByZeroException ) { t += 100; }", "t"),
    ];

    public static readonly (string Setup, string Result)[] Conversions =
    [
        ("Span<int> s = new[] { 1, 2 };", "s.Length"),
        ("ReadOnlySpan<int> s = new[] { 1, 2 };", "s[1]"),
        ("ReadOnlySpan<char> s = \"abc\";", "s[1]"),
        ("ReadOnlySpan<char> s = \"abc\"; s = \"de\";", "s.Length"),
        ("string t = null; ReadOnlySpan<char> s = t;", "s.Length"),
        ("int[] t = null; Span<int> s = t;", "s.Length"),
        (Numbers + "ReadOnlySpan<int> r = s;", "r[2]"),
        (Numbers + "ReadOnlySpan<int> r = s; r = a;", "r[2]"),
        (Numbers + "s = new[] { 9 };", "s[0]"),
        ("var c = true; ReadOnlySpan<char> s = c ? \"ab\" : \"c\";", "s.Length"),
        ("var c = false; ReadOnlySpan<char> s = c ? \"ab\".AsSpan() : \"c\";", "s.Length"),
        ("", "int.Parse( \"12\".AsSpan() )"),
        ("", "SpanHost.Sum( new[] { 1, 2, 3 } )"),
        (Numbers, "SpanHost.Sum( s )"),
        (Numbers, "SpanHost.Sum( s[1..] )"),
        ("", "SpanHost.Length( \"abc\" )"),
        ("", "SpanHost.Kind( \"abc\" )"),
        ("", "SpanHost.Kind( \"abc\".AsSpan() )"),
        ("", "SpanHost.Kind( new[] { 1 } )"),
        (Numbers, "SpanHost.Kind( s )"),
        ("", "SpanHost.Which( new[] { 1 } )"),
        (Numbers, "SpanHost.Which( s )"),
        ("", "SpanHost.Fill( new[] { 1, 2 } )"),
        ("", "SpanHost.Count( new[] { 1, 2 } )"),
        (Numbers, "SpanHost.Count( s )"),
        ("", "SpanHost.Count<char>( \"abc\" )"),
        ("", "SpanHost.Join( \"abc\", new[] { 1, 2 }, 5 )"),
        ("", "new SpanHost( \"abc\" ).Size"),
        ("", "\"abc\".AsSpan().SequenceEqual( \"abc\" )"),
        ("", "\"abc\".AsSpan().StartsWith( \"ab\" )"),
        ("", "\"abc\".AsSpan().IndexOf( \"c\" )"),
        ("", "\"abc\".AsSpan().Equals( \"ABC\", StringComparison.OrdinalIgnoreCase )"),
        (Numbers, "s.SequenceEqual( a )"),
        (Numbers, "s.IndexOf( 2 ) + a.AsSpan().LastIndexOf( 3 )"),
        ("var s = \"abc\".AsSpan();", "$\"x{s}y{s[1..]}\""),
        ("var s = \"abc\".AsSpan();", "$\"{s,5}|{s,-5}|\""),
        ("var s = \"abc\".AsSpan();", "s is ReadOnlySpan<char> t ? t.Length : 0"),
        ("", "( (ReadOnlySpan<char>) \"abc\" ).Length"),
        ("", "( (Span<int>) new[] { 1, 2 } )[1]"),
        (Numbers, "( (ReadOnlySpan<int>) s )[1]"),
        ("Memory<int> m = new[] { 1, 2 }; m.Span[1]++;", "m.Span[1]"),
        ("", "string.Concat( \"ab\", \"cd\" )"),
        ("", "string.Concat( \"ab\".AsSpan(), \"cd\" )"),
    ];

    public static readonly (string Setup, string Result)[] Patterns =
    [
        (Numbers, "s is [1, 2, 3]"),
        (Numbers, "s is [1, .., 3]"),
        (Numbers, "s is [var x, ..] ? x : 0"),
        (Numbers, "s is [_, .. var rest] ? rest.Length : 0"),
        (Numbers, "s is []"),
        (Numbers, "s is { Length: 3 }"),
        (Numbers, "s is [> 0, < 3, _]"),
        (Numbers, "s switch { [] => \"none\", [var x] => \"one\", [var x, .., var y] => $\"{x} to {y}\" }"),
        ("var s = \"abc\".AsSpan();", "s is ['a', ..]"),
        ("var s = \"abc\".AsSpan();", "s is [.., 'c' or 'd']"),
        ("var s = \"abc\".AsSpan();", "s is ['a', .. var rest] ? rest.ToString() : \"\""),
    ];
}

public struct SpanStep
{
    public int At { get; private set; }

    public void Move() => At++;
    public int Next() => ++At;
}

public struct SpanPair
{
    public SpanStep First;
    public SpanStep Second;
}

public class SpanHost( ReadOnlySpan<char> text )
{
    public int Size { get; } = text.Length;

    public static int Sum( ReadOnlySpan<int> values )
    {
        var sum = 0;

        foreach ( var value in values )
            sum += value;

        return sum;
    }

    public static int Length( ReadOnlySpan<char> text ) => text.Length;

    public static string Kind( string text ) => "string";
    public static string Kind( ReadOnlySpan<char> text ) => "characters";
    public static string Kind( int[] values ) => "array";
    public static string Kind( ReadOnlySpan<int> values ) => "read-only";

    public static string Which( Span<int> values ) => "span";
    public static string Which( ReadOnlySpan<int> values ) => "read-only";

    public static int Fill( Span<int> values )
    {
        values.Fill( 4 );
        return values[^1];
    }

    public static int Count<T>( ReadOnlySpan<T> values ) => values.Length;

    public static string Join( ReadOnlySpan<char> text, Span<int> values, int last ) => $"{text.ToString()} {values.Length} {last}";
}
