namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// The statements of <see cref="CSharpSyntaxTests"/> for lambdas without types, out arguments,
/// patterns, switch expressions, throw in an expression, and using declarations.
/// </summary>
internal static class CSharpNewerCases
{
    private const string Numbers = "var l = new List<int> { 3, 1, 2 };";
    private const string Words = "var w = new List<string> { \"pear\", \"fig\", \"apple\", \"kiwi\" };";
    private const string Holders = "var h = new List<Holder> { new Holder { Number = 1 }, new Holder { Number = 2, Next = new Holder { Number = 7 } } };";

    public static readonly (string Setup, string Result)[] Lambdas =
    [
        (Numbers, "l.Where( x => x > 1 )"), (Numbers, "l.Select( x => x * 2 )"), (Numbers, "l.Select( x => x * 2L )"), (Numbers, "l.Select( x => x.ToString() )"), (Numbers, "l.Select( ( x, i ) => x * i )"), (Numbers, "l.Select( (x) => x + 1 ).ToList()"),
        (Numbers, "l.OrderBy( x => x )"), (Numbers, "l.OrderByDescending( x => -x ).First()"), (Words, "w.OrderBy( s => s.Length ).ThenBy( s => s )"), (Words, "w.Sum( s => s.Length )"), (Words, "w.Max( s => s.Length )"), (Words, "w.Average( s => s.Length )"), (Words, "w.Sum( s => s.Length * 1.5 )"), (Words, "w.Sum( s => (decimal) s.Length )"), (Words, "w.Sum( s => (long) s.Length )"), (Words, "w.Min( s => s )"),
        (Numbers, "l.Any( x => x == 2 )"), (Numbers, "l.All( x => x > 0 )"), (Numbers, "l.Count( x => x > 1 )"), (Numbers, "l.First( x => x > 1 )"), (Numbers, "l.FirstOrDefault( x => x > 9 )"), (Numbers, "l.Aggregate( ( a, b ) => a + b )"), (Numbers, "l.Aggregate( 10, ( a, b ) => a + b )"), (Numbers, "l.Aggregate( \"\", ( a, b ) => a + b )"), (Numbers, "l.Aggregate( 1, ( a, b ) => a * b, r => r + 0.5 )"),
        (Words, "w.ToDictionary( s => s, s => s.Length )[\"fig\"]"), (Words, "w.ToDictionary( s => s[0] ).Count"), (Words, "w.GroupBy( s => s.Length ).Select( g => g.Key ).ToList()"), (Words, "w.GroupBy( s => s.Length, s => s[0] ).Select( g => g.Count() )"), (Words, "w.GroupBy( s => s.Length, ( k, g ) => k * g.Count() )"), (Words, "w.SelectMany( s => s.ToCharArray() ).Count()"), (Words, "w.SelectMany( s => s, ( s, c ) => s.Length + c )"),
        (Numbers + Words, "l.Zip( w, ( a, b ) => a + b )"), (Numbers + Words, "l.Join( w, x => x + 2, s => s.Length, ( x, s ) => s + x )"), (Numbers, "l.TakeWhile( x => x != 2 ).ToArray()"), (Numbers, "l.Select( x => new Holder { Number = x } ).Select( v => v.Number )"), (Numbers, "l.Select( x => new Dictionary<string, int> { { \"a\", x } } ).Count()"), (Numbers, "l.Select( x => new { }.ToString() ).Count() + 0 * l.Count".Replace( "new { }", "new object()" )),
        (Numbers, "l.Where( x => l.Any( y => y > x ) )"), (Numbers, "l.Select( x => l.Where( y => y < x ).Sum( y => x * y ) )"), (Numbers, "l.Where( x => x > 1 ).Select( x => x * 2 ).Where( x => x > 4 ).Count()"),
        (Numbers, "l.FindAll( x => x > 1 )"), (Numbers, "l.Exists( x => x == 2 )"), (Numbers, "l.ConvertAll( x => x.ToString() )"), (Numbers + " l.RemoveAll( x => x == 1 );", "l"), (Numbers + " l.Sort( ( a, b ) => b - a );", "l"), (Numbers + " var t = 0; l.ForEach( x => t += x );", "t"), (Numbers + " var t = 0; l.ForEach( x => { t += x; } );", "t"), (Numbers + " var t = new List<int>(); l.ForEach( x => t.Add( x ) );", "t"),
        (Numbers, "Enumerable.Select( l, x => x + 1 )"), ("", "Enumerable.Range( 1, 5 ).Select( x => x * x ).Sum()"), ("", "new[] { 1, 2, 3 }.Where( x => x % 2 == 1 )"), ("", "\"hello\".Where( c => c != 'l' ).Count()"), ("", "Array.Find( new[] { 1, 2, 3 }, x => x > 1 )"), ("", "Array.ConvertAll( new[] { 1, 2 }, x => x * 0.5 )"),
        ("Func<int, int> f = x => x + 1;", "f( 5 )"), ("Func<int, int, int> f = ( a, b ) => a * b;", "f( 5, 6 )"), ("Func<int, long> f = x => x;", "f( 5 )"), ("Func<int, object> f = x => x;", "f( 5 )"), ("Predicate<int> f = x => x > 1;", "f( 5 )"), ("var t = 0; Action<int> f = x => t = x; f( 5 );", "t"), ("var t = 0; Action<int> f = x => { t = x; }; f( 5 );", "t"),
        ("Func<int, Func<int, int>> f = x => y => x - y;", "f( 5 )( 3 )"), ("Func<int, Func<int, Func<int, int>>> f = a => b => c => a * b + c;", "f( 5 )( 3 )( 2 )"), ("Func<int, int> f = null; f = x => x < 2 ? 1 : x * f( x - 1 );", "f( 5 )"), ("Func<Func<int, int>, int> f = g => g( 5 );", "f( x => x * 3 )"), ("Func<int, int> f = x => { var y = x * 2; return y + 1; };", "f( 5 )"),
        ("Func<int, string> f = x => { if ( x > 3 ) return \"big\"; return \"small\"; };", "f( 5 )"), ("Func<int, int> f = x => { if ( x > 3 ) { return 1; } else { return 2; } };", "f( 1 )"), ("Func<int, int, int> f = ( _, _ ) => 5;", "f( 1, 2 )"), ("Func<int, int> f = _ => 5;", "f( 1 )"), ("", "( (Func<int, int>) ( x => x + 1 ) )( 5 )"), ("", "new Lazy<int>( () => 5 ).Value"),
        (Numbers, "l.Select( x => x > 1 ? \"a,b\" : \"c)d\" )"), (Numbers, "l.Select( x => $\"{x},{( x > 1 ? \")\" : \"(\" )}\" )"), (Numbers, "l.Select( x => '\\'' )"), (Numbers, "l.Select( x /* a, b */ => x /* ) */ + 1 )"), (Numbers, "l.Select( x => @\"\\\" + x )"), (Numbers, "l.Select( x => Math.Max( x, 2 ) )"), (Numbers, "l.Select( x => new[] { x, x + 1 }[1] )"), (Numbers, "l.Where( x => x < 3 && x > 1 )"),
        (Numbers, "l.Select( x => x as object == null )".Replace( " as object", "" ).Replace( "== null", "== 1" )), (Holders, "h.Select( x => x.Next?.Number )"), (Holders, "h.Where( x => x.Next != null ).Select( x => x.Next.Number ).Single()"), (Holders, "h.Sum( x => x.Next?.Number )"), (Holders, "h.Select( x => x.Next?.Number ?? -1 )"), (Holders, "h.OrderByDescending( x => x.Number ).First().Number"),
        ("int k = 10; " + Numbers, "l.Select( x => x + k )"), (Numbers + " var fs = new List<Func<int, int>> { x => x + 1, x => x * 5 };", "fs.Select( f => f( 4 ) )"), (Numbers + " var d = new Dictionary<string, Func<int, int>> { [\"a\"] = x => x + 1 };", "d[\"a\"]( 5 )"), (Numbers, "l.Select( x => (long) x ).Sum()"), (Numbers, "l.Select( x => x ).ToArray().Length"),
        ("bool b = true; Func<int, int> f = b ? x => x + 1 : x => x - 1;", "f( 5 )"), ("var b = new System.Text.StringBuilder(); new List<int> { 1, 2 }.ForEach( x => b.Append( x ) );", "b.ToString()"), (Numbers, "l.Select( x => { switch ( x ) { case 1: return \"one\"; default: return \"many\"; } } )"),
    ];

