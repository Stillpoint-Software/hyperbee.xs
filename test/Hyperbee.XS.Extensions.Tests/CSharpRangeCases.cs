namespace Hyperbee.XS.Extensions.Tests;

// a[^1], a[1..3], and Index and Range as values

public static class CSharpRangeCases
{
    public static readonly (string Setup, string Result)[] Ranges =
    [
        ("var a = new[] { 1, 2, 3, 4 };", "a[^1]"),
        ("var a = new[] { 1, 2, 3, 4 }; var n = 2;", "a[^n]"),
        ("var a = new[] { 1, 2, 3, 4 }; var n = 2;", "a[^( n + 1 )]"),
        ("var a = new[] { 1, 2, 3, 4 };", "a[^0]"),
        ("var a = new[] { 1, 2, 3, 4 };", "a[^5]"),
        ("var a = new List<int> { 1, 2, 3 };", "a[^2]"),
        ("var a = new List<int> { 1, 2, 3 };", "a[^4]"),
        ("var s = \"hello\";", "s[^1]"),
        ("", "\"hello\"[^2]"),
        ("var a = new[] { 1, 2, 3, 4 }; a[^1] = 9;", "a[3]"),
        ("var a = new[] { 1, 2, 3, 4 }; a[^1] += 5; a[^2]++;", "a[3] * 10 + a[2]"),
        ("var a = new[] { 1, 2, 3, 4 }; var b = a[^1]--;", "a[3] * 10 + b"),
        ("var a = new List<int> { 1, 2, 3 }; a[^1] = 9; a[^1] *= 2;", "a[2]"),
        ("var a = new[] { \"a\", null }; a[^1] ??= \"b\"; a[^2] += \"c\";", "a[0] + a[1]"),
        ("var a = new[] { ( 1, 2 ) }; a[^1].Item2 = 5;", "a[0].Item2"),
        ("var h = new RangeHost(); h.Numbers[^1] = 7;", "h.Numbers[2]"),
        ("var h = new RangeHost(); h.Make()[^1] = 7; h.Make()[^1] += 2; h.Make()[^1]++;", "h.Numbers[2] * 10 + h.Made"),
        ("var h = new RangeHost(); var x = h.Make()[^1];", "x * 10 + h.Made"),
        ("var h = new RangeHost(); h.Pairs[^1].Item1 = 7; h.Pairs[^1].Item2++;", "h.Pairs[0].Item1 * 10 + h.Pairs[0].Item2"),
        ("var h = new RangeHost(); int x; ( h.Numbers[^1], x ) = ( 8, 1 );", "h.Numbers[2] + x"),
        ("var a = new[] { 1, 2, 3 }; int.TryParse( \"9\", out a[^1] );", "a[2]"),
        ("int[] a = null;", "a?[^1]"),
        ("var a = new[] { 1, 2 };", "a?[^1]"),
        ("string s = null;", "s?[1..]"),
        ("var a = new[] { new[] { 1, 2 }, new[] { 3, 4 } };", "a[^1][^2]"),

        ("var a = new[] { 1, 2, 3, 4 };", "string.Join( \",\", a[1..3] )"),
        ("var a = new[] { 1, 2, 3, 4 };", "string.Join( \",\", a[1..] )"),
        ("var a = new[] { 1, 2, 3, 4 };", "string.Join( \",\", a[..2] )"),
        ("var a = new[] { 1, 2, 3, 4 };", "string.Join( \",\", a[..] )"),
        ("var a = new[] { 1, 2, 3, 4 };", "string.Join( \",\", a[^3..^1] )"),
        ("var a = new[] { 1, 2, 3, 4 };", "string.Join( \",\", a[ 1 .. ^1 ] )"),
        ("var a = new[] { 1, 2, 3, 4 }; var i = 1; var j = 3;", "string.Join( \",\", a[i..j] )"),
        ("var a = new[] { 1, 2, 3, 4 }; var i = 1;", "string.Join( \",\", a[i++..( i + 1 )] ) + i"),
        ("var a = new[] { 1, 2, 3, 4 }; var b = a[..]; b[0] = 9;", "a[0]"),
        ("var a = new[] { 1, 2, 3, 4 };", "a[2..2].Length"),
        ("var a = new[] { 1, 2, 3, 4 };", "a[1..9].Length"),
        ("var a = new List<int> { 1, 2, 3, 4 };", "string.Join( \",\", a[1..^1] )"),
        ("var s = \"hello\";", "s[1..^1]"),
        ("var s = \"hello\";", "s[^3..]"),
        ("var s = \"hello\";", "s[..^3].Length"),
        ("var s = \"hello\";", "s[1..3].ToUpper()"),
        ("var h = new RangeHost();", "h.Make()[1..^0].Length * 10 + h.Made"),
        ("var s = \"hello\"; var i = s.IndexOf( 'l' );", "s[i..]"),
        ("var s = \"key=value\";", "s[..s.IndexOf( '=' )] + \"|\" + s[( s.IndexOf( '=' ) + 1 )..]"),

        ("Index i = ^1;", "\"hello\"[i]"),
        ("var i = ^1;", "i.Value * 10 + ( i.IsFromEnd ? 1 : 0 )"),
        ("Index i = 2;", "\"hello\"[i]"),
        ("var r = 1..3;", "\"hello\"[r]"),
        ("Range r = ..^1;", "\"hello\"[r]"),
        ("var r = ..;", "r.ToString()"),
        ("var r = 1..^2;", "r.ToString()"),
        ("Index i = ^3; Index j = ^1;", "\"hello\"[i..j]"),
        ("Func<Range> f = () => 1..3;", "\"hello\"[f()]"),
        ("var l = new List<Range> { 0..2, 3.. };", "\"hello\"[l[0]] + \"hello\"[l[1]]"),
        ("var n = 5;", "\"hello\"[( n - 4 )..( n - 1 )]"),
        ("byte b = 1;", "\"hello\"[b..]"),
        ("byte b = 1;", "\"hello\"[^b]"),
        ("var h = new RangeHost();", "h[^2] + h[1..3]"),
        ("var c = new Counted();", "c[^1] + c[1..4]"),
        ("var a = new[] { 1, 2, 3 }; var x = 1.5; var y = 6 ^ 3;", "x + y + a[^1]"),
        ("var a = new[] { 1, 2, 3 }; int[] b = [.. a[1..], .. a[..1]];", "string.Join( \",\", b )"),
        ("var a = new[] { 1, 2, 3 };", "a[^1] is 3 && a[..2] is [1, 2]"),
    ];
}

public class RangeHost
{
    public int[] Numbers { get; } = [1, 2, 3];
    public (int, int)[] Pairs { get; } = [(1, 2)];
    public int Made { get; private set; }

    public int[] Make()
    {
        Made++;
        return Numbers;
    }

    public string this[Index index] => $"i{index}";
    public string this[Range range] => $"r{range}";
}

public class Counted
{
    public int Length => 5;
    public string this[int index] => $"i{index}";
    public string Slice( int start, int length ) => $"s{start},{length}";
}
