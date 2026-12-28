namespace Hyperbee.XS.Extensions.Tests;

// Arguments with a name

public static class CSharpNamedCases
{
    public static readonly (string Setup, string Result)[] Named =
    [
        ("", "\"hello\".Substring( startIndex: 1 )"),
        ("", "\"hello\".Substring( length: 2, startIndex: 1 )"),
        ("", "\"hello\".Substring( 1, length: 2 )"),
        ("", "\"hello\".Substring( startIndex: 1, 2 )"),
        ("", "Math.Max( val1: 1, val2: 2.5 )"),
        ("", "NamedHost.Show( 1 )"),
        ("", "NamedHost.Show( 1, c: 5 )"),
        ("", "NamedHost.Show( c: 5, a: 1 )"),
        ("", "NamedHost.Show( b: \"y\", c: 5, a: 1 )"),
        ("", "NamedHost.Show( a: 1, \"y\", c: 5 )"),
        ("", "NamedHost.Show( 1, d: DayOfWeek.Friday )"),
        ("var l = new NamedLog();", "NamedHost.Show( c: l.Next(), a: l.Next() )"),
        ("var l = new NamedLog();", "NamedHost.Show( c: l.Next(), b: l.Next().ToString(), a: l.Next() )"),
        ("var l = new NamedLog();", "l.Self().Join( b: l.Next(), a: l.Next() )"),
        ("var i = 1;", "NamedHost.Show( c: i, a: i++ ) + i"),
        ("", "NamedHost.Order( text: \"a\", number: 1 )"),
        ("", "NamedHost.Order( number: 1, text: \"a\" )"),
        ("", "NamedHost.Order( number: 1L, text: \"a\" )"),
        ("", "NamedHost.Pick( b: 1, a: 2 )"),
        ("", "NamedHost.Pick( b: 1L, a: 2 )"),
        ("", "NamedHost.Pick( a: 2 )"),
        ("", "NamedHost.Same( text: null, number: 1 )"),
        ("", "NamedHost.Other( first: 1, second: 2 )"),
        ("", "NamedHost.Other( left: 1, right: 2 )"),
        ("", "NamedHost.Many( 1, rest: new[] { 2, 3 } )"),
        ("", "NamedHost.Many( rest: 4, first: 1 )"),
        ("", "NamedHost.Generic( value: 5, make: x => x * 2 )"),
        ("", "NamedHost.Generic( make: x => x + 1, value: 5 )"),
        ("var l = new List<int> { 3, 1, 2 };", "string.Join( \",\", l.Take( count: 2 ) )"),
        ("var l = new List<int> { 3, 1, 2 };", "l.Aggregate( func: ( a, b ) => a + b, seed: 10 )"),
        ("var l = new List<int> { 3, 1, 2 };", "Enumerable.Count( source: l )"),
        ("var l = new List<int> { 3, 1, 2 };", "Enumerable.Take( count: 2, source: l ).Sum()"),
        ("int n; var ok = int.TryParse( result: out n, s: \"42\" );", "n"),
        ("var ok = int.TryParse( result: out var n, s: \"42\" );", "n"),
        ("int F( int a, int b ) => a * 10 + b;", "F( b: 1, a: 2 )"),
        ("int F( int a, int b ) => a * 10 + b; var i = 0;", "F( b: i++, a: i++ )"),
        ("void F( ref int a, int b ) { a += b; } var x = 1; F( b: 5, a: ref x );", "x"),
        ("Func<int, int, int> f = ( x, y ) => x * 10 + y;", "f( arg2: 1, arg1: 2 )"),
        ("NamedCall f = ( x, y ) => x * 10 + y;", "f( second: 1, first: 2 )"),
        ("", "new DateTime( day: 3, month: 2, year: 2001 ).ToString( \"yyyyMMdd\" )"),
        ("", "new NamedThing( size: 5 ).ToString()"),
        ("var l = new NamedLog();", "new NamedThing( size: l.Next(), name: l.Next().ToString() ) { Extra = l.Next() }.ToString()"),
        ("var l = new NamedLog();", "new List<int>( capacity: 5 ) { l.Next(), l.Next() }.Count"),
        ("var l = new NamedLog();", "new NamedThing( size: l.Next(), name: \"b\" ) { [1] = l.Next() }.ToString()"),
        ("int[] a = [1, 2];", "NamedHost.Take( list: [1, 2, 3], count: 2 )"),
        ("var c = true;", "NamedHost.Show( a: c ? 1 : 2, c: c ? 3 : 4 )"),
        ("", "\"a,b\".Split( separator: ',' ).Length"),
        ("string s = null;", "s?.Substring( startIndex: 1 )"),
        ("byte b = 1;", "NamedHost.Show( c: b, a: b )"),
    ];
}

public delegate int NamedCall( int first, int second );

public class NamedLog
{
    private int _next;

    public int Next() => ++_next;
    public NamedLog Self() { _next = 5; return this; }
    public string Join( int a, int b ) => $"{a},{b}";
}

public class NamedThing( string name = "a", int size = 1 )
{
    public int Extra { get; set; }
    public int this[int key] { get => Extra; set => Extra = key * 100 + value; }
    public override string ToString() => $"{name},{size},{Extra}";
}

public static class NamedHost
{
    public static string Show( int a, string b = "x", int c = 3, DayOfWeek d = DayOfWeek.Monday ) => $"{a},{b},{c},{d}";
    public static string Order( int number, string text ) => $"n{number}{text}";
    public static string Order( string text, long number ) => $"t{number}{text}";
    public static string Other( int first, int second ) => $"f{first},{second}";
    public static string Other( long left, long right ) => $"l{left},{right}";
    public static string Pick( int a, int b = 5 ) => $"ab{a}{b}";
    public static string Pick( long b, int a, int c = 0 ) => $"bac{a}{b}{c}";
    public static string Same( object text, int number ) => $"o{number}";
    public static string Same( int number, string text ) => $"s{number}";
    public static string Many( int first, params int[] rest ) => $"{first}:{string.Join( ",", rest )}";
    public static string Generic<T, TResult>( T value, Func<T, TResult> make ) => $"{make( value )}{typeof( TResult ).Name}";
    public static int Take( int count, List<int> list ) => list.Take( count ).Sum();
}