    public static readonly (string Setup, string Result)[] OutArguments =
    [
        ("", "int.TryParse( \"5\", out var n ) ? n : -1"), ("", "int.TryParse( \"x\", out var n ) ? n : -1"), ("var ok = int.TryParse( \"5\", out var n );", "n"), ("int.TryParse( \"5\", out int n );", "n"), ("int n; int.TryParse( \"5\", out n );", "n"), ("var n = 1; int.TryParse( \"5\", out n );", "n"), ("", "int.TryParse( \"5\", out _ )"), ("", "int.TryParse( \"5\", out var _ )"), ("", "int.TryParse( \"5\", out int _ )"),
        ("", "int.TryParse( \"5\", out _ ) && long.TryParse( \"6\", out _ )"), ("", "int.TryParse( \"5\", out var a ) && int.TryParse( \"6\", out var b ) ? a + b : 0"), ("if ( !int.TryParse( \"5\", out var n ) ) n = 9;", "n"), ("var r = 0; if ( int.TryParse( \"5\", out var n ) ) { r = n * 2; }", "r"), ("var r = 0; if ( int.TryParse( \"5\", out var n ) ) r = n; else r = -1;", "r + n"),
        ("var d = new Dictionary<string, int> { { \"a\", 7 } };", "d.TryGetValue( \"a\", out var v ) ? v : 0"), ("var d = new Dictionary<string, List<int>> { { \"a\", new List<int> { 1 } } }; d.TryGetValue( \"a\", out var v ); v.Add( 5 );", "v"), ("var d = new Dictionary<string, string>();", "d.TryGetValue( \"a\", out string v ) ? v : \"none\""), ("var d = new Dictionary<string, int> { { \"a\", 7 } }; d.Remove( \"a\", out var v );", "v + d.Count"),
        ("", "DateTime.TryParse( \"2026-01-02\", out var d ) ? d.Year : 0"), ("", "Enum.TryParse<DayOfWeek>( \"Friday\", out var d ) ? d : DayOfWeek.Monday"), ("", "Enum.TryParse( \"Friday\", out DayOfWeek d ) ? d : DayOfWeek.Monday"), ("", "Guid.TryParse( \"x\", out var g ) || g == Guid.Empty"), ("", "decimal.TryParse( \"5\", out var m ) ? m * 2 : 0"),
        ("var a = new int[2]; int.TryParse( \"5\", out a[1] );", "a"), ("Pair p = new Pair(); int.TryParse( \"5\", out p.A );", "p.A"), ("var q = Math.DivRem( 17, 5, out var rest );", "q * 100 + rest"), ("int x = 1; var old = System.Threading.Interlocked.Exchange( ref x, 5 );", "old * 10 + x"), ("int x = 1; System.Threading.Interlocked.Increment( ref x );", "x"), ("long x = 1; System.Threading.Interlocked.Add( ref x, 5 );", "x"),
        ("var a = new int[] { 1, 2 }; System.Threading.Interlocked.Increment( ref a[1] );", "a"), ("var a = new int[] { 1 }; Array.Resize( ref a, 3 );", "a"), ("string s = \"a\"; System.Threading.Interlocked.Exchange( ref s, \"b\" );", "s"), ("var w = new List<string> { \"1\", \"x\", \"3\" };", "w.Select( s => int.TryParse( s, out var n ) ? n : -1 )"), ("var w = new List<string> { \"1\", \"x\", \"3\" };", "w.Sum( s => { int.TryParse( s, out var n ); return n; } )"),
        ("var t = 0; foreach ( var s in new[] { \"1\", \"2\", \"x\" } ) { if ( int.TryParse( s, out var n ) ) t += n; }", "t"), ("var q = new Queue<int>( new[] { 1, 2, 3 } ); var t = 0; while ( q.TryDequeue( out var n ) ) { t = t * 10 + n; }", "t"), ("var q = new Queue<int>( new[] { 1, 2, 3 } ); var t = 0; while ( q.TryDequeue( out var n ) ) t += n; while ( q.TryDequeue( out var n ) ) t += n;", "t"), ("var q = new Queue<int>( new[] { 1, 2 } ); var t = 0; for ( ; q.TryDequeue( out var n ); ) t += n;".Replace( "for ( ;", "for ( int i = 0;" ).Replace( "); ) t", "); i++ ) t" ), "t"),
        ("var t = 0; do { int.TryParse( \"5\", out var n ); t += n; } while ( t < 12 );", "t"), ("var s = \"x\"; switch ( s ) { case \"x\": int.TryParse( \"5\", out var n ); s += n; break; }", "s"), ("Func<string, int> f = s => int.TryParse( s, out var n ) ? n : 0;", "f( \"5\" ) + f( \"6\" )"), ("var r = Holder.Split( 17, out var tens, out var ones );", "r + tens * 100 + ones"), ("var r = Holder.Twice( 5 ); int five = 5; r += Holder.Twice( in five );", "r"),
        ("var r = new Holder( 5, out var next );", "r.Number + next"), ("int outer = 3; int @out = 5;".Replace( "@out", "output" ), "Math.Max( outer, output )"),
    ];

    private const string Value = "object o = \"abc\"; object n = 5; object z = null; Holder h = new Holder { Number = 5, Next = new Holder { Number = 7 } };";

    public static readonly (string Setup, string Result)[] Patterns =
    [
        // A pattern that takes everything still works its value out, once

        ("var n = 0; Func<int> f = () => ++n; var a = f() is var _;", "n"), ("var n = 0; var a = ( n = 5 ) is var _ && n > 4;", "a"), ("var n = 0; Func<string> f = () => { n++; return null; }; var a = f() is var x && x == null;", "n"),

        // Each pass of a loop has new variables for those of its condition

        ("var q = new Queue<int>( new[] { 1, 2, 3 } ); var fs = new List<Func<int>>(); while ( q.TryDequeue( out var v ) ) fs.Add( () => v );", "fs.Select( f => f() ).ToList()"),
        ("var q = new Queue<int>( new[] { 1, 2, 3 } ); var fs = new List<Func<int>>(); while ( q.TryDequeue( out var v ) ) { if ( v == 2 ) continue; fs.Add( () => v++ ); fs.Add( () => v ); }", "fs.Select( f => f() ).ToList()"),
        ("var q = new Queue<int>( new[] { 1, 2, 3 } ); var fs = new List<Func<int>>(); for ( ; q.TryDequeue( out var v ); fs.Add( () => v ) ) { if ( v == 2 ) continue; v += 10; }", "fs.Select( f => f() ).ToList()"),
        ("var fs = new List<Func<int>>(); for ( var i = 0; i < 3; i++ ) fs.Add( () => i );", "fs.Select( f => f() ).ToList()"),
        ("object[] a = { 1, 2, \"x\" }; var k = 0; var fs = new List<Func<int>>(); while ( a[k++] is int p ) fs.Add( () => p );", "fs.Select( f => f() ).ToList()"),
        ("var n = 0; var q = new Queue<int>( new[] { 1, 2, 3 } ); do { n++; } while ( q.TryDequeue( out var v ) && v < 2 ); var v = 9;".Replace( "var v = 9", "var w = 9" ), "n + w"),

        (Value, "o is string s ? s.Length : 0"), (Value, "n is string s ? s.Length : 0"), (Value, "n is int i ? i + 1 : 0"), (Value, "n is long i ? i : 0"), (Value, "z is string s ? s : \"none\""), (Value, "n is int i && i > 3"), (Value, "n is int i && i > 9"), (Value, "!( n is int i ) ? 0 : 1"),
        (Value, "z is null"), (Value, "o is null"), (Value, "o is not null"), (Value, "z is not null"), (Value, "o is not string"), (Value, "o is not int"), (Value, "n is 5"), (Value, "n is 6"), (Value, "n is 5L"), (Value, "o is \"abc\""), (Value, "z is 5"), (Value, "z is \"abc\""), (Value, "n is not 5"),
        ("int x = 5;", "x is 5"), ("int x = 5;", "x is > 3"), ("int x = 5;", "x is > 3 and < 5"), ("int x = 5;", "x is >= 5 and <= 5"), ("int x = 5;", "x is < 3 or > 4"), ("int x = 5;", "x is 1 or 2 or 5"), ("int x = 5;", "x is not ( 1 or 5 )"), ("int x = 5;", "x is not 1 and not 2"), ("int x = 5;", "x is ( > 1 and < 3 ) or 5"), ("int x = 5;", "x is 1 or > 3 and < 6"),
        ("int x = -5;", "x is -5"), ("int x = 5;", "x is 2 + 3"), ("int x = 5;", "x is ( 2 + 3 )"), ("int x = 5;", "x is ( 2 + 1 ) * 3"), ("int x = 5;", "x is (int) 5.5"), ("int x = 5;", "x is int.MaxValue"), ("int x = 5; const int five = 5;", "x is five"), ("long x = 5;", "x is 5"), ("byte x = 5;", "x is 5"), ("double x = 5;", "x is 5"), ("double x = double.NaN;", "x is double.NaN"), ("decimal x = 5;", "x is 5M"), ("char x = 'b';", "x is >= 'a' and <= 'z'"),
        ("int? x = 5;", "x is 5"), ("int? x = null;", "x is 5"), ("int? x = 5;", "x is int i ? i : 0"), ("int? x = null;", "x is int i ? i : 0"), ("int? x = 5;", "x is null"), ("int? x = null;", "x is null"), ("int? x = 5;", "x is not null"), ("int? x = 5;", "x is > 3"), ("int? x = null;", "x is > 3"), ("int? x = null;", "x is not > 3"), ("int? x = 5;", "x is { } y ? y : 0"),
        ("string s = \"abc\";", "s is \"abc\""), ("string s = null;", "s is null"), ("string s = \"abc\";", "s is { Length: 3 }"), ("string s = \"abc\";", "s is { Length: > 3 }"), ("string s = null;", "s is { Length: 3 }"), ("string s = null;", "s is { }"), ("string s = \"abc\";", "s is { } t ? t : \"\""), ("string s = \"abc\";", "s is { Length: var n } ? n : 0"), ("string s = \"abc\";", "s is { Length: > 1 and < 5 } t ? t.Length : 0"),
        (Value, "o is string { Length: 3 }"), (Value, "o is string { Length: 3 } s ? s : \"\""), (Value, "o is string { Length: > 5 } s ? s : \"\""), (Value, "h is { Number: 5, Next: { Number: 7 } }"), (Value, "h is { Next.Number: 7 }"), (Value, "h.Next is { Next.Number: 7 }"), (Value, "h is { Next: null }"), (Value, "h is { Next: not null }"), (Value, "h is { Number: 5, Next: { Number: var k } } ? k : 0"), (Value, "h is { Next: { Next: null } deep } ? deep.Number : 0"), (Value, "h is { Number: 5, }"),
        (Value, "o is string and { Length: 3 }"), (Value, "n is int and > 3"), (Value, "n is int and > 3 and var k ? k : 0"), (Value, "n is > 3"), (Value, "o is > 3"), (Value, "n is int or long"), (Value, "o is int or string"), (Value, "n is var k && k != null"), (Value, "n is ( int )"), (Value, "n is int and not 5"),
        (Value, "DayOfWeek.Friday is DayOfWeek.Friday"), ("var d = DayOfWeek.Friday;", "d is DayOfWeek.Saturday or DayOfWeek.Sunday"), ("object d = DayOfWeek.Friday;", "d is DayOfWeek.Friday"), ("object d = DayOfWeek.Friday;", "d is DayOfWeek e ? e : DayOfWeek.Monday"), ("var p = new Pair { A = 1, B = 2 };", "p is { A: 1, B: > 1 }"), ("object p = new Pair { A = 1, B = 2 };", "p is Pair { A: 1 } q ? q.B : 0"), ("object b = true;", "b is true"), ("bool b = true;", "b is false"),
        ("IEnumerable<int> e = new List<int> { 1, 2 };", "e is List<int> l ? l.Count : 0"), ("IEnumerable<int> e = new List<int> { 1, 2 };", "e is ICollection<int> { Count: 2 }"), ("object e = new int[] { 1, 2 };", "e is int[] a ? a.Length : 0"), ("object e = new int[] { 1, 2 };", "e is int[] { Length: 2 }"), ("Exception e = new ArgumentException( \"a\" );", "e is ArgumentException or InvalidOperationException"),
        (Value + " var r = 0; if ( o is string s ) { r = s.Length; } else { r = -1; }", "r"), (Value + " if ( o is not string s ) return Of( 0, out type );".Replace( "return Of( 0, out type );", "throw new Exception();" ), "s.Length"), (Value + " var r = \"\"; if ( n is string s ) r = s; else if ( n is int i ) r = \"i\" + i;", "r"), (Value + " Holder at = h; var t = 0; while ( at is { Number: var k } ) { t = t * 10 + k; at = at.Next; }", "t"),
        (Value + " var t = 0; foreach ( var item in new object[] { 1, \"ab\", null, 2 } ) { if ( item is int i ) t += i; else if ( item is string { Length: var len } ) t += len * 10; }", "t"), (Value, "new object[] { 1, \"ab\", null, 2 }.Count( x => x is int )"), (Value, "new object[] { 1, \"ab\", null, 2 }.Select( x => x is int i ? i : x is string s ? s.Length * 10 : -1 )"), (Value, "new object[] { 1, \"ab\", null }.Where( x => x is not null ).Count()"),
        ("int a = 1, b = 2;", "a + b is 3"), ("int a = 1, b = 2;", "a + b is int"), ("bool b = true;", "!b is true"), ("int a = 5;", "a > 3 is true"), ("int a = 5;", "a is 5 == true"), ("int a = 5;", "a is 5 ? 1 : 2"), ("object a = 5;", "a is int ? 1 : 2"), ("object a = 5;", "a is int[] ? 1 : 2"), ("int i = 0; int[] a = { 4, 5 };", "a[i++] is > 1 and < 9 ? i : -1"), (Value + " object Get = h.Read();".Replace( "object Get", "var g" ), "h.Read() is { Number: 5, Next: not null } ? h.Reads : -1"),
    ];

