using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// The C# syntax of <see cref="CSharpSyntaxTests"/> where it is wrong, and where C# has nothing to
/// compare with: async and enumerable blocks, and a script that a host can interrupt.
/// </summary>
[TestClass]
public class CSharpSyntaxErrorTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "const int x = 5; x = 6;", "cannot be changed" )]
    [DataRow( "const int x = 5; x++;", "cannot be changed" )]
    [DataRow( "const int x = 5; x += 1;", "cannot be changed" )]
    [DataRow( "const int x;", "Invalid constant" )]
    [DataRow( "const int x, y = 2;", "Invalid constant" )]
    [DataRow( "const int x = 1, y;", "Invalid constant" )]
    [DataRow( "int x, 5;", "Invalid termination" )]
    [DataRow( "int x, y", "Invalid termination" )]
    [DataRow( "int x, x;", "x" )]
    [DataRow( "void x, y;", "void" )]
    [DataRow( "int x = \"a\";", "'string'" )]
    [DataRow( "int x = 1.5;", "'double'" )]
    [DataRow( "int x = 5000000000;", "5000000000 doesn't fit in an 'int'" )]
    [DataRow( "int x = 1; int x = 2;", "x" )]
    [DataRow( "void x = 5;", "void" )]
    [DataRow( "99999999999999999999;", "too large" )]
    [DataRow( "0x1FFFFFFFFFFFFFFFF;", "too large" )]
    [DataRow( "5?.ToString();", null )]
    [DataRow( "true ? 1 : \"a\";", null )]
    [DataRow( "1 ? 2 : 3;", null )]
    [DataRow( "true ? 1;", null )]
    [DataRow( "( if ( true ) 1; else \"a\"; ).GetType();", "has no value" )]
    [DataRow( "Console.WriteLine().ToString();", "has no value" )]
    [DataRow( "nameof( missing );", "missing" )]
    [DataRow( "typeof( NoSuchType );", null )]
    [DataRow( "1; /* no end", null )]
    [DataRow( "@\"no end;", null )]
    [DataRow( "$\"a{1\";", null )]
    [DataRow( "do { 1; };", "while" )]
    [DataRow( "do { 1; } while;", null )]
    [DataRow( "try { 1; } catch ( Exception ) when { 2; }", "'when' needs a condition" )]
    [DataRow( "try { 1; } catch ( Exception ) when true { 2; }", "'when' needs a condition" )]
    [DataRow( "try { 1; } catch ( Exception ) when () { 2; }", "'when' needs a condition" )]
    [DataRow( "try { 1; } catch ( Exception ) when ( 5 ) { 2; }", "'when' needs a condition" )]
    [DataRow( "try { 1; } catch ( Exception ) when ( true { 2; }", "'when' needs a condition" )]
    [DataRow( "try { 1; } catch ( Exception ) when ( missing ) { 2; }", null )]
    [DataRow( "var x = 1; `{x:D2`; var y = `a}`;", "no closing '}'" )]
    [DataRow( "var x = 1; $\"{x:D2\"; var y = $\"a}\";", "no closing '}'" )]
    [DataRow( "try { 1; } catch when { 2; }", "'when' needs a condition" )]
    [DataRow( "try { 1; } catch ( NoSuchType ) { 2; }", "The type 'NoSuchType' does not exist" )]
    [DataRow( "try { 1; } catch ( Exception e ) when ( e.Missing ) { 2; }", "Missing" )]
    [DataRow( "try { 1; } catch ( Exception e ) { 2; } e;", null )]
    [DataRow( "try { 1; } catch ( Exception e ) when ( e.Message is string m ) { 2; } m;", null )]
    [DataRow( "try { 1; } catch () { 2; }", null )]
    [DataRow( "try { 1; } catch ( Exception", null )]
    [DataRow( "try { 1; } catch", null )]
    [DataRow( "try { 1; }", null )]
    [DataRow( "for ( ; 5; ) { }", null )]
    [DataRow( "for ( ; ) { }", null )]
    [DataRow( "for ( ) { }", null )]
    [DataRow( "for ( ; ; ; ) { }", null )]
    [DataRow( "break;", "outside of a loop or switch" )]
    [DataRow( "switch ( 1 ) { case 1: continue; }", "outside of a loop" )]
    [DataRow( "loop { var f = () => { break; }; }", null )]
    [DataRow( "var f = x => x;", "can't be inferred" )]
    [DataRow( "x => x;", "can't be inferred" )]
    [DataRow( "var f = ( a, b ) => a;", "can't be inferred" )]
    [DataRow( "Func<int, int> f = x => x.Missing;", "Missing" )]
    [DataRow( "Func<int, int> f = ( x, y ) => x;", "can't be a" )]
    [DataRow( "new List<int>().Select( x => x.Missing );", "Missing" )]
    [DataRow( "object o = x => x;", "can't be a" )]
    [DataRow( "int.TryParse( \"5\", out 5 );", "TryParse" )]
    [DataRow( "int.TryParse( \"5\", n );", "TryParse" )]
    [DataRow( "int.TryParse( \"5\", out missing );", "'out' needs a variable" )]
    [DataRow( "const int n = 1; int.TryParse( \"5\", out n );", "cannot be changed" )]
    [DataRow( "Math.Max( out var x, 1 );", "Max" )]
    [DataRow( "long n; int.TryParse( \"5\", out n );", "TryParse" )]
    [DataRow( "int.TryParse( \"5\", ref missing );", "'ref' needs a variable" )]
    [DataRow( "out var x;", "Invalid syntax" )]
    [DataRow( "object o = 5; o is 1 or int n;", "can't declare a variable" )]
    [DataRow( "int x = 5; x is \"a\";", "can't be compared" )]
    [DataRow( "int x = 5; var y = 6; x is y;", "needs a constant" )]
    [DataRow( "string s = \"\"; s is { Missing: 1 };", "Missing" )]
    [DataRow( "object o = 5; o is NoSuchType t;", "The name 'NoSuchType' does not exist" )]
    [DataRow( "object o = 5; o is int n and string n;", "can't be a" )]
    [DataRow( "object o = 5; o is;", "Invalid pattern" )]
    [DataRow( "string s = \"\"; s is > 5;", "can't be compared" )]
    [DataRow( "object o = 5; o is { Length: };", "Invalid pattern" )]
    [DataRow( "5 switch { };", "at least one arm" )]
    [DataRow( "5 switch { 1 => 2 3 => 4 };", "after an arm" )]
    [DataRow( "5 switch { 1 2 };", "expected '=>'" )]
    [DataRow( "var r = 5 switch { 1 => 2, _ => \"a\" };", "no common type" )]
    [DataRow( "5 switch { \"a\" => 1, _ => 2 };", "can't be compared" )]
    [DataRow( "5 switch { _ => 1", "after an arm" )]
    [DataRow( "5 switch { 1 when 5 => 1, _ => 2 };", "needs a condition" )]
    [DataRow( "( 5 switch { 1 => throw new Exception(), _ => throw new Exception() } ).ToString();", "no common type" )]
    [DataRow( "( true ? 1 : \"a\" ).ToString();", "no common type" )]
    [DataRow( "( true ? 1 : \"a\" )[0];", "no common type" )]
    [DataRow( "( true ? 1 : \"a\" )( 1 );", "no common type" )]
    [DataRow( "( x => x ).ToString();", "can't be inferred here" )]
    [DataRow( "new int[] { 1 }.Where( x => x 5 );", "Unexpected text in the body of a lambda." )]
    [DataRow( "string s = \"\"; s ?? throw 5;", "exception type" )]
    [DataRow( "throw 5;", "exception type" )]
    [DataRow( "true ? throw new Exception() : throw new Exception();", "no common type" )]
    [DataRow( "var x = throw new Exception();", "has no value" )]
    [DataRow( "1 + throw new Exception();", null )]
    [DataRow( "using var x = 5;", "IDisposable" )]
    [DataRow( "using var x;", "Invalid syntax" )]
    [DataRow( "using x = new System.IO.MemoryStream();", "Invalid syntax" )]
    [DataRow( "{ using var x = new System.IO.MemoryStream(); } x.Length;", "The name 'x.Length' does not exist" )]
    [DataRow( "using var x = new System.IO.MemoryStream(); x = null;", "cannot be changed" )]
    [DataRow( "using ( var x = new System.IO.MemoryStream() ) { x = null; }", "cannot be changed" )]
    [DataRow( "using ( System.IO.MemoryStream x = new System.IO.MemoryStream() ) { x = null; }", "cannot be changed" )]
    [DataRow( "switch ( 5 ) { case int n: case 6: n; }", "The name 'n' does not exist" )]
    [DataRow( "switch ( 5 ) { case > \"a\": 1; }", "constant number" )]
    public void WrongSyntax_ShouldBeRefused( string script, string message )
    {
        Exception error = null;

        try
        {
            Xs.Parse( script );
        }
        catch ( Exception ex )
        {
            error = ex;
        }

        Assert.IsNotNull( error, $"'{script}' was accepted." );
        Assert.IsNotInstanceOfType<NullReferenceException>( error );

        if ( message != null )
            Assert.Contains( message, error.Message );
    }

    [TestMethod]
    [DataRow( "async { int x = 1; long y = x; y += await Task.FromResult( 5 ); y; };", 6L )]
    [DataRow( "async { int? x = null; x ?? await Task.FromResult( 7 ); };", 7 )]
    [DataRow( "async { string s = null; int? n = s?.Length; n == null ? await Task.FromResult( 1 ) : 2; };", 1 )]
    [DataRow( "async { var t = 0; do { t += await Task.FromResult( 5 ); if ( t == 10 ) continue; } while ( t < 20 ); t; };", 20 )]
    [DataRow( "async { var t = 0; for ( int i = 0; i < 4; i++ ) { switch ( i ) { case 1: t += await Task.FromResult( 10 ); break; case 2: continue; default: if ( i == 3 ) break; t += 1; break; } } t; };", 11 )]
    [DataRow( "async { $\"{await Task.FromResult( 5 )}!\"; };", "5!" )]
    [DataRow( "var e = enumerable { for ( int i = 0; i < 3; i++ ) { yield i > 1 ? 10 : i; } }; e.Sum();", 11 )]
    [DataRow( "var e = enumerable { var i = 0; do { yield i; i++; } while ( i < 4 ); }; e.Sum();", 6 )]
    [DataRow( "var e = enumerable { for ( int i = 0; i < 4; i++ ) { switch ( i ) { case 1: break; default: yield i; break; } } }; e.Sum();", 5 )]
    [DataRow( "async { int.TryParse( await Task.FromResult( \"5\" ), out var n ) ? n : 0; };", 5 )]
    [DataRow( "async { int.TryParse( \"5\", out var n ); await Task.Yield(); n + 1; };", 6 )]
    [DataRow( "async { object o = await Task.FromResult( (object) \"abc\" ); o is string { Length: > 2 } s ? s.Length : 0; };", 3 )]
    [DataRow( "async { object o = \"abc\"; if ( o is string s ) { await Task.Yield(); s.Length; } else { 0; } };", 3 )]
    [DataRow( "async { ( await Task.FromResult( 5 ) ) switch { 1 => 0, > 3 and var n => n * 2, _ => -1 }; };", 10 )]
    [DataRow( "async { int x = 5; x switch { 5 => await Task.FromResult( 7 ), _ => await Task.FromResult( 8 ) }; };", 7 )]
    [DataRow( "async { string s = null; try { s ?? throw new ArgumentException( await Task.FromResult( \"ab\" ) ); } catch ( ArgumentException e ) { e.Message; } };", "ab" )]
    [DataRow( "async { var l = new List<int> { 1, 2 }; await Task.Yield(); l.Select( x => x * 2 ).Sum(); };", 6 )]
    [DataRow( "async { Func<int, Task<int>> f = x => Task.FromResult( x + 1 ); await f( 4 ); };", 5 )]
    [DataRow( "async { using var m = new System.IO.MemoryStream(); await Task.Yield(); m.WriteByte( 1 ); m.Length; };", 1L )]
    [DataRow( "var m = new System.IO.MemoryStream(); await async { using var c = m; await Task.Yield(); c.WriteByte( 1 ); }; m.CanWrite;", false )]
    [DataRow( "var e = enumerable { foreach ( var s in new[] { \"1\", \"x\", \"3\" } ) { if ( int.TryParse( s, out var n ) ) yield n; } }; e.Sum();", 4 )]
    [DataRow( "var e = enumerable { foreach ( var o in new object[] { 1, \"ab\", null } ) { yield o switch { int i => i, string { Length: var n } => n * 10, _ => 100 }; } }; e.Sum();", 121 )]
    [DataRow( "var e = enumerable { foreach ( var o in new object[] { 1, \"ab\" } ) { switch ( o ) { case int i when i > 0: yield i; break; case string s: yield s.Length; break; } } }; e.Sum();", 3 )]
    [DataRow( "async { var r = 0; try { await Task.FromException( new ArgumentException( \"abc\" ) ); } catch { r = 5; } r; };", 5 )]
    [DataRow( "async { var r = 0; try { await Task.FromException( new ArgumentException( \"abc\" ) ); } catch ( ArgumentException e ) when ( e.Message.Length == 3 ) { r = await Task.FromResult( e.Message.Length ); } r; };", 3 )]
    [DataRow( "async { var r = 0; try { await Task.FromException( new ArgumentException( \"abc\" ) ); } catch ( Exception e ) when ( e.Message == \"x\" ) { r = 1; } catch { r = await Task.FromResult( 2 ); } r; };", 2 )]
    [DataRow( "async { var n = await Task.FromResult( 5 ); var r = 0; try { throw new Exception( \"12\" ); } catch ( Exception e ) when ( n == 5 && int.TryParse( e.Message, out var v ) ) { await Task.Yield(); r = v; } r; };", 12 )]
    [DataRow( "async { var i = 0; for ( ; ; ) { i += await Task.FromResult( 2 ); if ( i > 6 ) break; } i; };", 8 )]
    [DataRow( "async { var i = 0; for ( ; i < 5; ) { i += await Task.FromResult( 2 ); } i; };", 6 )]
    [DataRow( "var e = enumerable { for ( var i = 1; ; i++ ) { if ( i > 3 ) break; yield i; } }; e.Sum();", 6 )]
    [DataRow( "var e = enumerable { var i = 0; for ( ; ; ) { yield i++; if ( i == 4 ) break; } }; e.Sum();", 6 )]
    [DataRow( "var m = new System.IO.MemoryStream(); var e = enumerable { using var c = m; yield 1; yield 2; }; var t = e.Sum(); m.CanWrite ? 0 : t;", 3 )]
    [DataRow( "var e = enumerable { yield 1; yield 2; }; e.Where( x => x > 1 ).Select( x => x * 5 ).Sum();", 10 )]
    public void Syntax_ShouldWork_InsideAsyncAndEnumerableBlocks( string script, object expected )
    {
        var body = Xs.Parse( script );

        foreach ( var text in new[] { script, body.ToXS( new XsVisitorConfig( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] ) ) } )
        {
            var lambda = Lambda<Func<object>>( Convert( Parse( text ), typeof( object ) ) );

            Assert.AreEqual( expected, Value( HyperbeeCompiler.Compile( lambda )() ), text );
            Assert.AreEqual( expected, Value( lambda.Compile()() ), text );
        }
    }

    private static System.Linq.Expressions.Expression Parse( string text )
    {
        try
        {
            return Xs.Parse( text );
        }
        catch ( Exception ex )
        {
            throw new InvalidOperationException( $"{ex.Message}\n{text}" );
        }
    }

    private static object Value( object result ) => result is Task ? ((dynamic) result).GetAwaiter().GetResult() : result;
}
