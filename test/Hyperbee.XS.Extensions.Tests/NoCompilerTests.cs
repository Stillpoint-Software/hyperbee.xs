using System.Diagnostics;
using System.Text.Json;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Scripts in an app where .NET can't compile code while it runs, so that its interpreter is all there is.
/// </summary>
[TestClass]
public class NoCompilerTests
{
    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create( [.. RefHost.Assemblies] ) )
    {
        Extensions = [.. XsExtensions.Extensions()]
    } );

    private static Process _app;

    [ClassInitialize]
    public static void Start( TestContext _ )
    {
        var folder = AppContext.BaseDirectory.Replace( "Hyperbee.XS.Extensions.Tests", "Hyperbee.XS.InterpreterHost" );

        _app = Process.Start( new ProcessStartInfo( Environment.ProcessPath is { } path && Path.GetFileNameWithoutExtension( path ) == "dotnet" ? path : "dotnet", [Path.Combine( folder, "Hyperbee.XS.InterpreterHost.dll" )] )
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        } );
    }

    [ClassCleanup]
    public static void End()
    {
        _app.StandardInput.Close();

        if ( !_app.WaitForExit( 10_000 ) )
            _app.Kill();

        _app.Dispose();
    }

    // Without it

    private const string Advice = " can't change the variable itself here, only a copy. This app can't compile code while it runs, and .NET's interpreter gives a method with 'ref' a copy. " +
        "Use 'lock', a type such as 'ConcurrentQueue', or a method of a class of the app.";

    [TestMethod]
    [DataRow( "var r = 0; Interlocked.Increment( ref r ); r;", 24, "Interlocked.Increment" )]
    [DataRow( "var r = 0; RefHost.Many( () => { Interlocked.Add( ref r, 2 ); } ); r;", 46, "Interlocked.Add" )]
    [DataRow( "var h = new RefHost(); if ( false ) { Interlocked.Exchange( ref h.Count, 1 ); }", 51, "Interlocked.Exchange" )]
    [DataRow( "var a = new long[1]; Interlocked.Read( ref a[0] );", 34, "Interlocked.Read" )]
    [DataRow( "var r = 0; Interlocked.CompareExchange( ref r, comparand: 0, value: 2 ); r;", 24, "Interlocked.CompareExchange" )]
    [DataRow( "string s = null; Interlocked.CompareExchange<string>( ref s, \"a\", null ); s;", 30, "Interlocked.CompareExchange" )]
    [DataRow( "var r = 0; Volatile.Write( ref r, 1 ); r;", 21, "Volatile.Write" )]
    [DataRow( "var r = 0; Volatile.Read( ref r );", 21, "Volatile.Read" )]
    [DataRow( "object o = null; LazyInitializer.EnsureInitialized( ref o, () => new object() );", 34, "LazyInitializer.EnsureInitialized" )]
    public void Interlocked_ShouldBeRefused( string script, int column, string method )
    {
        Assert.AreEqual( $"SyntaxException {column} '{method}'{Advice}", RunWithoutCompiler( script ) );
        Xs.Parse( script );
    }

    [TestMethod]
    [DataRow( "Interlocked.MemoryBarrier(); 5;", "5" )]
    [DataRow( "var c = new RefCounter(); RefHost.Many( () => { c.Increment(); } ); c.Value;", "16000" )]
    [DataRow( "var gate = new object(); var n = 0; RefHost.Many( () => { lock ( gate ) { n++; } } ); n;", "16000" )]
    [DataRow( "var gate = new object(); var h = new RefHost(); RefHost.Many( () => { lock ( gate ) { h.Pair.Inner.Z += 1; } } ); h.Pair.Inner.Z;", "16000" )]
    [DataRow( "var gate = new object(); var n = 0; RefHost.Many( () => { try { lock ( gate ) { n++; throw new FormatException(); } } catch ( FormatException ) { } } ); n;", "16000" )]
    [DataRow( "var q = new System.Collections.Concurrent.ConcurrentQueue<int>(); RefHost.Many( () => { q.Enqueue( 1 ); } ); q.Sum();", "16000" )]
    [DataRow( "var d = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(); RefHost.Many( () => { d.AddOrUpdate( \"a\", 1, ( k, v ) => v + 1 ); } ); d[\"a\"];", "16000" )]
    public void Threads_ShouldShareAValue_InAnotherWay( string script, string expected ) => Check( script, expected );

    // A place inside a struct

    [TestMethod]
    [DataRow( "var a = new RefPair[1]; RefHost.Bump( ref a[0].X ); a[0].X;", "1" )]
    [DataRow( "var a = new RefPair[1]; RefHost.Bump( ref a[0].Inner.Z ); RefHost.Bump( ref a[0].Inner.Z ); a[0].Sum;", "2" )]
    [DataRow( "var a = new RefPair[1, 2]; RefHost.Bump( ref a[0, 1].Inner.Z ); a[0, 1].Inner.Z;", "1" )]
    [DataRow( "var a = new ( int, int )[1]; RefHost.Bump( ref a[0].Item2 ); a[0].Item2;", "1" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 ); RefHost.Bump( ref t.Item9 ); t.Item9;", "10" )]
    [DataRow( "var h = new RefHost(); RefHost.Bump( ref h.Pair.X ); h.Pair.X;", "1" )]
    [DataRow( "var h = new RefHost(); RefHost.Bump( ref h.Pair.Inner.Z ); h.Pair.Inner.Z;", "1" )]
    [DataRow( "RefHost.Shared = new RefPair(); RefHost.Bump( ref RefHost.Shared.Inner.Z ); RefHost.Shared.Inner.Z;", "1" )]
    [DataRow( "var p = new RefPair(); RefHost.Bump( ref p.X ); RefHost.Bump( ref p.Inner.Z ); $\"{p.X}{p.Inner.Z}\";", "11" )]
    [DataRow( "var p = new RefPair(); var f = () => p.Inner.Z; RefHost.Bump( ref p.Inner.Z ); f();", "1" )]
    [DataRow( "var a = new RefPair[1]; RefHost.Set( out a[0].X ); a[0].X;", "9" )]
    [DataRow( "var a = new RefPair[1]; new RefHost( ref a[0].Inner.Z ); a[0].Inner.Z;", "1" )]
    [DataRow( "var a = new RefPair[2]; var i = 0; var s = RefHost.Order( i++, ref a[i++].X, i++ ); $\"{s} {a[1].X} {i}\";", "02 1 3" )]
    [DataRow( "var a = new RefPair[1]; var n = 1 + ( int.TryParse( \"5\", out a[0].X ) ? 1 : 0 ); $\"{n} {a[0].X}\";", "2 5" )]
    [DataRow( "var a = new[] { 3, 1, 2 }; Array.Resize( ref a, 2 ); a.Length;", "2" )]
    [DataRow( "var i = 0; var a = new int[3]; RefHost.Bump( ref a[i++] ); $\"{i} {a[0]}\";", "1 1" )]
    public void Ref_ShouldChangeThePlace_InsideAStruct( string script, string expected ) => Check( script, expected );

    [TestMethod]
    [DataRow( "var h = new RefHost(); h.Pair.Inner.Move( 2 ) + h.Pair.Inner.Move( 3 ) * 10 + h.Pair.Inner.Z * 100;", "552" )]
    [DataRow( "var a = new RefPair[1]; a[0].Inner.Move( 2 ); a[0].Inner.Z;", "2" )]
    [DataRow( "RefHost.Shared = new RefPair(); RefHost.Shared.Inner.Move( 2 ); RefHost.Shared.Inner.Z;", "2" )]
    [DataRow( "var p = new RefPair(); p.Inner.Move( 2 ); p.Inner.Z;", "2" )]
    [DataRow( "var h = new RefHost(); h.Fixed.Inner.Move( 2 ); h.Fixed.Inner.Z;", "0" )]
    public void Method_ShouldChangeTheStruct_InsideAnother( string script, string expected ) => Check( script, expected );

    // catch with a when

    [TestMethod]
    [DataRow( "var t = 0; try { t += int.Parse( \"x\" ); } catch ( FormatException ) when ( t == 0 ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { t = Math.Max( 1, int.Parse( \"x\" ) ); } catch ( FormatException e ) when ( e.Message.Length > 3 ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { try { t = 1 + int.Parse( \"x\" ); } catch ( FormatException ) when ( t == 5 ) { t = 6; } } catch ( FormatException ) when ( t == 0 ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { try { t = 1 + int.Parse( \"x\" ); } finally { t = 1; } } catch ( FormatException ) when ( t == 0 ) { t += 7; } t;", "8" )]
    [DataRow( "var t = 0; try { t = 1 + int.Parse( \"x\" ); } catch ( FormatException ) when ( int.Parse( \"y\" ) == 0 ) { t = 6; } catch { t = 7; } finally { t++; } t;", "8" )]
    [DataRow( "var t = 0; for ( var i = 0; i < 4; i++ ) { try { if ( i == 1 ) continue; if ( i == 3 ) break; t = 1 + int.Parse( \"x\" ); } catch ( FormatException ) when ( t < 9 ) { t += 7; } } t;", "14" )]
    [DataRow( "int F( int n ) { try { if ( n > 0 ) return n; return 1 + int.Parse( \"x\" ); } catch ( FormatException ) when ( n < 9 ) { return 7; } } F( 3 ) * 10 + F( 0 );", "37" )]
    [DataRow( "var t = 1 + { try { 2 + int.Parse( \"3\" ); } catch ( FormatException ) when ( true ) { 7; } }; t;", "6" )]
    [DataRow( "var t = 1 + { try { 2 + int.Parse( \"x\" ); } catch ( FormatException ) when ( true ) { 7; } }; t;", "8" )]
    [DataRow( "var t = 0; try { goto done; } catch ( FormatException ) when ( true ) { t = 5; } t = 6; done: t;", "0" )]
    [DataRow( "var t = 0; try { try { int.Parse( \"x\" ); } catch ( FormatException ) { try { throw; } catch ( ArgumentException ) when ( true ) { t = 5; } } } catch ( FormatException ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { foreach ( var s in new[] { \"1\", \"x\" } ) { t += 1 + int.Parse( s ); } } catch ( FormatException ) when ( t == 2 ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { Console.Write( int.Parse( \"x\" ) ); } catch ( FormatException ) when ( t == 0 ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { while ( true ) { int.Parse( \"x\" ); } } catch ( FormatException ) when ( t == 0 ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { new List<int> { 1, int.Parse( \"x\" ) }; } catch ( FormatException ) when ( t == 0 ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { t = 1 + ( 1 + ( 1 + ( 1 + ( 1 + ( 1 + ( 1 + ( 1 + int.Parse( \"x\" ) ) ) ) ) ) ) ); } catch ( FormatException ) when ( t == 0 ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { t = int.Parse( \"x\" ); } catch ( FormatException ) when ( 1 + ( 1 + ( 1 + ( 1 + ( 1 + ( 1 + ( 1 + ( 1 + t ) ) ) ) ) ) ) == 8 ) { t = 7; } t;", "7" )]
    [DataRow( "var ( a, b, c, d, e, f ) = ( 1, 2, 3, 4, 5, 6 ); var t = 0; try { t = 1 + int.Parse( \"x\" ); } catch ( FormatException ) when ( new[] { 1 }.Any( x => x + a + b + c + d + e + f + t == 22 ) ) { t = 7; } t;", "7" )]
    [DataRow( "try { int.Parse( \"x\" ); } catch ( FormatException e ) { try { e.Message.Length + int.Parse( \"y\" ); } catch ( FormatException g ) when ( e.Message != g.Message ) { 7; } }", "7" )]
    [DataRow( "Func<string, int> f = s => { try { return 1 + int.Parse( s ); } catch ( FormatException ) when ( s.Length == 1 ) { return 7; } }; f( \"x\" ) + f( \"1\" );", "9" )]
    [DataRow( "var t = 0; try { int.Parse( \"x\" ); } catch ( FormatException e ) when ( int.Parse( e.Message ) == 0 ) { t = 6; } catch { t += 7; } t;", "7" )]
    [DataRow( "var t = 0; try { int.Parse( \"x\" ); } catch ( FormatException e ) when ( ( t = 5 ) > 0 && int.Parse( \"1\" ) == 1 ) { t += e.Message.Length > 0 ? 2 : 0; } t;", "7" )]
    [DataRow( "int F( string s ) { try { return int.Parse( s ); } catch ( FormatException ) when ( int.Parse( s ) == 0 ) { return 6; } catch { return s.Length; } } F( \"x\" ) + F( \"6\" );", "7" )]
    [DataRow( "var t = 0; try { int.Parse( \"x\" ); } catch ( FormatException e ) when ( new[] { 1 }.Any( x => e.Message.Length > x ) ) { t = 7; } t;", "7" )]
    [DataRow( "var t = 0; try { int.Parse( \"x\" ); } catch ( FormatException e ) when ( new[] { 1 }.Any( x => e != null ) ) { t = e.Message.Length > 1 ? 7 : 1; } t;", "7" )]
    [DataRow( "var t = 0; try { int.Parse( \"x\" ); } catch ( FormatException e ) when ( e != null ) { var f = () => e.Message.Length > 1 ? 7 : 1; t = f(); } t;", "7" )]
    [DataRow( "var t = 0; try { int.Parse( \"x\" ); } catch ( FormatException e ) when ( e.Message.Length > 1 ) { var f = () => e.Message.Length > 1 ? 7 : 1; t = f(); } t;", "7" )]
    [DataRow( "var t = 0; try { int.Parse( \"x\" ); } catch ( FormatException e ) when ( ( e = null ) == null ) { t = e == null ? 7 : 1; } t;", "7" )]
    [DataRow( "var t = 0; try { int.Parse( \"x\" ); } catch ( FormatException e ) { var f = () => e.Message.Length > 1 ? 7 : 1; t = f(); } t;", "7" )]
    [DataRow( "try { int.Parse( \"x\" ); } catch ( FormatException e ) when ( e != null ) { try { int.Parse( \"yy\" ); } catch ( FormatException g ) when ( e.Message != g.Message ) { try { int.Parse( \"z\" ); } catch when ( e.Message.Length + 1 == g.Message.Length ) { e.Message.Length + 1 == g.Message.Length ? 7 : 1; } } }", "7" )]
    [DataRow( "try { int.Parse( \"x\" ); } catch ( FormatException e ) { try { int.Parse( \"y\" ); } catch ( FormatException ) when ( new[] { 1 }.Any( x => int.Parse( e.Message ) == x ) ) { 6; } catch { e.Message.Contains( \"'x'\" ) ? 7 : 1; } }", "7" )]
    public void When_ShouldCatch( string script, string expected ) => Check( script, expected );

    [TestMethod]
    public void When_ShouldLetAnotherExceptionPass()
    {
        const string script = "var t = 0; try { t += int.Parse( \"x\" ); } catch ( FormatException ) when ( t > 0 ) { t = 7; } t;";

        Assert.StartsWith( "FormatException", RunWithoutCompiler( script ) );
    }

    // Operators that take their value with "in"

    [TestMethod]
    [DataRow( "var m = new InMoney( 2 ); m << 3;", "16" )]
    [DataRow( "InMoney? m = new InMoney( 8 ); m >> 1;", "4" )]
    [DataRow( "InMoney? m = null; ( m << 1 ) == null;", "True" )]
    [DataRow( "var m = new InMoney( 2 ); m <<= 3; m;", "16" )]
    [DataRow( "InMoney? m = new InMoney( 2 ); m <<= 3; m;", "16" )]
    [DataRow( "var m = new InMoney( int.MaxValue ); try { checked( m + m ); 0; } catch ( OverflowException ) { 7; }", "7" )]
    [DataRow( "var m = new InMoney( int.MinValue ); try { checked( -m ); 0; } catch ( OverflowException ) { 7; }", "7" )]
    [DataRow( "var m = new InMoney( int.MaxValue ); try { checked( ++m ); 0; } catch ( OverflowException ) { 7; }", "7" )]
    [DataRow( "InMoney? m = new InMoney( int.MinValue ); try { checked( -m ); 0; } catch ( OverflowException ) { 7; }", "7" )]
    [DataRow( "InMoney? m = new InMoney( int.MaxValue ); try { checked( m++ ); 0; } catch ( OverflowException ) { 7; }", "7" )]
    [DataRow( "var m = new InMoney( int.MinValue ); -m;", "-2147483648" )]
    public void Operators_ShouldTakeAValueWithIn( string script, string expected ) => Check( script, expected );

    // Operators of a nullable value, whose type .NET doesn't know itself

    [TestMethod]
    [DataRow( "Int128 a = 8; int? n = 1; a >>> n;", "4" )]
    [DataRow( "Int128? a = 8; a >>> 1;", "4" )]
    [DataRow( "Int128? a = 8; int? n = 1; a >>> n;", "4" )]
    [DataRow( "Int128? a = null; ( a >>> 1 ) == null;", "True" )]
    [DataRow( "Int128 a = 8; int? n = null; ( a >>> n ) == null;", "True" )]
    [DataRow( "Int128? a = 8; a >>>= 1; a;", "4" )]
    [DataRow( "Int128? a = 8; a >>= 1; a <<= 3; a;", "32" )]
    [DataRow( "Int128? a = 8; a >> 1;", "4" )]
    [DataRow( "Int128? a = 8; a << 1;", "16" )]
    [DataRow( "Int128 a = 8; int? n = null; ( a << n ) == null;", "True" )]
    [DataRow( "Int128? a = 8; a + a;", "16" )]
    [DataRow( "Int128? a = 8; a + 1;", "9" )]
    [DataRow( "Int128? a = 8; 1 - a;", "-7" )]
    [DataRow( "Int128 a = 8; Int128? b = 3; a % b;", "2" )]
    [DataRow( "Int128? a = 8; ( a + null ) == null;", "True" )]
    [DataRow( "Int128? a = 12; ( a & 10 ) | 1;", "9" )]
    [DataRow( "Int128? a = 12; a ^ 10;", "6" )]
    [DataRow( "Int128? a = 8; -a;", "-8" )]
    [DataRow( "Int128? a = 8; +a;", "8" )]
    [DataRow( "Int128? a = 8; ~a;", "-9" )]
    [DataRow( "Int128? a = null; ( -a ) == null;", "True" )]
    [DataRow( "Int128? a = 8; a += 2; a *= 3; a;", "30" )]
    [DataRow( "Int128? a = 8; a++; ++a; a--; a;", "9" )]
    [DataRow( "Int128? a = 8; a > 7 && a == 8 && a != null && !( a < null );", "True" )]
    [DataRow( "Int128? a = 8; checked( a + 1 );", "9" )]
    [DataRow( "Int128? a = Int128.MaxValue; try { checked( a + 1 ); 0; } catch ( OverflowException ) { 7; }", "7" )]
    [DataRow( "UInt128? a = (UInt128) 8; ( a + (UInt128) 1 ) >>> 1;", "4" )]
    [DataRow( "RefMoney? m = new RefMoney( 2 ); m + m;", "4" )]
    [DataRow( "RefMoney? m = new RefMoney( 2 ); m * 3;", "6" )]
    [DataRow( "RefMoney? m = new RefMoney( 2 ); m + 5;", "7" )]
    [DataRow( "RefMoney? m = null; ( m + m ) == null;", "True" )]
    [DataRow( "RefMoney? m = new RefMoney( 2 ); m += new RefMoney( 1 ); m++; -m;", "-4" )]
    [DataRow( "RefMoney? m = new RefMoney( 2 ); m < new RefMoney( 3 );", "True" )]
    [DataRow( "var n = 0; var f = () => { n++; (Int128?) 5; }; ( f() + f() ).ToString() + n;", "102" )]
    [DataRow( "decimal? d = 8m; d + 1;", "9" )]
    [DataRow( "TimeSpan? t = TimeSpan.FromSeconds( 1 ); ( t + t ).Value.TotalSeconds;", "2" )]
    [DataRow( "DateTime? d = new DateTime( 2026, 1, 2 ); ( d - new DateTime( 2026, 1, 1 ) ).Value.TotalDays;", "1" )]
    [DataRow( "Int128? a = Int128.MinValue; try { checked( -a ); 0; } catch ( OverflowException ) { 7; }", "7" )]
    [DataRow( "Int128? a = Int128.MaxValue; try { checked( a++ ); 0; } catch ( OverflowException ) { 7; }", "7" )]
    [DataRow( "Int128? a = Int128.MaxValue; a++; a == Int128.MinValue;", "True" )]
    public void Operators_ShouldTakeANullableValue( string script, string expected ) => Check( script, expected );

    // Delegates

    [TestMethod]
    [DataRow( "var l = new List<int>(); Action a = () => l.Add( 1 ); Action b = () => l.Add( 2 ); var both = (Action) Delegate.Combine( a, b ); both(); string.Join( \",\", l );", "1,2" )]
    [DataRow( "var l = new List<int>(); Action<int> a = x => l.Add( x ); Action<int> b = x => l.Add( x + 1 ); var all = (Action<int>) Delegate.Combine( new Delegate[] { a, b, a } ); all = (Action<int>) Delegate.Remove( all, b ); all.Invoke( 5 ); string.Join( \",\", l );", "5,5" )]
    [DataRow( "Func<int> a = () => 1; Func<int> b = () => throw new FormatException(); var both = (Func<int>) Delegate.Combine( a, b ); try { both(); } catch ( FormatException ) { 7; }", "7" )]
    [DataRow( "var f = () => { }; f(); f.GetType().Name;", "Action" )]
    [DataRow( "object f = (Predicate<int>) ( x => x > 1 ); f.GetType().Name;", "Predicate`1" )]
    [DataRow( "Delegate f = (Predicate<int>) ( x => x > 1 ); f.DynamicInvoke( new object[] { 2 } ).ToString();", "True" )]
    [DataRow( "var f = (Predicate<int>) ( x => x > 1 ); f.Method.ReturnType.Name;", "Boolean" )]
    [DataRow( "var n = 0; Func<int> f = () => ++n; var same = f.Equals( f ); $\"{same} {n}\";", "True 0" )]
    [DataRow( "var n = 0; Func<int> f = () => ++n; f.GetHashCode(); f.GetInvocationList().Length + n + \"\";", "1" )]
    [DataRow( "object o = 5; o.ToString() + o.GetType().Name + o.Equals( 5 );", "5Int32True" )]
    [DataRow( "object o = null; try { o.ToString(); } catch ( NullReferenceException ) { \"none\"; }", "none" )]
    public void Delegate_ShouldBeItself_AndNotRunItsLambda( string script, string expected ) => Check( script, expected );

    // The same result compiled, in the interpreter of an app that can compile, and without a compiler

    private static void Check( string script, string expected )
    {
        var lambda = Xs.ParseLambda<Func<object>>( script );

        Assert.AreEqual( expected, $"{HyperbeeCompiler.Compile( lambda )()}", "Hyperbee" );
        Assert.AreEqual( expected, $"{lambda.Compile()()}", ".NET" );
        Assert.AreEqual( expected, $"{lambda.Compile( preferInterpretation: true )()}", "interpreter" );
        Assert.AreEqual( expected, RunWithoutCompiler( script ), "without a compiler" );
    }

    private static string RunWithoutCompiler( string script )
    {
        lock ( _app )
        {
            _app.StandardInput.WriteLine( JsonSerializer.Serialize( script ) );
            _app.StandardInput.Flush();

            return JsonSerializer.Deserialize<string>( _app.StandardOutput.ReadLine() ?? throw new InvalidOperationException( "The app ended." ) );
        }
    }
}