    public static readonly (string Setup, string Result)[] Switches =
    [
        ("int x = 2;", "x switch { 1 => \"one\", 2 => \"two\", _ => \"many\" }"), ("int x = 9;", "x switch { 1 => \"one\", 2 => \"two\", _ => \"many\" }"), ("int x = 9;", "x switch { 1 => \"one\", 2 => \"two\" }"), ("int x = 5;", "x switch { < 3 => 1, < 6 => 2, _ => 3 }"), ("int x = 5;", "x switch { > 3 and < 5 => 1, 5 or 6 => 2, _ => 3, }"), ("int x = 5;", "x switch { var y => y + 1 }"), ("int x = 5;", "x switch { _ => x }"),
        ("int x = 5;", "x switch { > 3 when x > 9 => 1, > 3 when x > 4 => 2, _ => 3 }"), ("int x = 5; bool ready = true;", "x switch { 5 when ready => 1, _ => 2 }"), ("int x = 5; bool ready = false;", "x switch { 5 when ready => 1, _ => 2 }"), ("int x = 5; bool ready = true;", "x switch { 5 when ( ready ) => 1, _ => 2 }"), ("int x = 5; bool ready = true;", "x switch { 5 when !ready => 1, _ => 2 }"), ("int x = 5; var l = new List<int> { 1, 5 };", "x switch { _ when l.Any( y => y == x ) => 1, _ => 2 }"), ("int x = 5;", "x switch { var y when y > 3 => y, _ => 0 }"),
        (Value, "o switch { int i => i, string s => s.Length, _ => -1 }"), (Value, "n switch { int i => i, string s => s.Length, _ => -1 }"), (Value, "z switch { int i => i, string s => s.Length, null => 7, _ => -1 }"), (Value, "o switch { string { Length: > 5 } => 1, string { Length: 3 } s when s[0] == 'a' => 2, _ => 3 }"), (Value, "h switch { { Number: 5, Next: null } => 1, { Next: { Number: var k } } => k, _ => 0 }"), (Value, "n switch { int => \"int\", string => \"string\", _ => \"\" }"), (Value, "n switch { int or long => 1, _ => 2 }"), (Value, "n switch { 5 => 1, \"a\" => 2, _ => 3 }"),
        ("var d = DayOfWeek.Sunday;", "d switch { DayOfWeek.Saturday or DayOfWeek.Sunday => \"weekend\", _ => \"week\" }"), ("string s = \"b\";", "s switch { \"a\" => 1, \"b\" => 2, null => 3, _ => 4 }"), ("string s = null;", "s switch { \"a\" => 1, \"b\" => 2, null => 3, _ => 4 }"), ("char c = 'x';", "c switch { >= '0' and <= '9' => \"digit\", >= 'a' and <= 'z' => \"letter\", _ => \"other\" }"), ("int? x = null;", "x switch { null => \"none\", > 3 => \"big\", _ => \"small\" }"), ("bool b = true;", "b switch { true => 1, false => 2 }"),
        ("int x = 1;", "x switch { 1 => 1, _ => 2.5 }"), ("int x = 1;", "x switch { 1 => 1, 2 => 2L, _ => 3 }"), ("int x = 1;", "x switch { 1 => null, _ => \"a\" }"), ("int x = 1;", "x switch { 1 => \"a\", _ => throw new InvalidOperationException() }"), ("int x = 2;", "x switch { 1 => \"a\", _ => throw new InvalidOperationException() }"), ("int x = 1; object r = x switch { 1 => \"a\", _ => 5 };", "r"), ("int x = 1; byte r = x switch { 1 => 1, _ => 5 };", "r"), ("int x = 1; int? r = x switch { 1 => null, _ => 5 };", "r"), ("int x = 1; long r = x switch { 1 => 1, _ => 5 };", "r"),
        ("bool b = true; object r = b ? 1 : \"a\";", "r"), ("bool b = false; int? r = b ? 1 : null;", "r"), ("int x = 1; Func<int, int> f = x switch { 1 => y => y + 1, _ => y => y - 1 };", "f( 5 )"),
        ("int x = 2;", "x switch { 1 => 10, _ => 20 } + 1"), ("int x = 2;", "1 + x switch { 1 => 10, _ => 20 }"), ("int x = 2;", "x switch { 1 => 10, _ => 20 }.ToString()".Replace( "}.ToString()", "} * 2" )), ("int x = 2;", "( x switch { 1 => 10, _ => 20 } ).ToString()"), ("int x = 2;", "x switch { 1 => 10, _ => x switch { 2 => 20, _ => 30 } }"), ("int x = 2;", "x switch { 1 => 1, _ => 2 } switch { 2 => \"b\", _ => \"c\" }"), ("int x = 2;", "-x switch { -2 => 1, _ => 2 }"), ("int x = 2;", "Math.Max( x switch { 2 => 20, _ => 30 }, 5 )"),
        ("int x = 2;", "x switch { 2 => x > 1 ? \"a\" : \"b\", _ => \"c\" }"), ("var l = new List<int> { 1, 2, 3 };", "l.Select( x => x switch { 1 => \"a\", 2 => \"b\", _ => \"c\" } )"), ("var l = new List<int> { 1, 2, 3 };", "l.Count switch { 0 => \"none\", 1 => \"one\", var n => $\"{n} items\" }"), ("Func<object, string> f = v => v switch { null => \"null\", int i when i < 0 => \"negative\", int i => $\"int {i}\", string { Length: 0 } => \"empty\", string s => s, _ => v.GetType().Name };", "f( 5 ) + f( -5 ) + f( \"\" ) + f( \"x\" ) + f( 2.5 ) + f( null )"),
        ("int i = 0; int[] a = { 4, 5 };", "a[i++] switch { 1 => 1, 4 => 2, _ => 3 } + i"), ("int x = 5;", "x switch { 1 => new[] { 1, 2 }, _ => new[] { 3, 4 } }"), ("int x = 5;", "x switch { ( 2 + 3 ) => 1, _ => 2 }"), ("int x = 5; const int five = 5;", "x switch { five => 1, _ => 2 }"), ("int x = 5;", "x switch { 5 /* => 7, */ => 1, /* a */ _ => 2 }"), ("string s = \"=>\";", "s switch { \"=>\" => 1, _ => 2 }"), ("int x = 5;", "x switch { > 1 => x switch { > 9 => 1, var q => q * 2 }, _ => 2 }"),

        // The switch statement
        ("int x = 5; var r = 0; switch ( x ) { default: if ( r == 0 ) break; r = 7; break; }", "r"), ("var r = 0; for ( int i = 0; i < 4; i++ ) { switch ( i ) { default: if ( i == 1 ) continue; if ( i == 2 ) break; r += 10; break; } r++; }", "r"),
        (Value + " var r = 0; switch ( o ) { case int i: r = i; break; case string s: r = s.Length; break; default: r = -1; break; }", "r"), (Value + " var r = 0; switch ( n ) { case int i when i > 9: r = 1; break; case int i when i > 3: r = i; break; default: r = -1; break; }", "r"), (Value + " var r = 0; switch ( z ) { case null: r = 1; break; case string s: r = 2; break; }", "r"), (Value + " var r = 0; switch ( o ) { case string { Length: 3 } s: r = s.Length; break; case string: r = 9; break; }", "r"),
        ("int x = 5; var r = 0; switch ( x ) { case < 3: r = 1; break; case > 3 and < 9: r = 2; break; default: r = 3; break; }", "r"), ("int x = 5; var r = 0; switch ( x ) { case 1 or 5: r = 1; break; default: r = 3; break; }", "r"), ("int x = 5; var r = 0; switch ( x ) { case 1: case > 3: r = 1; break; default: r = 3; break; }", "r"), ("int x = 5; var r = 0; switch ( x ) { case 1: r = 7; break; case > 9: case > 8: default: r = 3; break; }", "r"), ("int x = 5; var r = 0; switch ( x ) { case 5 when r > 0: r = 7; break; case 5: r = 3; break; }", "r"),
        ("int x = 5; var r = 0; switch ( x ) { case > 3: if ( r == 0 ) break; r = 7; break; default: r = 3; break; }", "r"), ("var t = 0; for ( int i = 0; i < 5; i++ ) { switch ( i ) { case > 3: continue; case var k when k % 2 == 0: t += k; break; default: t += 10; break; } t += 100; }", "t"), ("var t = \"\"; foreach ( var v in new object[] { 1, \"a\", null, 2.5 } ) { switch ( v ) { case int i: t += i; break; case string s: t += s; break; case null: t += \"-\"; break; case var other: t += other; break; } }", "t"),
        ("object v = 5; var r = 0; switch ( v ) { case 5: r = 1; break; case \"a\": r = 2; break; }", "r"), ("object v = \"a\"; var r = 0; switch ( v ) { case 5: r = 1; break; case \"a\": r = 2; break; }", "r"), ("int x = 5; int y = 0; switch ( x ) { case > 3: { int z = x; y = z; } break; }", "y"), ("int i = 0; var r = 0; switch ( i++ ) { case > 3: r = 1; break; case 1: r = 2; break; case < 1: r = 3; break; }", "r * 10 + i"),
    ];

    // A variable without a value has to be given one before C# lets it be read

