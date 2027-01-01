using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Everyday C# that is also XS. Each case runs in both, and has to give the same value and type
/// with every compiler, and again after ToXS() writes it out.
/// </summary>
[TestClass]
public class CSharpSyntaxTests
{
    // The statements, and the value that they lead to

    private static readonly (string Setup, string Result)[] Cases =
    [
        // Numbers
        ("", "1.5"), ("", "1 + 2.5"), ("", "7.0 / 2.0"), ("", ".5 + 1"), ("", "1e3"), ("", "1.5e-3"), ("", "2E+2"), ("", "1_000"), ("", "1_0.2_5"),
        ("", "0xFF"), ("", "0xff_ff"), ("", "0b1010"), ("", "0B1_1"), ("", "0xFFFFFFFF"), ("", "0xFFFFFFFFFF"), ("", "0x8000000000000000"), ("", "0xFL"),
        ("", "5u"), ("", "5U"), ("", "5L"), ("", "5UL"), ("", "5lu"), ("", "1.5f"), ("", "1.5F"), ("", "1.5d"), ("", "5D"), ("", "5f"), ("", "1.5m"), ("", "12.50M * 2"),
        ("", "2147483647"), ("", "2147483648"), ("", "-2147483648"), ("", "4294967296"), ("", "-9223372036854775808"), ("", "18446744073709551615"),
        ("", "-5"), ("", "- 5"), ("", "+5"), ("", "1 -1"), ("", "1-1"), ("", "1 - -1"), ("", "1+-1"), ("", "-1.5"), ("", "5.ToString()"), ("", "1.5.ToString()"), ("", "'b' - 'a'"),
        ("var x = 1L; x += 1;", "x"), ("var x = 1.5; x *= 2;", "x"), ("byte b = 255; b++;", "b"), ("char c = 'a'; c++;", "c"), ("char c = 'a'; c += (char) 1;", "c"),
        ("short s = 1; s += 2;", "s"), ("var a = new byte[] { 1 }; a[0]++; a[0] += 5;", "a[0]"), ("byte b = 5; b <<= 6;", "b"),
        ("DayOfWeek d = DayOfWeek.Monday; d++;", "d"), ("var d = DayOfWeek.Monday; d += 2;", "d"), ("DayOfWeek? d = DayOfWeek.Monday; d++;", "d"),
        ("", "DayOfWeek.Friday > DayOfWeek.Monday"), ("", "DayOfWeek.Friday - DayOfWeek.Monday"), ("", "DayOfWeek.Friday == 0"),
        ("", "AttributeTargets.Class | AttributeTargets.Method"), ("var t = AttributeTargets.All; t &= ~AttributeTargets.Class;", "t"), ("var t = AttributeTargets.Class; t |= AttributeTargets.Enum;", "(t & AttributeTargets.Enum) != 0"),
        ("", "TimeSpan.FromHours( 1 ) * 2"), ("", "new DateTime( 2026, 1, 1 ) + TimeSpan.FromDays( 1 )"), ("var d = new DateTime( 2026, 1, 1 ); d += TimeSpan.FromDays( 1 );", "d"), ("var t = TimeSpan.FromHours( 1 ); t *= 2;", "t"),
        ("", "new DateTime( 2026, 1, 2 ) - new DateTime( 2026, 1, 1 )"), ("", "new DateTime( 2026, 1, 1 ) == null"),

        // Arguments
        ("", "Math.Sqrt( 4 )"), ("", "Math.Max( 1, 2L )"), ("", "Math.Max( 1, 2.5 )"), ("", "Math.Pow( 2, 10 )"), ("", "Math.Round( 2.567, 2 )"), ("", "Math.Round( 5M / 3, 2 )"),
        ("", "String.Format( \"{0}\", 1 )"), ("", "String.Format( \"{0} {1}\", 1, \"a\" )"), ("", "String.Format( \"{0}{1}{2}{3}\", 1, 2L, 'c', null )"), ("", "String.Concat( \"a\", 1, 2, 3, 4 )"),
        ("", "String.Join( \",\", 1, 2, 3 )"), ("", "String.Join( \",\", new string[] { \"a\", \"b\" } )"), ("", "String.Join( \"-\", \"a\", \"b\" )"), ("", "String.Format( \"a\" )"),
        ("", "new TimeSpan( 1 )"), ("", "new Version( 1, 2 ).Major"), ("", "new String( 'a', 3 )"), ("", "new DateTime( 1 ).Ticks"), ("", "\"a,b\".Split( ',' ).Length"), ("", "\"abc\".Substring( 1 )"),
        ("var l = new List<long>(); l.Add( 5 );", "l[0]"), ("var l = new List<object>(); l.Add( 5 );", "l[0]"), ("var l = new List<double> { 1, 2.5 };", "l"), ("var d = new Dictionary<long, string>(); d[5] = \"a\";", "d[5]"),
        ("byte i = 1; var a = new int[] { 1, 2 };", "a[i]"), ("var a = new int[] { 1, 2 };", "a[1L]"), ("var l = new List<int> { 1, 2 }; short i = 1;", "l[i]"), ("Func<double, double> f = ( double x ) => x * 2;", "f( 2 )"),
        ("var l = new List<int> { 1, 2, 3 };", "l.FindAll( ( int x ) => x > 1 )"), ("var l = new List<int> { 1, 2, 3 };", "l.Exists( ( int x ) => x == 2 )"), ("var l = new List<int> { 1, 2, 3 };", "Enumerable.Count( l )"), ("var l = new List<int> { 1, 2, 3 };", "l.Where( ( int x ) => x > 1 ).Sum()"),
        ("Predicate<int> p = ( int x ) => x > 1;", "p( 2 )"), ("Func<long> f = () => 1;", "f()"), ("Func<int, int> f = null; f = ( int n ) => n < 2 ? 1 : n * f( n - 1 );", "f( 5 )"),

        // Declarations
        ("int x = 5;", "x"), ("long x = 5;", "x"), ("double x = 1;", "x"), ("byte x = 5;", "x"), ("string s = \"a\";", "s"), ("string s = null;", "s"), ("object o = 5;", "o"), ("decimal m = 5;", "m"),
        ("int? x = 5;", "x"), ("int? x = null;", "x"), ("int? x = 5;", "x.Value + 1"), ("int? x = 5;", "x + 1"), ("int? x = null;", "x ?? 7"), ("int? x = null;", "x == null"), ("int? x = 5; x = null;", "x.HasValue"), ("int x = 1, y = x + 1;", "x + y"),
        ("int x; x = 5;", "x"), ("int[] a = new int[] { 1, 2 };", "a"), ("int[] a = { 1, 2 };", "a"), ("double[] a = { 1, 2.5, };", "a"), ("List<int> l = new List<int>();", "l.Count"), ("Dictionary<string, List<int>> d = new Dictionary<string, List<int>>();", "d.Count"),
        ("IEnumerable<int> e = new List<int> { 1 };", "e.Count()"), ("System.Text.StringBuilder b = new System.Text.StringBuilder( \"a\" );", "b.ToString()"), ("const int x = 5;", "x + 1"), ("const string s = \"a\";", "s"), ("int[][] a = new int[2][]; a[0] = new int[] { 7 };", "a[0][0]"),
        ("var t = 0; for ( int i = 0; i < 3; i++ ) { t += i; }", "t"), ("var t = 0L; foreach ( long i in new long[] { 1, 2 } ) { t += i; }", "t"), ("var t = 0; foreach ( int i in new List<int> { 1, 2 } ) t += i;", "t"),
        ("int?[] a = new int?[] { 1, null };", "a"), ("var a = new int?[2]; a[0] = 5;", "a"), ("List<int?> l = new List<int?> { 1, null };", "l"),

        // Switches and loops
        ("var t = \"\"; for ( int i = 0, j = 5; i < j; i++, j-- ) { t += i; t += j; }", "t"),
        ("int x = 2; string r; switch ( x ) { case 1: r = \"a\"; break; case 2: r = \"b\"; break; default: r = \"c\"; break; }", "r"), ("int x = 2; var r = 0; switch ( x ) { case 1: case 2: r = 5; break; default: r = 6; break; }", "r"),
        ("int x = 3; var r = 0; switch ( x ) { case 1: r = 5; break; case 2: case 3: default: r = 6; break; }", "r"), ("int x = 1; var r = 0; switch ( x ) { case 1: r = 1; if ( x == 1 ) break; r = 2; break; }", "r"), ("int x = 1; var r = 0; switch ( x ) { case 1: { r = 1; break; } default: { r = 2; break; } }", "r"),
        ("var t = 0; for ( int i = 0; i < 5; i++ ) { switch ( i ) { case 1: continue; case 3: break; default: t += i; break; } t += 100; }", "t"), ("var t = 0; while ( true ) { t++; switch ( t ) { case 3: break; default: continue; } break; }", "t"),
        ("var r = 0; switch ( 1 ) { case 1: while ( true ) { r++; if ( r > 3 ) break; } r += 10; break; }", "r"), ("var r = 0; switch ( 1 ) { case 1: switch ( 2 ) { case 2: r = 1; break; } r += 10; break; }", "r"), ("string s = \"b\"; var r = 0; switch ( s ) { case \"a\": r = 1; break; case \"b\": r = 2; break; }", "r"),
        ("long x = 2; var r = 0; switch ( x ) { case 1: r = 1; break; case 2: r = 2; break; }", "r"), ("int x = 9; var r = 0; switch ( x ) { case 1: r = 1; break; }", "r"), ("int x = 1; int y = 0; switch ( x ) { case 1: { y = 7; } break; }", "y"),
        ("var t = 0; for ( int i = 0, n = 3; i < n; i++ ) { t += n; }", "t"), ("int a = 1, b = 2; { int c = 3, d = 4; a += c + d; }", "a + b"), ("var t = 0; do { t++; do { t += 10; } while ( t < 30 ); } while ( t < 50 );", "t"),
        ("var t = 0; var i = 0; do { i++; if ( i == 2 ) continue; if ( i == 5 ) break; t += i; } while ( i < 9 );", "t"), ("var i = 0; do i++; while ( i < 3 );", "i"),
        ("", "-2147483648 + 0L"), ("", "-9223372036854775808 + 0M"), ("int x = 5;", "-x"), ("", "-( 5 )"), ("", "-5.5M"), ("uint x = 5;", "-x"), ("int?[] a = new int?[2];", "a.Length"), ("var a = new int[2, 3]; a[1, 2] = 5;", "a[1, 2] + a.Length"), ("", "typeof( int[][,] ).Name"), ("", "typeof( Dictionary<string, int?[]> ).Name"),

        // Choices
        ("", "true ? 1 : 2"), ("var x = 5;", "x > 3 ? \"big\" : \"small\""), ("var x = 5;", "x > 9 ? 1 : x > 4 ? 2 : 3"), ("var x = 5;", "x > 4 ? x > 9 ? 1 : 2 : 3"), ("", "true ? 1 : 2.5"), ("bool b = false;", "b ? 1 : 2L"),
        ("bool b = true;", "b ? \"a\" : null"), ("bool b = true;", "b ? null : \"a\""), ("bool b = true;", "( b ? 1 : 2 ) + 10"), ("bool b = true;", "b ? 1 : 2 + 10"), ("bool b = true; var x = b ? 1 : 2;", "x"), ("bool b = true;", "!b ? 1 : 2"),
        ("bool b = true;", "b?1:2"), ("bool b = true;", "b ?.5:1"), ("bool b = true;", "b ? int.MaxValue:1"), ("bool b = true;", "b ? DayOfWeek.Friday : DayOfWeek.Monday"), ("object o = 5;", "o is int ? 1 : 2"), ("object o = 5;", "o is int? ? 1 : 2"), ("string s = null;", "( s ?? \"a\" ) == \"a\" ? 1 : 2"),
        ("bool b = true; object o = b ? (object) 1 : \"a\";", "o"), ("bool b = true;", "Math.Max( b ? 1 : 2, 0 )"), ("bool b = true; var a = new int[] { b ? 1 : 2, b ? 3 : 4 };", "a"), ("bool b = true; int y = 0; y = b ? 5 : 6;", "y"), ("bool b = true; Func<int> f = () => b ? 1 : 2;", "f()"),
        ("int x = 1; var r = 0; switch ( x ) { case 1: r = x == 1 ? 5 : 6; break; }", "r"), ("var d = DayOfWeek.Friday; var r = 0; switch ( d ) { case DayOfWeek.Friday: r = 5; break; }", "r"),

        // Null checks
        ("string s = \"abc\";", "s?.Length"), ("string s = null;", "s?.Length"), ("string s = null;", "s?.Length ?? -1"), ("string s = \"abc\";", "s?.Substring( 1 ).Length"), ("string s = null;", "s?.Substring( 1 ).Length"), ("string s = \"abc\";", "s?.Substring( 1 )"),
        ("string s = null;", "s?.ToUpper()?.Trim()?.Length"), ("string s = \"abc\";", "s?.ToUpper()?.Trim()?.Length"), ("int[] a = null;", "a?[0]"), ("int[] a = { 5 };", "a?[0]"), ("int[] a = { 5 };", "a?[0].ToString()"), ("int? x = 5;", "x?.ToString()"), ("int? x = null;", "x?.ToString()"),
        ("var l = new List<int>(); l?.Add( 5 );", "l.Count"), ("List<int> l = null; l?.Add( 5 );", "l == null"), ("Holder h = new Holder();", "h.Next?.Next?.Number"), ("Holder h = new Holder { Next = new Holder { Number = 7 } };", "h.Next?.Number"), ("Holder h = new Holder(); var r = h.Read()?.Number;", "h.Reads"),
        ("string s = null;", "s?.Length == null ? 1 : 2"), ("string s = \"a\";", "s?.Length > 0"), ("Func<int> f = null;", "f?.Invoke()"), ("Func<int> f = () => 5;", "f?.Invoke()"),

        // Types
        ("", "(long) 5"), ("", "(int) 5.9"), ("", "(object) 5"), ("", "(int) 'a'"), ("", "(char) 98"), ("", "(double) 1 / 2"), ("", "(int) -5.5"), ("int x = 5;", "(double) x / 2"), ("int x = 5;", "(x) + 1"), ("int x = 5;", "(x) - 1"), ("object o = 5;", "(int) o + 1"), ("object o = \"a\";", "((string) o).Length"),
        ("", "(DayOfWeek) 5"), ("", "(int) DayOfWeek.Friday"), ("int? x = 5;", "(int) x"), ("", "(int?) 5"), ("", "(string) null"), ("", "(byte) ( 200 + 5 )"), ("", "(long) \"abc\".Length"), ("object o = new int[] { 1 };", "((int[]) o)[0]"), ("object o = new List<int> { 1 };", "((List<int>) o).Count"), ("", "(int) (long) 5"),
        ("", "typeof( int ).Name"), ("", "typeof( int ) == typeof( long )"), ("", "typeof( List<int> ).Name"), ("", "typeof( int[] ).Name"), ("", "typeof( int? ) == typeof( Nullable<int> )"), ("object o = 5;", "o.GetType() == typeof( int )"), ("", "typeof( string ).IsAssignableFrom( typeof( string ) )"), ("", "Activator.CreateInstance( typeof( int ) )"),
        ("int count = 1;", "nameof( count )"), ("", "nameof( String )"), ("", "nameof( String.Length )"), ("var l = new List<int>();", "nameof( l.Add )"),
        ("object o = 5;", "o is int"), ("object o = 5;", "o is string"), ("", "default( int )"), ("", "default( int? )"), ("", "default( int[] )"),

        // Text
        ("", "@\"a\\b\""), ("", "@\"a\"\"b\""), ("", "@\"\""), ("", "@\"a\nb\""), ("", "$\"a{1}b\""), ("int x = 5;", "$\"{x}\""), ("int x = 5;", "$\"{x + 1} and {x * 2}\""), ("int x = 5;", "$\"{{{x}}}\""), ("", "$\"plain\""), ("", "$\"\""), ("", "$\"a\\tb{1}\\n\""),
        ("double d = 1234.5;", "$\"{d:F2}\""), ("int x = 5;", "$\"[{x,4}]\""), ("int x = 5;", "$\"[{x,-4}]\""), ("int x = 5;", "$\"[{x,6:D3}]\""), ("string s = null;", "$\"a{s}b\""), ("int x = 5;", "$\"{( x > 3 ? \"big\" : \"small\" )}\""), ("string s = \"b\";", "$\"a{$\"[{s}]\"}\""), ("int x = 5;", "$@\"c:\\{x}\"\"\""), ("int x = 5;", "@$\"c:\\{x}\""),
        ("var d = new DateTime( 2026, 1, 2 );", "$\"{d:yyyy-MM-dd}\""), ("int x = 5; string s = \"a\"; s += $\"{x}\";", "s"),

        // Comments
        ("/* a */", "1 /* b */ + /* c * / */ 2"), ("/* a\n b */ int x = 5; // c\n", "x /**/ + 1"), ("int /* a */ [] x = new /* b */ int[] { 1, /* c */ 2 };", "x.Length"), ("string s = \"/* no */\";", "s"), ("var x = /* a */ 5; /* b */ x++;", "x"), ("int x = 4;", "x / 2"),

        // Arrays and initializers
        ("", "new[] { 1, 2 }"), ("", "new[] { 1, 2.5 }"), ("", "new[] { \"a\", null }"), ("", "new[] { 1, 2 }.Length"), ("", "new double[] { 1, 2 }"), ("", "new object[] { 1, \"a\" }"), ("", "new long[] { 1, }"), ("var a = new int[2][];", "a.Length"), ("", "new int[2]"), ("", "new int[] { }"), ("long n = 3;", "new int[n].Length"),
        ("", "new int[][] { new int[] { 1 }, new int[] { 2, 3 } }.Length"), ("", "new List<int>() { 1, 2 }.Count"), ("", "new List<int> { }.Count"), ("", "new List<string> { \"a\", \"b\", }"), ("", "new Dictionary<string, int>() { { \"a\", 1 } }.Count"), ("", "new Dictionary<string, long> { { \"a\", 1 }, { \"b\", 2 } }[\"b\"]"),
        ("", "new Dictionary<string, int> { [\"a\"] = 1, [\"b\"] = 2 }[\"b\"]"), ("", "new Holder { Number = 5 }.Number"), ("", "new Holder() { Number = 5, Next = new Holder() }.Next.Number"), ("", "new Pair { A = 1, B = 2 }.B"), ("byte b = 5;", "new Holder { Number = b }.Number"), ("", "new HashSet<int>( new[] { 1, 1 } ) { 2 }.Count"),

        // Statements
        ("var x = 0; do { x++; } while ( x < 3 );", "x"), ("var x = 9; do { x++; } while ( x < 3 );", "x"), ("var x = 0; do x++; while ( x < 3 );", "x"), ("var x = 0; var t = 0; do { x++; if ( x == 2 ) continue; t += x; } while ( x < 4 );", "t"), ("var x = 0; do { x++; if ( x == 2 ) break; } while ( true );", "x"),
        ("var t = 0; var x = 0; do { var y = 0; do { y++; t++; } while ( y < 2 ); x++; } while ( x < 3 );", "t"), ("var x = 0; while ( x < 3 ) x++;", "x"),
        ("using ( var s = new System.IO.MemoryStream() ) { s.WriteByte( 1 ); }", "1"), ("long n = 0; using ( System.IO.MemoryStream s = new System.IO.MemoryStream() ) { s.WriteByte( 1 ); n = s.Length; }", "n"),
        ("int x = 1; string s = \"\"; if ( x == 1 ) x = 2; else s = \"b\";", "x"), ("int x = 1; long y = 2; if ( x == 1 ) x = 5; else y = 6;", "x"), ("int x = 1; if ( x == 2 ) x = 5; else Console.Write( \"\" );", "x"),
        ("var r = 0; try { throw new System.IO.IOException( \"a\" ); } catch ( System.IO.IOException e ) { r = e.Message.Length; }", "r"),
    ];

    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create(
        typeof( object ).Assembly, typeof( Enumerable ).Assembly, typeof( HashSet<> ).Assembly, typeof( System.Collections.Immutable.ImmutableArray ).Assembly, typeof( Queryable ).Assembly, typeof( Expression ).Assembly, typeof( CSharpSyntaxTests ).Assembly ) )
    {
        Extensions = [.. XsExtensions.Extensions()]
    } );

    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    public void Script_ShouldMatchCSharp() => ShouldMatchCSharp( Cases );

    [TestMethod]
    public void Lambdas_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.Lambdas );

    [TestMethod]
    public void OutArguments_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.OutArguments );

    [TestMethod]
    public void Patterns_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.Patterns );

    [TestMethod]
    public void Switches_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.Switches );

    [TestMethod]
    public void Declarations_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.Declarations );

    [TestMethod]
    public void Catches_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.Catches );

    [TestMethod]
    public void ForEachConversions_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.ForEachConversions );

    [TestMethod]
    public void ForEachOtherArrays_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.ForEachOtherArrays );

    [TestMethod]
    public void NumberSteps_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.NumberSteps );

    [TestMethod]
    public void NativeNumbers_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.NativeNumbers );

    [TestMethod]
    public void MissingStructs_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.MissingStructs );

    [TestMethod]
    public void ForParts_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.ForParts );

    [TestMethod]
    public void ThrowAndUsing_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNewerCases.ThrowAndUsing );

    [TestMethod]
    public void TupleValues_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpTupleCases.Values );

    [TestMethod]
    public void TupleTypes_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpTupleCases.Types );

    [TestMethod]
    public void TupleComparisons_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpTupleCases.Comparisons );

    [TestMethod]
    public void AnonymousObjects_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpAnonymousCases.Objects );

    [TestMethod]
    public void Functions_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpFunctionCases.Functions );

    [TestMethod]
    public void FunctionPlaces_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpFunctionCases.Places );

    [TestMethod]
    public void Lists_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpListCases.Lists );

    [TestMethod]
    public void Spreads_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpListCases.Spreads );

    [TestMethod]
    public void Trees_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpTreeCases.Trees );

    [TestMethod]
    public void Ranges_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpRangeCases.Ranges );

    [TestMethod]
    public void NamedArguments_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpNamedCases.Named );

    [TestMethod]
    public void NestedInitializers_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpInitializerCases.Nested );

    [TestMethod]
    public void Checked_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpCheckedCases.Checked );

    [TestMethod]
    public void Constants_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpConstantCases.Constants );

    [TestMethod]
    public void UnsignedConstants_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpConstantCases.UnsignedConstants );

    [TestMethod]
    public void Locks_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpLockCases.Locks );

    [TestMethod]
    public void SmallSyntax_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpSmallCases.Small );

    [TestMethod]
    public void InOperators_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpInCases.Operators );

    [TestMethod]
    public void ListRests_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpListCases.Rests );

    [TestMethod]
    public void ListPatterns_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpListCases.Patterns );

    [TestMethod]
    public void TuplePatterns_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpTupleCases.Patterns );

    [TestMethod]
    public void TupleNames_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpTupleCases.Names );

    [TestMethod]
    public void LongTuples_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpTupleCases.Long );

    [TestMethod]
    public void TupleParts_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpTupleCases.Parts );

    [TestMethod]
    public void SpanItems_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpSpanCases.Items, interprets: false );

    [TestMethod]
    public void SpanLoops_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpSpanCases.Loops, interprets: false );

    [TestMethod]
    public void SpanConversions_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpSpanCases.Conversions, interprets: false );

    [TestMethod]
    public void SpanPatterns_ShouldMatchCSharp() => ShouldMatchCSharp( CSharpSpanCases.Patterns, interprets: false );

    private static void ShouldMatchCSharp( (string Setup, string Result)[] cases, bool interprets = true )
    {
        var expected = CSharpOracle.Run( cases );
        var differences = new List<string>();

        for ( var i = 0; i < cases.Length; i++ )
        {
            var script = $"{cases[i].Setup} {cases[i].Result};";

            if ( script.Contains( "Immutable" ) )
                script = $"using System.Collections.Immutable; {script}";

            if ( script.Contains( "Expression" ) )
                script = $"using System.Linq.Expressions; {script}";

            Assert.AreNotEqual( "refused", expected[i], $"This is not C#: {script}" );

            foreach ( var (name, compile) in interprets ? Compilers : Compilers[..2] )
                Check( name, () => Run( Xs.Parse( script ), compile ) );

            Check( "ToXS", () =>
            {
                var text = Xs.Parse( script ).ToXS( WriterConfig );

                try
                {
                    return Run( Xs.Parse( text ), Compilers[0].Compile );
                }
                catch ( Exception ex )
                {
                    throw new InvalidOperationException( $"{ex.Message}\n{text}" );
                }
            } );

            void Check( string name, Func<string> run )
            {
                string actual;

                try
                {
                    actual = run();
                }
                catch ( Exception ex )
                {
                    actual = $"{ex.GetType().Name} {ex.Message}";
                }

                if ( actual != expected[i] )
                    differences.Add( $"[{name}] {script}   C#: {expected[i]}   XS: {actual}" );
            }
        }

        if ( Environment.GetEnvironmentVariable( "XS_DIFF" ) is { } path )
            File.AppendAllLines( path, differences );

        Assert.HasCount( 0, differences, $"{differences.Count} differ:\n{string.Join( "\n", differences )}" );
    }

    private static readonly (string Name, Func<Expression<Func<object>>, Func<object>> Compile)[] Compilers =
    [
        ("Hyperbee", tree => HyperbeeCompiler.Compile( tree )),
        ("System", tree => tree.Compile()),
        ("Interpret", tree => tree.Compile( preferInterpretation: true ))
    ];

    private static string Run( Expression tree, Func<Expression<Func<object>>, Func<object>> compile ) =>
        CSharpOracle.Describe( tree.Type, compile( Lambda<Func<object>>( Convert( tree, typeof( object ) ) ) ) );
}

public class Holder
{
    public int Number { get; set; }
    public Holder Next { get; set; }
    public int Reads { get; private set; }

    public Holder()
    {
    }

    public Holder( int number, out int next )
    {
        Number = number;
        next = number + 1;
    }

    public static int Split( int value, out int tens, out int ones )
    {
        (tens, ones) = (value / 10, value % 10);
        return value;
    }

    public static int Twice( in int value ) => value * 2;

    public Holder Read()
    {
        Reads++;
        return this;
    }
}

public struct Pair
{
    public int A;
    public int B { get; set; }
}
