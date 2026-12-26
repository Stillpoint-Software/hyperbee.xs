namespace Hyperbee.XS.Extensions.Tests;

// Lists as C# has them. C# gives a list no type of its own, so each case says what it becomes.

public static class CSharpListCases
{
    public static readonly (string Setup, string Result)[] Lists =
    [
        ("int[] x = [1, 2, 3];", "x"),
        ("int[] x = [];", "x.Length"),
        ("int[] x = [1, 2, ];", "x"),
        ("long[] x = [1, 2];", "x"),
        ("double[] x = [1, 2.5];", "x"),
        ("object[] x = [1, \"a\", null];", "x"),
        ("byte[] x = [1, 255];", "x"),
        ("int?[] x = [1, null];", "x"),
        ("List<int> x = [1, 2];", "x"),
        ("List<string> x = [];", "x.Count"),
        ("IEnumerable<int> x = [1, 2];", "x.Sum()"),
        ("IReadOnlyList<long> x = [1, 2];", "x[1]"),
        ("IList<int> x = [1]; x.Add( 2 );", "x.Count"),
        ("ICollection<int> x = [1, 2];", "x.Count"),
        ("HashSet<int> x = [1, 1, 2];", "x.Count"),
        ("int[][] x = [[1, 2], [3], []];", "x[0][1] + x[1][0] + x.Length"),
        ("List<int[]> x = [[1], [2, 3]];", "x[1][1]"),
        ("List<( int id, string name )> x = [( 1, \"a\" ), ( 2, \"b\" )];", "x[1].name"),
        ("Func<int, int>[] x = [v => v + 1, v => v * 2];", "x[1]( 21 )"),
        ("int[] x; x = [4, 5];", "x[1]"),
        ("List<int> x = null; x ??= [1];", "x"),
        ("var b = true;", "( (int[]) [1, 2] )[1]"),
        ("var b = true; int[] x = b ? [1] : [2, 3];", "x"),
        ("var b = false; int[] x = b ? [1] : [];", "x.Length"),
        ("var b = true; int[] x = b ? b ? [1] : [2] : [3];", "x"),
        ("var b = true; var x = b ? 1 : 2;", "x"),
        ("var b = true; int? x = b ? 1 : 2;", "x"),
        ("var b = true; var x = (long[]) ( b ? [1] : [2] );", "x"),
        ("var n = 2; int[] x = n switch { 1 => [1], _ => [2, n] };", "x"),
        ("Func<int[]> f = () => [1, 2];", "f()[1]"),
        ("Func<int, List<int>> f = v => v > 0 ? [v] : [];", "f( 5 ).Count + f( 0 ).Count"),
        ("var s = 0; foreach ( var v in new List<int[]> { new[] { 1 } } ) s += v[0];", "s"),
        ("var x = 1;", "string.Join( \",\", (int[]) [x, x + 1] )"),
        ("var i = 0; int[] x = [i++, i++, i];", "x"),
        ("var x = 1;", "string.Concat( (string[]) [\"a\", \"b\"] )"),
        ("var h = new ListHost();", "h.Sum( [1, 2, 3] )"),
        ("var h = new ListHost();", "h.Names( [\"a\", \"b\"] )"),
        ("var h = new ListHost { Items = [1, 2] };", "h.Items.Count"),
    ];

    public static readonly (string Setup, string Result)[] Spreads =
    [
        ("int[] a = [1, 2]; int[] x = [0, .. a, 3];", "x"),
        ("int[] a = [1, 2]; List<int> x = [.. a, .. a];", "x"),
        ("int[] a = []; int[] x = [.. a];", "x.Length"),
        ("var a = new List<int> { 1, 2 }; long[] x = [.. a, 3];", "x"),
        ("int[] a = [1, 2]; object[] x = [.. a, \"b\"];", "x"),
        ("char[] x = [.. \"abc\"];", "x"),
        ("IEnumerable<int> x = [.. Enumerable.Range( 1, 3 ).Where( v => v > 1 )];", "x"),
        ("int[] a = [3, 1, 3]; HashSet<int> x = [2, .. a];", "x.Count"),
        ("int[] a = [3, 1, 3]; HashSet<long> x = [2, .. a];", "x.Sum()"),
        ("var a = new Dictionary<string, int> { [\"a\"] = 1 }; List<string> x = [.. a.Keys, \"b\"];", "x"),
        ("var i = 0; int[] a = [1]; int[] x = [i++, .. a, i++];", "x"),
        ("string[] a = [\"a\"]; object[] x = [.. a, 1];", "x"),
        ("int[] a = [1]; int[][] x = [a, [.. a, 2]];", "x[1].Length"),
        ("var a = new List<( int id, int n )> { ( 1, 2 ) }; List<( int id, int n )> x = [.. a, ( 3, 4 )];", "x[1].id + x[0].n"),
    ];

    public static readonly (string Setup, string Result)[] Patterns =
    [
        ("int[] x = [1, 2, 3];", "x is [1, 2, 3]"),
        ("int[] x = [1, 2, 3];", "x is [1, 2]"),
        ("int[] x = [1, 2, 3];", "x is [1, ..]"),
        ("int[] x = [1, 2, 3];", "x is [.., 3]"),
        ("int[] x = [1, 2, 3];", "x is [var a, .., var b] ? a * 10 + b : 0"),
        ("int[] x = [1];", "x is [_, .., _]"),
        ("int[] x = [];", "x is []"),
        ("int[] x = [];", "x is [..]"),
        ("int[] x = null;", "x is [..]"),
        ("int[] x = null;", "x is []"),
        ("int[] x = [1, 2, 3];", "x is [_, > 1, _]"),
        ("int[] x = [1, 2, 3];", "x is not [1, ..]"),
        ("int[] x = [1, 2, 3];", "x is [1, ..] or [2, ..]"),
        ("int[] x = [1, 2];", "x is [1, 2, ]"),
        ("var x = new List<int> { 1, 2 };", "x is [var a, var b] ? a + b : 0"),
        ("var x = new List<int> { 1, 2 };", "x is [1, _] y ? y.Count : 0"),
        ("IList<int> x = new List<int> { 1, 2 };", "x is [.., 2]"),
        ("IReadOnlyList<int> x = new List<int> { 1, 2 };", "x is [1, ..]"),
        ("var x = \"abc\";", "x is ['a', ..]"),
        ("var x = \"abc\";", "x is [.., var c] ? c : 'z'"),
        ("var x = \"a,b\".Split( ',' );", "x is [\"a\", var b] ? b : \"\""),
        ("int[][] x = [[1], [2, 3]];", "x is [[1], [_, var b]] ? b : 0"),
        ("var x = new List<( int id, string name )> { ( 1, \"a\" ) };", "x is [( 1, var n )] ? n : \"\""),
        ("var x = new List<string> { \"abc\" };", "x is [{ Length: 3 }]"),
        ("int[] x = [1, 2, 3];", "x switch { [] => \"none\", [var a] => \"one\", [var a, ..] => \"many\" + a }"),
        ("int[] x = [1, 2, 3];", "x switch { { Length: 0 } => 0, [_] => 1, [.., var z] => z, null => -1 }"),
        ("int[] x = [1, 2]; var r = 0; switch ( x ) { case [1, var b] when b > 5: r = 1; break; case [1, var b]: r = b; break; default: r = 9; break; }", "r"),
        ("object o = new[] { 1, 2 };", "o is int[] and [1, ..]"),
    ];
}

public class ListHost
{
    public List<int> Items { get; set; }

    public int Sum( int[] values ) => values.Sum();
    public string Names( IReadOnlyList<string> names ) => string.Join( "+", names );
}