    public static readonly (string Setup, string Result)[] Declarations =
    [
        ("int x, y; x = 1; y = 2;", "x + y"), ("int x, y = 2; x = 1;", "x + y"), ("int x = 1, y; y = 2;", "x + y"), ("int x, y, z; x = 1; y = 2; z = 3;", "x * 100 + y * 10 + z"), ("int x , y ; x = y = 4;", "x + y"),
        ("string a, b; a = \"q\"; b = a + \"r\";", "a + b"), ("int? a, b; a = 1; b = null;", "a ?? b"), ("int[] a, b; a = new int[] { 1 }; b = a;", "b.Length"), ("int[] a, b = { 1, 2 }; a = b;", "a.Length"), ("int[,] a, b; a = new int[2, 3]; b = a;", "b.Length"),
        ("List<int> a, b; a = new List<int> { 1 }; b = a;", "b.Count"), ("Dictionary<string, int> a, b; a = new Dictionary<string, int>(); b = a;", "b.Count"), ("System.IO.MemoryStream a, b; a = null; b = a;", "b == null"), ("long a, b = 5; a = b;", "a + b"),
        ("Func<int, int> f, g; f = x => x + 1; g = f;", "g( 1 )"), ("var t = 0; { int x, y; x = 1; y = 2; t = x + y; }", "t"), ("var t = 0; for ( int i = 0, n; i < 3; i++ ) { n = i; t += n; }", "t"), ("Func<int> f = () => { int x, y; x = 1; y = 2; return x + y; };", "f()"),
        ("int a = 1; int b = 5; int c = 3;", "Math.Max( a < b ? 1 : 0, c )"), ("int.TryParse( \"5\", out int n );", "n"), ("Func<int, int, int> f = ( int x, int y ) => x + y;", "f( 1, 2 )"), ("const int a = 1, b = 2;", "a + b"),
    ];

    public static readonly (string Setup, string Result)[] Catches =
    [
        ("var r = 0; try { throw new Exception(); } catch { r = 5; }", "r"), ("var r = 0; try { r = 1; } catch { r = 5; }", "r"), ("var r = 0; try { throw new Exception(); } catch { r = 5; } finally { r += 1; }", "r"),
        ("var r = 0; try { throw new ArgumentException(); } catch ( InvalidOperationException ) { r = 1; } catch { r = 2; }", "r"), ("var r = 0; try { throw new InvalidOperationException(); } catch ( InvalidOperationException ) { r = 1; } catch { r = 2; }", "r"),
        ("var r = 0; try { try { throw new ArgumentException( \"abc\" ); } catch { r = 1; throw; } } catch ( ArgumentException e ) { r += e.Message.Length; }", "r"), ("var r = 0; for ( var i = 0; i < 5; i++ ) { try { if ( i == 3 ) break; throw new Exception(); } catch { continue; } }", "r"),
        ("Func<int> f = () => { try { throw new Exception(); } catch { return 5; } };", "f()"),

        ("var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) when ( e.Message == \"abc\" ) { r = e.Message.Length; }", "r"), ("var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) when ( e.Message == \"x\" ) { r = 1; } catch ( Exception ) { r = 2; }", "r"),
        ("var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) when ( e.Message == \"x\" ) { r = 1; } catch { r = 2; }", "r"), ("var r = 0; Func<int> f = () => { try { throw new ArgumentException(); } catch ( Exception ) when ( r == 1 ) { return 1; } };", "f()"),
        ("var r = 0; var n = 7; try { throw new Exception(); } catch ( Exception ) when ( n > 5 ) { r = n; }", "r"), ("var r = 0; var n = 7; try { throw new Exception(); } catch when ( n > 9 ) { r = 1; } catch when ( n > 5 ) { r = 2; }", "r"),
        ("var r = 0; try { throw new ArgumentException( \"abc\" ); } catch ( InvalidOperationException e ) when ( e.Message.Length > 0 ) { r = 1; } catch ( ArgumentException e ) when ( e.Message.Length == 3 && r == 0 ) { r = 2; } finally { r += 10; }", "r"),
        ("var r = 0; try { throw new Exception( \"a\", new ArgumentException( \"abc\" ) ); } catch ( Exception e ) when ( e.InnerException is ArgumentException inner ) { r = inner.Message.Length; }", "r"), ("var r = 0; try { throw new Exception( \"a\", new ArgumentException( \"abc\" ) ); } catch ( Exception e ) when ( e.InnerException is ArgumentException { Message: { Length: 3 } } ) { r = 3; }", "r"),
        ("var r = 0; try { throw new Exception( \"12\" ); } catch ( Exception e ) when ( int.TryParse( e.Message, out var n ) ) { r = n; }", "r"), ("var r = 0; string s = null; try { throw new Exception(); } catch ( Exception ) when ( s.Length > 0 ) { r = 1; } catch { r = 2; }", "r"),
        ("var log = \"\"; Func<string, bool> say = s => { log += s; return true; }; try { try { throw new Exception(); } finally { say( \"finally \" ); } } catch when ( say( \"when \" ) ) { say( \"catch\" ); }", "log"),
        ("var r = 0; for ( var i = 0; i < 4; i++ ) { try { throw new Exception(); } catch when ( i % 2 == 0 ) { r += 1; } catch { r += 10; } }", "r"), ("var e = 5; try { throw new Exception( \"abc\" ); } catch ( Exception x ) when ( x.Message.Length < e ) { e = x.Message.Length; }", "e"),
        ("var t = 0; foreach ( var s in new[] { \"1\", \"x\", \"3\" } ) { try { t += int.Parse( s ); } catch ( FormatException ) when ( t > 0 ) { t += 100; } }", "t"), ("var r = 0; try { try { throw new ArgumentException(); } catch ( ArgumentException ) when ( false ) { r = 1; } } catch ( Exception ) { r = 2; }", "r"),
        ("var r = 0; try { throw new Exception( \"a\", new Exception( \"b\" ) ); } catch ( Exception e ) when ( e.InnerException is { Message: var a } ) { r = a.Length; } catch ( Exception e ) when ( e.Message is string a ) { r = 10 + a.Length; }", "r"), ("var e = 1; try { throw new Exception( \"abc\" ); } catch ( Exception x ) when ( x.Message.Length == 3 ) { e += x.Message.Length; }", "e"),
        ("Func<int, string> f = n => { try { if ( n == 1 ) throw new ArgumentException(); if ( n == 2 ) throw new InvalidOperationException(); return \"none\"; } catch ( ArgumentException ) when ( n > 5 ) { return \"no\"; } catch ( ArgumentException ) { return \"argument\"; } catch { return \"other\"; } };", "f( 0 ) + f( 1 ) + f( 2 )"),
        ("var l = new List<int>(); Action<int> add = n => { try { if ( n % 2 == 0 ) throw new Exception(); l.Add( n ); } catch when ( n > 2 ) { l.Add( -n ); } catch { l.Add( 0 ); } }; for ( var i = 1; i < 5; i++ ) add( i );", "l"),
        ("var r = 0; try { try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( e.Message == \"a\" ) { throw new ArgumentException( \"b\", e ); } } catch ( ArgumentException e ) when ( e.InnerException != null ) { r = 5; }", "r"), ("var r = 0; try { throw new Exception(); } catch when ( r == 0 ) { r = 1; } finally { r += 5; }", "r"),
    ];

    public static readonly (string Setup, string Result)[] ForEachConversions =
    [
        // A number to another number, also one that doesn't fit

        ("var l = new List<int>(); foreach ( int x in new uint[] { 1, 4000000000 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new List<uint> { 1, 4000000000 } ) { l.Add( x ); }", "l"),
        ("var l = new List<uint>(); foreach ( uint x in new[] { 1, -1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<uint>(); foreach ( uint x in new List<int> { 1, -1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<byte>(); foreach ( byte x in new[] { 1, 300, -1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<sbyte>(); foreach ( sbyte x in new byte[] { 1, 200 } ) { l.Add( x ); }", "l"),
        ("var l = new List<byte>(); foreach ( byte x in new sbyte[] { 1, -1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<short>(); foreach ( short x in new ushort[] { 1, 65535 } ) { l.Add( x ); }", "l"),
        ("var l = new List<ushort>(); foreach ( ushort x in new short[] { 1, -1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<long>(); foreach ( long x in new[] { 1, -1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<ulong>(); foreach ( ulong x in new[] { 1, -1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<long>(); foreach ( long x in new uint[] { 4000000000 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new long[] { 1, 5000000000 } ) { l.Add( x ); }", "l"),
        ("var l = new List<ulong>(); foreach ( ulong x in new long[] { -1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<long>(); foreach ( long x in new ulong[] { 1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new[] { 1.9, -1.9 } ) { l.Add( x ); }", "l"),
        ("var l = new List<double>(); foreach ( double x in new[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<float>(); foreach ( float x in new[] { 1.5, 2.25 } ) { l.Add( x ); }", "l"),
        ("var l = new List<double>(); foreach ( double x in new[] { 1.5f, 2.25f } ) { l.Add( x ); }", "l"),
        ("var l = new List<decimal>(); foreach ( decimal x in new[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new[] { 1.9m, 2.1m } ) { l.Add( x ); }", "l"),
        ("var l = new List<double>(); foreach ( double x in new[] { 1.5m } ) { l.Add( x ); }", "l"),
        ("var l = new List<char>(); foreach ( char x in new[] { 65, 66 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new[] { 'A', 'B' } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in \"AB\" ) { l.Add( x ); }", "l"),

        // Enums and nullable types

        ("var l = new List<DayOfWeek>(); foreach ( DayOfWeek x in new[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new[] { DayOfWeek.Monday, DayOfWeek.Friday } ) { l.Add( x ); }", "l"),
        ("var l = new List<DayOfWeek>(); foreach ( DayOfWeek x in new object[] { DayOfWeek.Monday } ) { l.Add( x ); }", "l"),
        ("var l = new List<int?>(); foreach ( int? x in new[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<long?>(); foreach ( long? x in new[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new int?[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new int?[] { 1, null } ) { l.Add( x ); }", "l"),
        ("var l = new List<long?>(); foreach ( long? x in new int?[] { 1, null } ) { l.Add( x ); }", "l"),
        ("var l = new List<int?>(); foreach ( int? x in new object[] { 1, null } ) { l.Add( x ); }", "l"),
        ("var l = new List<int?>(); foreach ( int? x in new uint?[] { 1, null, 4000000000 } ) { l.Add( x ); }", "l"),

        // To and from object, a base class or an interface

        ("var l = new List<object>(); foreach ( object x in new uint[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new object[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new object[] { 1, 2u } ) { l.Add( x ); }", "l"),
        ("var l = new List<long>(); foreach ( long x in new object[] { 1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<string>(); foreach ( string x in new object[] { \"a\", null } ) { l.Add( x ); }", "l"),
        ("var l = new List<string>(); foreach ( string x in new object[] { \"a\", 1 } ) { l.Add( x ); }", "l"),
        ("var l = new List<IComparable>(); foreach ( IComparable x in new[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<IComparable>(); foreach ( IComparable x in new[] { \"a\", \"b\" } ) { l.Add( x ); }", "l"),
        ("var l = new List<string>(); foreach ( string x in new IComparable[] { \"a\", \"b\" } ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( int x in new IComparable[] { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<string>(); foreach ( ArgumentException x in new Exception[] { new ArgumentException( \"a\" ) } ) { l.Add( x.Message ); }", "l"),
        ("var l = new List<string>(); foreach ( ArgumentException x in new Exception[] { new Exception( \"a\" ) } ) { l.Add( x.Message ); }", "l"),
        ("var l = new List<string>(); foreach ( Exception x in new[] { new ArgumentException( \"a\" ) } ) { l.Add( x.Message ); }", "l"),

        // A conversion of the type itself

        ("var l = new List<decimal>(); foreach ( decimal x in new[] { new Money( 1.5m ), new Money( 2 ) } ) { l.Add( x ); }", "l"),
        ("var l = new List<decimal>(); foreach ( Money x in new[] { 1.5m, 2m } ) { l.Add( x.Amount ); }", "l"),
        ("var l = new List<decimal>(); foreach ( Money? x in new[] { 1.5m } ) { l.Add( x.Value.Amount ); }", "l"),

        // Collections of other kinds

        ("var l = new List<int>(); foreach ( int x in new System.Collections.ArrayList { 1, 2 } ) { l.Add( x ); }", "l"),
        ("var l = new List<string>(); foreach ( string x in new System.Collections.ArrayList { \"a\", \"b\" } ) { l.Add( x ); }", "l"),
        ("var l = new List<long>(); foreach ( long x in new System.Collections.ArrayList { 1 } ) { l.Add( x ); }", "l"),
        ("IEnumerable<uint> a = new uint[] { 1, 4000000000 }; var l = new List<int>(); foreach ( int x in a ) { l.Add( x ); }", "l"),
        ("IEnumerable<int> a = new[] { 1, 2 }.Where( v => v > 1 ); var l = new List<long>(); foreach ( long x in a ) { l.Add( x ); }", "l"),
        ("var a = new uint[2, 2]; a[1, 1] = 4000000000; var l = new List<int>(); foreach ( int x in a ) { l.Add( x ); }", "l"),
        ("uint[][] b = new[] { new uint[] { 1, 4000000000 } }; var a = b[0]; var l = new List<int>(); foreach ( int x in a ) { l.Add( x ); }", "l"),
        ("var l = new List<long>(); foreach ( long x in new HashSet<int> { 5 } ) { l.Add( x ); }", "l"),
        ("var l = new List<long>(); foreach ( long x in new Dictionary<int, int> { [1] = 2 }.Values ) { l.Add( x ); }", "l"),
        ("var l = new List<int>(); foreach ( KeyValuePair<int, int> x in new Dictionary<int, int> { [1] = 2 } ) { l.Add( x.Key + x.Value ); }", "l"),

        // An array can be seen as an array of another type

        ("object[] a = new[] { \"a\" }; var l = new List<string>(); foreach ( string x in a ) { l.Add( x ); }", "l"),
        ("var a = (int[]) (object) new[] { DayOfWeek.Monday }; var l = new List<int>(); foreach ( var x in a ) { l.Add( x ); }", "l"),

        // break, continue and a lambda with the converted item

        ("var l = new List<int>(); foreach ( int x in new uint[] { 1, 2, 3, 4 } ) { if ( x == 2 ) continue; if ( x == 4 ) break; l.Add( x ); }", "l"),
        ("var l = new List<Func<int>>(); foreach ( int x in new uint[] { 1, 2, 3 } ) { l.Add( () => x ); }", "l.Select( f => f() ).ToList()"),
        ("var t = 0; foreach ( int x in new uint[] { 1, 2, 3 } ) { foreach ( long y in new[] { x, 10 } ) t += (int) y; }", "t"),
    ];

    // .NET lets an array of int go where one of uint is asked for. Its items are still int.

    public static readonly (string Setup, string Result)[] ForEachOtherArrays =
    [
        ("var a = (uint[]) (object) new[] { 1, -1 }; var l = new List<uint>(); foreach ( uint x in a ) { l.Add( x ); }", "l"),
        ("var a = (uint[]) (object) new[] { 1, -1 }; var l = new List<uint>(); foreach ( var x in a ) { l.Add( x ); }", "l"),
        ("var a = (uint[]) (object) new[] { 1, -1 }; var l = new List<int>(); foreach ( int x in a ) { l.Add( x ); }", "l"),
        ("var a = (uint[]) (object) new[] { 1, -1 }; var l = new List<long>(); foreach ( long x in a ) { l.Add( x ); }", "l"),
        ("var a = (uint[]) (object) new[] { 1, -1 }; var l = new List<object>(); foreach ( object x in a ) { l.Add( x ); }", "l"),
        ("var a = (uint[]) (object) new[] { 1, -1 }; var l = new List<uint?>(); foreach ( uint? x in a ) { l.Add( x ); }", "l"),
        ("var a = (int[]) (object) new uint[] { 1, 4000000000 }; var l = new List<int>(); foreach ( int x in a ) { l.Add( x ); }", "l"),
        ("var a = (sbyte[]) (object) new byte[] { 1, 200 }; var l = new List<sbyte>(); foreach ( sbyte x in a ) { l.Add( x ); }", "l"),
        ("var a = (byte[]) (object) new sbyte[] { 1, -1 }; var l = new List<byte>(); foreach ( byte x in a ) { l.Add( x ); }", "l"),
        ("var a = (IEnumerable<uint>) (object) new[] { 1, -1 }; var l = new List<uint>(); foreach ( uint x in a ) { l.Add( x ); }", "l"),
        ("var a = (IList<uint>) (object) new[] { 1, -1 }; var l = new List<uint>(); foreach ( var x in a ) { l.Add( x ); }", "l"),
        ("var a = (IReadOnlyList<uint>) (object) new[] { 1, -1 }; var l = new List<int>(); foreach ( int x in a ) { l.Add( x ); }", "l"),
        ("var a = (int[]) (object) new[] { DayOfWeek.Monday, DayOfWeek.Friday }; var l = new List<int>(); foreach ( int x in a ) { l.Add( x ); }", "l"),
        ("var a = (DayOfWeek[]) (object) new[] { 1, 5 }; var l = new List<DayOfWeek>(); foreach ( var x in a ) { l.Add( x ); }", "l"),
        ("var a = (IEnumerable<int>) (object) new[] { DayOfWeek.Friday }; var l = new List<int>(); foreach ( int x in a ) { l.Add( x ); }", "l"),
        ("var a = (uint[]) (object) new int[0]; var l = new List<uint>(); foreach ( uint x in a ) { l.Add( x ); }", "l"),
        ("IEnumerable<uint> a = new List<uint> { 1, 2 }; var l = new List<uint>(); foreach ( uint x in a ) { l.Add( x ); }", "l"),
        ("IEnumerable<int> a = new[] { 1, 2, 3 }.Where( n => n > 1 ); var l = new List<long>(); foreach ( long x in a ) { l.Add( x ); }", "l"),
        ("var a = (uint[,]) (object) new int[2, 2]; var n = 0; foreach ( uint x in a ) { n++; }", "n"),
        ("var a = new int[2, 2]; a[1, 0] = 5; var l = new List<long>(); foreach ( long x in a ) { l.Add( x ); }", "l"),
        ("var a = new int[2, 2]; a[1, 0] = 5; var l = new List<int>(); foreach ( var x in a ) { l.Add( x ); }", "l"),
        ("var a = (uint[]) (object) new[] { 1, 2, 3, 4 }; var l = new List<uint>(); foreach ( var x in a ) { if ( x == 2 ) continue; if ( x == 4 ) break; l.Add( x ); }", "l"),
    ];

    public static readonly (string Setup, string Result)[] NumberSteps =
    [
        // A cast: the number first becomes the one that the operator takes

        ("", "( (Money) 1 ).Amount"), ("var i = 3;", "( (Money) i ).Amount"), ("", "( (Money) 5L ).Amount"), ("byte b = 7;", "( (Money) b ).Amount"), ("", "( (Money) 1.5m ).Amount"), ("", "( (Money) 'a' ).Amount"),
        ("var m = new Money( 5.7m );", "(int) m"), ("var m = new Money( 5.7m );", "(byte) m"), ("var m = new Money( 5.7m );", "(decimal) m"), ("var m = new Money( 5000000000m );", "(long) m"), ("var m = new Money( 65m );", "(char) m"),
        ("", "( (Money?) 1 ).Value.Amount"), ("int? i = 4;", "( (Money?) i ).Value.Amount"), ("int? i = null;", "( (Money?) i ).HasValue"), ("Money? m = new Money( 5.7m );", "(int?) m"), ("Money? m = null;", "(int?) m"), ("Money? m = new Money( 5.7m );", "(int) m"),
        ("var w = new Weight( 5 );", "(byte) w"), ("var w = new Weight( 5 );", "(double) w"), ("", "( (Weight) 1 ).Value"), ("", "( (Weight) 2.9 ).Value"), ("", "( (Weight) 2.9m ).Value"), ("uint u = 4000000000;", "( (Weight) u ).Value"),
        ("var i = 1;", "( (Money) ( i + 2 ) ).Amount"), ("var i = 1;", "( (Money) i ).Amount + ( (Money) 2 ).Amount"),

        // Without a cast, only a step that loses nothing

        ("Weight w = 1;", "w.Value"), ("var i = 3; Weight w = i;", "w.Value"), ("byte b = 7; Weight w = b;", "w.Value"), ("Weight w = 5L;", "w.Value"), ("Weight w = 'a';", "w.Value"), ("Weight? w = 1;", "w.Value.Value"), ("Weight w; w = 2;", "w.Value"), ("const int k = 6; Weight w = k;", "w.Value"),
        ("var w = new Weight( 5 ); long x = w;", "x"), ("var w = new Weight( 5 ); double x = w;", "x"), ("var w = new Weight( 5 ); decimal x = w;", "x"), ("var w = new Weight( 5 ); int x = w;", "x"), ("var w = new Weight( 5 ); long? x = w;", "x"), ("var w = new Weight( 5 ); long x; x = w;", "x"),
        ("var a = new Weight[] { 1, 2L, (byte) 3 };", "a.Select( w => w.Value ).ToList()"), ("var a = new Weight[2]; a[1] = 4;", "a[1].Value"), ("var l = new List<Weight> { 1, 2 };", "l.Select( w => w.Value ).ToList()"), ("var d = new Dictionary<string, Weight>(); d[\"a\"] = 4;", "d[\"a\"].Value"),
        ("var s = new Scale { Load = 5 };", "s.Load.Value"), ("var s = new Scale(); s.Load = 6;", "s.Load.Value"), ("(Weight, long) t = ( 1, new Weight( 2 ) );", "t.Item1.Value + t.Item2"), ("Weight a = 1, b = 2;", "a.Value + b.Value"),
        ("Weight F( int x ) { return x; }", "F( 3 ).Value"), ("Weight F( int x ) => x;", "F( 3 ).Value"), ("long F( Weight w ) => w;", "F( 3 )"), ("Func<Weight> f = () => 5;", "f().Value"), ("Func<int, Weight> f = x => x;", "f( 5 ).Value"), ("Func<Weight, long> f = w => w;", "f( 5 )"),
        ("var t = 0L; foreach ( Weight w in new[] { 1, 2 } ) t += w.Value;", "t"), ("var t = 0m; foreach ( Money m in new[] { 1, 2 } ) t += m.Amount;", "t"), ("var t = 0L; foreach ( long x in new[] { new Weight( 1 ), new Weight( 2 ) } ) t += x;", "t"), ("var x = 3;", "( x > 2 ? (Weight) x : new Weight( 9 ) ).Value"),

        // An argument is like an assignment

        ("", "Scale.Weigh( 3 )"), ("byte b = 4;", "Scale.Weigh( b )"), ("", "Scale.Weigh( 5L )"), ("", "Scale.Total( 1, 2, 3 )"), ("var i = 1;", "Scale.Total( i, 2L )"), ("", "new Scale( 7 ).Load.Value"), ("", "new Scale().Add( 7 )"), ("", "Scale.Long( new Weight( 5 ) )"), ("", "Scale.Named( second: 1, first: 2 )"),

        ("", "new[] { 1, 2 }.Select( x => Scale.Weigh( x ) ).ToList()"), ("", "Scale.OnInt( x => Scale.Weigh( x ) )"), ("", "Scale.OnInt( x => { Weight w = x; return w; } )"), ("", "Scale.OnInt( x => new Scale( x ).Load )"), ("Func<int, Func<int, long>> f = x => y => Scale.Weigh( x ) + Scale.Weigh( y );", "f( 1 )( 2 )"),
        ("", "Scale.Give( () => 5 )"), ("var i = 3;", "Scale.Give( () => { if ( i > 2 ) return 1; return 2L; } )"), ("var i = 3;", "Scale.Weigh( i > 2 ? 1 : 2 )"), ("Weight Pick( int x ) { if ( x > 2 ) return 1; return 2L; }", "Pick( 3 ).Value"), ("var d = new Dictionary<string, Weight> { [\"a\"] = 1, [\"b\"] = 2L };", "d[\"b\"].Value"), ("var d = new Dictionary<string, Weight> { { \"a\", 1 } };", "d[\"a\"].Value"), ("var d = new Dictionary<Weight, string>(); d[4] = \"a\";", "d[4]"),
        ("var o = new { Load = new Weight( 1 ) }; var n = o with { Load = 7 };", "n.Load.Value"),

        // An operand is like an argument of the operator

        ("var p = new Price( 2.5m );", "( p + 1 ).Amount"), ("var p = new Price( 2.5m );", "( 1 + p ).Amount"), ("var p = new Price( 2.5m ); var i = 3; byte b = 4;", "( p + i + b ).Amount"), ("var p = new Price( 2.5m );", "p > 1"), ("var p = new Price( 2.5m );", "2L <= p"), ("var p = new Price( 1m );", "p == 1"), ("var p = new Price( 1m );", "p != 1"),
        ("var p = new Price( 2.5m ); p += 1;", "p.Amount"), ("Price? p = new Price( 2.5m );", "( p + 1 ).Value.Amount"), ("Price? p = null;", "( p + 1 ).HasValue"), ("var p = new Price( 2.5m ); int? i = null;", "( p + i ).HasValue"), ("Price? p = null;", "( p ?? 5 ).Amount"), ("Price? p = new Price( 2.5m );", "( p ?? 5 ).Amount"), ("var t = 5L; t += new Weight( 3 );", "t"), ("var t = 5.5; t *= new Weight( 3 );", "t"),

        // What can be missing takes the same way

        ("decimal? d = 1m; Price? p = d;", "p.Value.Amount"), ("decimal? d = null; Price? p = d;", "p.HasValue"), ("int? i = 1; Price? p = i;", "p.Value.Amount"), ("int? i = null; Price? p = i;", "p.HasValue"), ("var p = new Price( 2.5m ); decimal? d = 1m;", "( p + d ).Value.Amount"), ("var p = new Price( 2.5m ); int? i = 1;", "( p + i ).Value.Amount"),
        ("Weight? w = new Weight( 4 ); int? i = w;", "i"), ("Weight? w = null; int? i = w;", "i"), ("Weight? w = new Weight( 4 ); long? i = w;", "i"), ("Weight? w = null; long? i = w;", "i"), ("int? i = 4;", "Scale.Maybe( i )"), ("int? i = null;", "Scale.Maybe( i )"),

        // The nearest number wins, whatever the order of the operators

        ("", "( (Grade) 1 ).Way"), ("byte b = 1;", "( (Grade) b ).Way"), ("", "( (Grade) 1u ).Way"), ("", "( (Grade) 1L ).Way"), ("", "( (Grade) 1UL ).Way"), ("Grade g = 1;", "g.Way"), ("Grade g = 1u;", "g.Way"), ("Grade g = (short) 1;", "g.Way"), ("Grade g = 1UL;", "g.Way"),
        ("var g = new Grade( \"\" );", "(int) g"), ("var g = new Grade( \"\" );", "(long) g"), ("var g = new Grade( \"\" );", "(short) g"), ("var g = new Grade( \"\" );", "(double) g"), ("var g = new Grade( \"\" ); long x = g;", "x"), ("var g = new Grade( \"\" ); double x = g;", "x"),
    ];

    public static readonly (string Setup, string Result)[] NativeNumbers =
    [
        ("", "typeof( nint )"), ("", "typeof( nuint? )"), ("", "typeof( List<nint> )"), ("", "default( nint )"), ("nint n = 5;", "n"), ("nuint n = 5;", "n"), ("byte b = 5; nint n = b;", "n"), ("byte b = 5; nuint n = b;", "n"), ("uint u = 5; nuint n = u;", "n"), ("char c = 'a'; nuint n = c;", "n"), ("const int k = 6; nuint n = k;", "n"), ("nint n = -5;", "n"), ("nint n = 1 + 2;", "n"),
        ("nint n = 5; long x = n;", "x"), ("nint n = 5; double x = n;", "x"), ("nint n = 5; decimal x = n;", "x"), ("nuint n = 5; ulong x = n;", "x"), ("nuint n = 5; float x = n;", "x"), ("nint? n = 5;", "n"), ("nint? n = null;", "n == null"), ("int? i = 5; nint? n = i;", "n"), ("int? i = null; nint? n = i;", "n.HasValue"), ("nint? n = 5; long? x = n;", "x"), ("nint? n = null; long? x = n;", "x"),
        ("", "(nint) 5"), ("", "(nint) 5L"), ("", "(nint) 5.5"), ("", "(nuint) 5"), ("nint n = 5;", "(int) n"), ("nint n = 300;", "(byte) n"), ("nint n = 5;", "(long) n"), ("nint n = 5;", "(double) n"), ("nuint n = 5;", "(uint) n"), ("nuint n = 5;", "(int) n"), ("object o = (nint) 5;", "(nint) o"), ("object o = (nint) 5;", "o is nint"), ("object o = 5;", "o is nint"), ("object o = (nint) 5;", "o is IntPtr"),
        ("nint n = 5;", "n + 1"), ("nint n = 5;", "n - 1"), ("nint n = 5; n += 2;", "n"), ("nint n = 5; nint m = 5;", "n == m"), ("nint n = 5;", "n == 5"), ("nint n = 5;", "n != 5"), ("nint n = 5;", "n.ToString()"), ("var a = new nint[] { 1, 2 };", "a.Length"), ("var l = new List<nint> { 1, 2 };", "l.Count"), ("nint F( int x ) => x;", "F( 5 )"), ("long F( nint x ) => x;", "F( 5 )"), ("Func<nint, long> f = x => x;", "f( 5 )"), ("var nint = 5;", "nint + 1"), ("var nint = 5;", "( nint ) + 1"), ("var nuint = 5; nuint += 2;", "nuint * 2"),

        ("nint n = 7;", "n * 2"), ("nint n = 7;", "n / 2"), ("nint n = 7;", "n % 2"), ("nint n = 7;", "n & 2"), ("nint n = 7;", "n | 2"), ("nint n = 7;", "n ^ 2"), ("nint n = 7;", "n << 2"), ("nint n = 7;", "n >> 2"), ("nint n = 7;", "n >>> 2"), ("nint n = 7;", "n < 9"), ("nint n = 7;", "n <= 9"), ("nint n = 7;", "n > 9"), ("nint n = 7;", "n >= 9"), ("nint n = 7;", "-n"), ("nint n = 7;", "+n"), ("nint n = 7;", "~n"), ("nint n = -7;", "n >> 1"), ("nint n = -7;", "n >>> 1"), ("nint n = -7;", "n / 2"), ("nint n = -7;", "n % 2"),
        ("nint n = 7;", "2 * n"), ("nint n = 7;", "2 - n"), ("nint n = 7;", "n * n"), ("nint n = 7;", "n - n"), ("nint n = 7;", "n < n"), ("nint n = 7;", "n + 5L"), ("nint n = 7; uint u = 2;", "n * u"), ("nint n = 7; byte b = 2;", "n * b"), ("nint n = 7; char c = 'a';", "n + c"), ("nint n = 7;", "n * 2.5"), ("nint n = 7;", "n * 2.5f"), ("nint n = 7;", "n * 2.5m"), ("nint n = 7;", "n < 7.5"), ("nint n = 7;", "n == 7L"), ("nint n = 7;", "( n + 1 ) * 2 - n / 3"),
        ("nuint n = 7;", "n + 2"), ("nuint n = 7;", "n - 2"), ("nuint n = 7;", "n * 2"), ("nuint n = 7;", "n / 2"), ("nuint n = 7;", "n % 2"), ("nuint n = 7;", "n & 2"), ("nuint n = 7;", "n | 2"), ("nuint n = 7;", "n ^ 2"), ("nuint n = 7;", "n << 2"), ("nuint n = 7;", "n >> 2"), ("nuint n = 7;", "n >>> 2"), ("nuint n = 7;", "n < 2"), ("nuint n = 7;", "n > 2"), ("nuint n = 7;", "n == 2"), ("nuint n = 7;", "n != 2"), ("nuint n = 7;", "~n"), ("nuint n = 7;", "+n"), ("nuint n = 7; uint u = 2;", "n * u"), ("nuint n = 7; ulong u = 2;", "n * u"), ("nuint n = 7;", "n * n"), ("nuint n = 7;", "n * 2.5"), ("nuint n = 7;", "n - 8"),
        ("nint n = 7; n++;", "n"), ("nint n = 7; n--;", "n"), ("nint n = 7; ++n;", "n"), ("nint n = 7; --n;", "n"), ("nint n = 7; n += 2;", "n"), ("nint n = 7; n -= 2;", "n"), ("nint n = 7; n *= 2;", "n"), ("nint n = 7; n /= 2;", "n"), ("nint n = 7; n %= 4;", "n"), ("nint n = 7; n &= 3;", "n"), ("nint n = 7; n |= 8;", "n"), ("nint n = 7; n ^= 1;", "n"), ("nint n = 7; n <<= 2;", "n"), ("nint n = 7; n >>= 1;", "n"), ("nint n = 7; n >>>= 1;", "n"), ("nuint n = 7; n++;", "n"), ("nuint n = 7; n--;", "n"), ("nuint n = 7; ++n;", "n"), ("nuint n = 7; --n;", "n"), ("nuint n = 7; n += 2;", "n"), ("nuint n = 7; n -= 2;", "n"), ("nuint n = 7; n *= 2;", "n"), ("nuint n = 7; n /= 2;", "n"), ("nuint n = 7; n %= 4;", "n"), ("nuint n = 7; n &= 3;", "n"), ("nuint n = 7; n |= 8;", "n"), ("nuint n = 7; n ^= 1;", "n"), ("nuint n = 7; n <<= 2;", "n"), ("nuint n = 7; n >>= 1;", "n"), ("nuint n = 7; n >>>= 1;", "n"), ("nint n = 7;", "n++"), ("nint n = 7;", "++n"), ("nint n = 7;", "n-- + n"), ("nint n = 7; byte b = 2; n += b;", "n"), ("nint n = 7; long x = 1; x += n;", "x"), ("nint n = 7; double x = 1.5; x *= n;", "x"), ("var a = new nint[] { 1, 2 }; a[1]++; a[0] += 5;", "a[0] * a[1]"), ("var i = 0; var a = new nint[] { 1, 2 }; a[i++] *= 5;", "a[0] + i"),
        ("nint? n = 7;", "n * 2"), ("nint? n = null;", "n * 2"), ("nint? n = 7;", "-n"), ("nint? n = null;", "-n"), ("nint? n = 7;", "n < 9"), ("nint? n = null;", "n < 9"), ("nint? n = null;", "n == null"), ("nint? n = 7;", "n == 7"), ("nint? n = null;", "n != 7"), ("nint? n = 7;", "n + 5L"), ("nint? n = 7; n++;", "n"), ("nint? n = null; n++;", "n"), ("nint? n = 7; n += 2;", "n"), ("nint? n = null; n *= 2;", "n"), ("nint n = 7; int? i = null;", "n + i"), ("nint n = 7; int? i = 2;", "n * i"), ("nint? n = null;", "n ?? 5"), ("nint? n = 7;", "n << 1"), ("nint? n = null;", "~n"), ("nuint? n = 7;", "n * 2"),
        ("var t = 0L; for ( nint i = 0; i < 5; i++ ) t += i;", "t"), ("nint n = 7;", "n is > 5 and < 9"), ("nint n = 7;", "n is 7"), ("nint n = 7;", "n switch { < 5 => 1, 7 => 2, _ => 3 }"), ("nint n = 7; var x = 0; switch ( n ) { case 7: x = 1; break; default: x = 2; break; }", "x"), ("var a = new[] { 1, 2, 3 }; nint i = 1;", "a[i]"), ("var a = new[] { 1, 2, 3 }; nuint i = 2; a[i] = 9;", "a[2]"), ("nint n = 3;", "new int[n].Length"), ("nint n = 7;", "n > 5 ? n : 1"), ("Func<nint, nint> f = x => x * 2 + 1;", "f( 3 )"), ("", "new[] { 1, 2, 3 }.Select( x => (nint) x * 2 ).ToList()"), ("nint n = 7;", "checked( n * 2 )"), ("var n = nint.MaxValue; n++;", "n == nint.MinValue"), ("var n = nint.MaxValue;", "n * 2"), ("nint n = 7;", "$\"{n * 2}\""), ("nint n = 7; string s = \"a\"; s += n;", "s"), ("nint n = 7;", "\"a\" + n"), ("nint n = 7;", "( n * 2 ).GetType() == typeof( nint )"),

        ("nint n = 5;", "(DayOfWeek) n"), ("", "(nint) DayOfWeek.Friday"), ("nint n = 5;", "(nuint) n"), ("nuint n = 5;", "(nint) n"), ("nint n = -4;", "(nuint) n"), ("nint n = -4;", "(ulong) n"), ("nint n = unchecked( (nint) 5000000000 );", "(int) n"), ("nint n = unchecked( (nint) 5000000000 );", "checked( (int) n )"), ("nint n = -4;", "checked( (nuint) n )"), ("nint n = -4;", "(uint) n"), ("nint n = 5;", "(char) n"), ("nint n = 5;", "(decimal) n"), ("", "(nint) 5m"), ("var d = -5.5;", "(nint) d"), ("var c = 'a';", "(nint) c"), ("nint? n = 5;", "(int) n"), ("nint? n = null;", "(int?) n"), ("nint? n = 5;", "(nuint?) n"), ("int? i = 5;", "(nint?) i"), ("int? i = 5;", "(nint) i"), ("nint n = 5;", "(int?) n"), ("var u = 5000000000UL;", "(nint) u"), ("var x = -1L;", "(nuint) x"), ("var x = -1L;", "checked( (nuint) x )"),

        // These depend on whether the process has 32 or 64 bits

        ("var n = nint.MaxValue;", "n + 1"), ("var n = nint.MaxValue;", "n * 3"), ("var n = nint.MaxValue;", "n << 1"), ("var n = nint.MinValue;", "-n"), ("var n = nint.MinValue;", "n - 1"), ("var n = nint.MinValue;", "n >>> 1"), ("var n = nint.MinValue;", "n >> 3"), ("var n = nuint.MaxValue;", "n + 1"), ("var n = nuint.MaxValue;", "~n"), ("var n = nuint.MaxValue;", "n * n"), ("var n = nuint.MaxValue;", "n >>> 1"), ("nuint n = 0;", "~n"), ("nuint n = 0;", "n - 1"), ("nint n = 1;", "n << 33"), ("nint n = 1;", "n << 65"), ("nuint n = 1;", "n << 33"), ("nint n = -1;", "n >>> 33"), ("var n = nint.MaxValue; n++;", "n"), ("var n = nint.MinValue; n--;", "n"), ("var n = nuint.MaxValue; n++;", "n"), ("var n = nuint.MaxValue; n += 2;", "n"), ("var n = nint.MaxValue; n *= 2;", "n"), ("var n = nint.MaxValue;", "checked( n + 1 )"), ("var n = nint.MinValue;", "checked( -n )"), ("var n = nuint.MaxValue;", "checked( n * 2 )"), ("var n = nint.MaxValue;", "n + 1L"), ("var n = nint.MaxValue;", "n > 5L"), ("nint n = -1; uint u = 1;", "n < u"), ("nint n = -1; uint u = 1;", "n + u"), ("nuint n = 5; ulong u = 5000000000;", "n < u"), ("var x = 5000000001L;", "(nint) x"), ("var x = 5000000001UL;", "(nuint) x"), ("var x = 5000000001L;", "checked( (nint) x )"), ("var i = -1;", "(nuint) i"),
    ];

    public static readonly (string Setup, string Result)[] MissingStructs =
    [
        ("KeyValuePair<int, int>? p = null;", "p == null"), ("KeyValuePair<int, int>? p = null;", "p != null"), ("KeyValuePair<int, int>? p = null;", "null == p"), ("KeyValuePair<int, int>? p = null;", "null != p"), ("KeyValuePair<int, int>? p = new KeyValuePair<int, int>( 1, 2 );", "p == null"), ("KeyValuePair<int, int>? p = new KeyValuePair<int, int>( 1, 2 );", "p != null"),
        ("KeyValuePair<int, int>? p = null;", "p == null ? 1 : p.Value.Key"), ("KeyValuePair<int, int>? p = new KeyValuePair<int, int>( 1, 2 );", "p != null && p.Value.Key == 1"), ("var n = 0; KeyValuePair<int, int>? F() { n++; return null; } var x = F() == null;", "n"), ("Func<KeyValuePair<int, int>?, bool> f = p => p == null;", "f( null )"), ("var l = new List<KeyValuePair<int, int>?> { null, new KeyValuePair<int, int>( 1, 2 ) };", "l.Count( p => p != null )"),
        ("Money? m = null;", "m == null"), ("Money? m = new Money( 1m );", "m != null"), ("Price? p = null;", "p == null"), ("Price? p = new Price( 1m );", "p == null"), ("int? i = null;", "i == null"), ("DateTime? d = null;", "d != null"), ("DayOfWeek? d = null;", "d == null"),

        // A number wins over Equals

        ("var w = new Weight( 5 );", "w == w"), ("var w = new Weight( 5 );", "w == 5"), ("var w = new Weight( 5 );", "w == 6"), ("var w = new Weight( 5 );", "5 == w"), ("var w = new Weight( 5 );", "w != 5L"), ("var w = new Weight( 5 );", "w == new Weight( 6 )"), ("var w = new Weight( 5 );", "w == 5.0"), ("var m = new Money( 5m );", "m == m"), ("var m = new Money( 5m );", "m == 5"), ("var m = new Money( 5m );", "m == 5m"), ("var m = new Money( 5m );", "5 != m"), ("var m = new Money( 5m );", "m != new Money( 6m )"), ("var p = new Price( 5m );", "p == new Price( 5m )"), ("Weight? w = new Weight( 5 );", "w == 5"), ("Weight? w = null;", "w == 5"), ("Weight? w = null;", "w == null"), ("Money? m = null;", "m == new Money( 5m )"), ("var w = new Weight( 5 ); int? i = null;", "w == i"),
        ("var w = new Weight( 5 );", "w + 1"), ("var w = new Weight( 5 );", "w * 1.5"), ("var w = new Weight( 5 );", "10L - w"), ("var w = new Weight( 5 );", "w < 6"), ("var w = new Weight( 5 );", "w >= 5.5m"), ("var m = new Money( 5m );", "m + 1"), ("var m = new Money( 5m );", "2 * m"), ("var m = new Money( 5m );", "m > 4"), ("var m = new Money( 5m );", "m <= 5L"), ("Money? m = new Money( 5m );", "m + 1"), ("Money? m = null;", "m + 1"), ("Money? m = null;", "m > 1"), ("var x = 1.5m; var m = new Money( 5m ); x += m;", "x"),
    ];

    public static readonly (string Setup, string Result)[] ForParts =
    [
        ("var i = 0; for ( ; ; ) { i++; if ( i == 5 ) break; }", "i"), ("var i = 0; for (;;) { i++; if ( i == 5 ) break; }", "i"), ("var i = 0; for ( ; i < 5; ) { i++; }", "i"), ("var i = 0; for ( ; i < 5; i++ ) { }", "i"), ("var t = 0; for ( var i = 0; i < 5; ) { t += i; i++; }", "t"),
        ("var t = 0; for ( var i = 0; ; i++ ) { if ( i == 4 ) break; t += i; }", "t"), ("var t = 0; for ( var i = 0; ; ) { if ( i == 4 ) break; t += i++; }", "t"), ("var i = 0; for ( ; ; i++ ) { if ( i == 4 ) break; }", "i"), ("int i; for ( i = 0; ; ) { if ( ++i > 3 ) break; }", "i"),
        ("var i = 0; var t = 0; for ( ; ; ) { i++; if ( i == 2 ) continue; if ( i > 4 ) break; t += i; }", "t"), ("var t = 0; for ( ; ; ) { for ( ; ; ) { t++; break; } if ( t == 3 ) break; }", "t"), ("Func<int> f = () => { for ( ; ; ) { return 5; } };", "f()"), ("Func<int> f = () => { var i = 0; for ( ; ; ) { if ( i++ == 5 ) return i; } };", "f()"),
        ("var i = 0; var t = 0; for ( ; i < 3; i++, t += 2 ) { }", "t"), ("var i = 0; for ( ; i < 5; ) i++;", "i"), ("var i = 0; try { for ( ; ; ) { if ( ++i == 3 ) throw new Exception(); } } catch { i += 10; }", "i"),
    ];

    public static readonly (string Setup, string Result)[] ThrowAndUsing =
    [
        ("string s = null;", "s ?? throw new ArgumentException( \"a\" )"), ("string s = \"a\";", "s ?? throw new ArgumentException( \"a\" )"), ("int? x = 5;", "x ?? throw new ArgumentException( \"a\" )"), ("int? x = null;", "x ?? throw new ArgumentException( \"a\" )"), ("int x = 5;", "x > 3 ? x : throw new ArgumentException( \"a\" )"), ("int x = 5;", "x > 9 ? x : throw new ArgumentException( \"a\" )"), ("int x = 5;", "x > 9 ? throw new ArgumentException( \"a\" ) : x"),
        ("string s = null; s ??= \"b\"; var t = s ?? throw new Exception();", "t"), ("string s = null; string t = null;", "s ?? t ?? throw new InvalidOperationException()"), ("Func<int> f = () => throw new ArgumentException( \"a\" );", "f()"), ("Func<int, int> f = x => throw new ArgumentException( \"a\" );", "f( 1 )"), ("Action<int> f = x => throw new ArgumentException( \"a\" ); f( 1 );", "1"), ("Func<int, int> f = x => x > 3 ? x : throw new ArgumentException( \"a\" );", "f( 5 )"),
        ("var l = new List<int> { 1 };", "l.Select( x => x > 0 ? x : throw new Exception() ).Count()"), ("var r = 0; try { string s = null; var t = s ?? throw new ArgumentException( \"abc\" ); } catch ( ArgumentException e ) { r = e.Message.Length; }", "r"), ("Exception e = new ArgumentException( \"a\" ); string s = null;", "s ?? throw e"), ("string s = null;", "( s ?? throw new ArgumentException( \"a\" ) ).Length"),

        ("using var s = new System.IO.MemoryStream(); s.WriteByte( 1 );", "s.Length"), ("var log = new List<string>(); { using var a = new Closer( log, \"a\" ); log.Add( \"body\" ); } log.Add( \"after\" );", "log"), ("var log = new List<string>(); { using var a = new Closer( log, \"a\" ); using var b = new Closer( log, \"b\" ); log.Add( \"body\" ); } log.Add( \"after\" );", "log"), ("var log = new List<string>(); { using Closer a = new Closer( log, \"a\" ); log.Add( a.Name ); }", "log"), ("var log = new List<string>(); { using var a = new Closer( log, \"a\" ); }", "log"),
        ("var log = new List<string>(); { log.Add( \"first\" ); using var a = new Closer( log, \"a\" ); var x = 5; log.Add( \"x\" + x ); }", "log"), ("var log = new List<string>(); { using Closer a = null; log.Add( \"body\" ); }", "log"), ("var log = new List<string>(); try { using var a = new Closer( log, \"a\" ); throw new Exception(); } catch ( Exception ) { log.Add( \"caught\" ); }", "log"), ("var log = new List<string>(); Func<int> f = () => { using var a = new Closer( log, \"a\" ); log.Add( \"f\" ); return 5; }; log.Add( \"\" + f() );", "log"),
        ("var log = new List<string>(); Func<int, int> f = x => { using var a = new Closer( log, \"a\" ); if ( x > 3 ) return 1; log.Add( \"low\" ); return 2; }; log.Add( \"\" + f( 5 ) + f( 1 ) );", "log"), ("var log = new List<string>(); foreach ( var i in new[] { 1, 2, 3 } ) { using var a = new Closer( log, \"a\" + i ); if ( i == 2 ) continue; if ( i == 3 ) break; log.Add( \"\" + i ); }", "log"), ("var log = new List<string>(); if ( log.Count == 0 ) { using var a = new Closer( log, \"a\" ); }", "log"),
        ("var log = new List<string>(); { using var a = new HiddenCloser( log ); log.Add( \"body\" ); }", "log"), ("var log = new List<string>(); using ( var a = new HiddenCloser( log ) ) { log.Add( \"body\" ); }", "log"), ("var log = new List<string>(); { using var a = new StructCloser( log ); log.Add( \"body\" ); }", "log"), ("var log = new List<string>(); using ( var a = new StructCloser( log ) ) { log.Add( \"body\" ); }", "log"), ("var log = new List<string>(); { using IDisposable a = new Closer( log, \"a\" ); log.Add( \"body\" ); }", "log"),
    ];
}

public readonly struct Money( decimal amount )
{
    public decimal Amount => amount;

    public static implicit operator decimal( Money money ) => money.Amount;
    public static explicit operator Money( decimal amount ) => new( amount );
}

public readonly struct Weight( long value )
{
    public long Value => value;

    public static implicit operator Weight( long value ) => new( value );
    public static implicit operator int( Weight weight ) => (int) weight.Value;
}

public readonly struct Grade( string way )
{
    public string Way => way;

    public static implicit operator Grade( decimal value ) => new( "decimal" );
    public static implicit operator Grade( long value ) => new( "long" );
    public static implicit operator Grade( int value ) => new( "int" );

    public static implicit operator int( Grade grade ) => 1;
    public static explicit operator long( Grade grade ) => 2;
    public static explicit operator byte( Grade grade ) => 3;
}

public readonly struct Price( decimal amount )
{
    public decimal Amount => amount;

    public override bool Equals( object other ) => other is Price price && price.Amount == Amount;
    public override int GetHashCode() => Amount.GetHashCode();

    public static implicit operator Price( decimal amount ) => new( amount );

    public static Price operator +( Price left, Price right ) => new( left.Amount + right.Amount );
    public static bool operator ==( Price left, Price right ) => left.Amount == right.Amount;
    public static bool operator !=( Price left, Price right ) => left.Amount != right.Amount;
    public static bool operator <( Price left, Price right ) => left.Amount < right.Amount;
    public static bool operator >( Price left, Price right ) => left.Amount > right.Amount;
    public static bool operator <=( Price left, Price right ) => left.Amount <= right.Amount;
    public static bool operator >=( Price left, Price right ) => left.Amount >= right.Amount;

    // A number fits both of these after a step

    public static string operator *( Price left, Price right ) => "Price";
    public static string operator *( Price left, Weight right ) => "Weight";
}

// It takes a lambda whose code works for one of the two without a step, and for both with one

public class LoadReader
{
    public LoadReader( Func<int, long> read ) => Kind = "int";
    public LoadReader( Func<Weight, long> read ) => Kind = "Weight";

    public string Kind { get; }

    public string this[Func<int, long> read] => "int";
    public string this[Func<Weight, long> read] => "Weight";
}

public class Scale
{
    public Scale() { }
    public Scale( Weight load ) => Load = load;

    public Weight Load { get; set; }

    public long Add( Weight weight ) => Load.Value + weight.Value;

    public static long Weigh( Weight weight ) => weight.Value;
    public static long Long( long value ) => value;
    public static long Total( params Weight[] weights ) => weights.Sum( weight => weight.Value );
    public static long Named( Weight first, long second ) => first.Value * 10 + second;

    public static long OnInt( Func<int, long> read ) => read( 3 );
    public static bool Maybe( Weight? weight ) => weight.HasValue;
    public static long Give( Func<Weight> give ) => give().Value;

    public static string PickBody( Func<int, long> read ) => "int";
    public static string PickBody( Func<Weight, long> read ) => "Weight";

    public static string PickResult<T>( Func<int, T> read ) => "int";
    public static string PickResult<T>( Func<Weight, T> read ) => "Weight";

    public static string PickTree( System.Linq.Expressions.Expression<Func<int, long>> read ) => "int";
    public static string PickTree( System.Linq.Expressions.Expression<Func<Weight, long>> read ) => "Weight";

    public static string PickNested( Func<int, Func<int, long>> read ) => "int";
    public static string PickNested( Func<Weight, Func<int, long>> read ) => "Weight";

    public static string PickText( Func<int, long> read ) => "int";
    public static string PickText( Func<string, long> read ) => "string";

    // Each has one that takes the number as it is, and one that takes it only after a step

    public static string Pick( double value ) => "double";
    public static string Pick( Weight value ) => "Weight";

    public static string PickObject( object value ) => "object";
    public static string PickObject( Weight value ) => "Weight";

    public static string PickLong( long value ) => "long";
    public static string PickLong( Weight value ) => "Weight";

    public static string PickParams( Weight value ) => "Weight";
    public static string PickParams( params int[] values ) => "int[]";

    public static string PickInt( Weight value, int other ) => "Weight";
    public static string PickInt( int value, double other ) => "int";

    public static string PickLambda( Func<Weight> value ) => "Weight";
    public static string PickLambda( Func<double> value ) => "double";

    public static string PickGeneric( Weight value ) => "Weight";
    public static string PickGeneric<T>( T value ) => "T";

    public static string PickUnfit( Weight value ) => "Weight";
    public static string PickUnfit( Grade value ) => "Grade";
}

public class Closer( List<string> log, string name ) : IDisposable
{
    public string Name => name;
    public void Dispose() => log.Add( $"close {name}" );
}

public class HiddenCloser( List<string> log ) : IDisposable
{
    void IDisposable.Dispose() => log.Add( "close hidden" );
}

public struct StructCloser( List<string> log ) : IDisposable
{
    public readonly void Dispose() => log.Add( "close struct" );
}
