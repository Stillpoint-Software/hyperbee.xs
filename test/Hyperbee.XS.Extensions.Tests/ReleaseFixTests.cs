using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Scripts that gave a wrong answer, were refused, or got a message that did not help, in 1.13.0 or in the new syntax.
/// </summary>
[TestClass]
public class ReleaseFixTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    // "case double.NaN:" matches NaN, as "is" and a switch expression do

    [TestMethod]
    [DataRow( "var n = double.NaN; switch ( n ) { case double.NaN: 42; default: 1; }" )]
    [DataRow( "var n = float.NaN; switch ( n ) { case float.NaN: 42; default: 1; }" )]
    [DataRow( "var n = double.NaN; switch ( n ) { case float.NaN: 42; default: 1; }" )]
    [DataRow( "double? n = double.NaN; switch ( n ) { case null: 1; case double.NaN: 42; default: 2; }" )]
    [DataRow( "object n = double.NaN; switch ( n ) { case double.NaN: 42; default: 1; }" )]
    [DataRow( "const double k = double.NaN; var n = double.NaN; switch ( n ) { case k: 42; default: 1; }" )]
    [DataRow( "var n = double.NaN; switch ( n ) { case 0.0 / 0.0: 42; default: 1; }" )]
    [DataRow( "var n = double.NaN; switch ( n ) { case 1.0: case double.NaN: 42; default: 1; }" )]
    [DataRow( "var n = double.NaN; var r = 0; switch ( n ) { case 1.0: r = 1; break; case double.NaN: r = 42; break; default: r = 2; break; } r;" )]
    [DataRow( "var n = 5.0; switch ( n ) { case double.NaN: 1; case 5.0: 42; default: 2; }" )]
    [DataRow( "double? n = null; switch ( n ) { case double.NaN: 1; default: 42; }" )]
    [DataRow( "double? n = double.NaN; n is double.NaN ? 42 : 1;" )]
    [DataRow( "double? n = null; n is double.NaN ? 1 : 42;" )]
    [DataRow( "double? n = null; n switch { double.NaN => 1, null => 42, _ => 2 };" )]
    [DataRow( "const double k = double.NaN; var n = double.NaN; n is k ? 42 : 1;" )]
    [DataRow( "var n = double.NaN; n switch { 0.0 / 0.0 => 42, _ => 1 };" )]
    [DataRow( "var n = double.NaN; n is not double.NaN ? 1 : 42;" )]
    public void Case_ShouldMatchNaN( string script ) => AssertResult( script );

    [TestMethod]
    public void Case_ShouldNotRepeatNaN()
    {
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( "var n = 1.0; switch ( n ) { case double.NaN: 1; case double.NaN: 2; default: 3; }" ) );
        StringAssert.Contains( exception.Message, "never runs" );
    }

    // An async block can be empty

    [TestMethod]
    [DataRow( "var t = async { }; t.Wait(); t.IsCompleted ? 42 : 0;" )]
    [DataRow( "Func<Task> f = () => async { }; f().Wait(); 42;" )]
    [DataRow( "async { await async { }; return 42; }.Result;" )]
    [DataRow( "async { int F() => 1; }.Wait(); 42;" )]
    [DataRow( "async { /* nothing */ }.Wait(); 42;" )]
    public void AsyncBlock_CanBeEmpty( string script ) => AssertResult( script );

    // A tuple type after "as", "as?" and "out"

    [TestMethod]
    [DataRow( "object o = ( 40, 2 ); var t = o as ( int, int ); t.Item1 + t.Item2;" )]
    [DataRow( "object o = ( 40, 2 ); var t = o as ( int a, int b ); t.a + t.b;" )]
    [DataRow( "object o = ( 40, 2 ); ( o as ( int a, int b ) ).a + 2;" )]
    [DataRow( "object o = ( 40, 2 ); var t = o as? ( int a, int b ); t.Value.a + t.Value.b;" )]
    [DataRow( "object o = ( 40, 2 ); var t = o as ( int a, int b )?; t.Value.a + t.Value.b;" )]
    [DataRow( "object o = \"x\"; ( o as? ( int, int ) ) == null ? 42 : 1;" )]
    [DataRow( "object o = \"x\"; o as? ( int, int ) == null ? 42 : 1;" )]
    [DataRow( "object o = new[] { ( 40, 2 ) }; var t = o as ( int a, int b )[]; t[0].a + t[0].b;" )]
    [DataRow( "object o = ( ( 40, 1 ), 2 ); var t = o as ( ( int a, int ) p, int q ); t.p.a + t.q;" )]
    [DataRow( "( 40, null ) as ( long, string ) is ( var a, null ) ? a as int + 2 : 0;" )]
    [DataRow( "var out = 40; Math.Abs( out ) + 2;" )]
    [DataRow( "var out = 40; Math.Max( ( out ), 2 ) + 2;" )]
    [DataRow( "( 40, 2 ) as ( long, long ) is ( var a, var b ) ? ( a + b ) as int : 0;" )]
    [DataRow( "var d = new Dictionary<string, ( int a, int b )> { { \"k\", ( 40, 2 ) } }; d.TryGetValue( \"k\", out ( int x, int y ) v ); v.x + v.y;" )]
    [DataRow( "var d = new Dictionary<string, ( int, int )> { { \"k\", ( 40, 2 ) } }; d.TryGetValue( \"k\", out ( int, int ) v ); v.Item1 + v.Item2;" )]
    [DataRow( "var d = new Dictionary<string, ( int, int )[]> { { \"k\", new[] { ( 40, 2 ) } } }; d.TryGetValue( \"k\", out ( int a, int b )[] v ); v[0].a + v[0].b;" )]

    // These already worked, and read almost the same

    [DataRow( "var out = ( int x, int y ) => x + y; Math.Abs( out( 40, 2 ) );" )]
    [DataRow( "var out = ( int x, int y ) => x + y; var a = 40; var b = 2; Math.Abs( out( a, b ) );" )]
    [DataRow( "object o = 42; o as int;" )]
    [DataRow( "object o = 40; ( o as int ) + 2;" )]
    public void TupleType_ShouldFollowAsAndOut( string script ) => AssertResult( script );

    // Names that are ignored. "^" marks the one that the warning has to show.

    [TestMethod]
    [DataRow( "( int, int ) p = ( ^x: 1, y: 2 ); p;" )]
    [DataRow( "( int x, int ) p = ( x: 1, ^y: 2 ); p;" )]
    [DataRow( "var p = ( 1, 2 ); p = ( ^x: 1, y: 2 ); p;" )]
    [DataRow( "( ( int, int ), int ) p = ( ( ^x: 1, y: 2 ), 3 ); p;" )]
    [DataRow( "int F( ( int x, int y ) t ) => t.x; F( ( ^y: 1, x: 2 ) );" )]
    [DataRow( "int F( ( int, int ) t ) => t.Item1; F( ( ^y: 1, x: 2 ) );" )]
    [DataRow( "Func<( int x, int y ), int> f = t => t.x; f( ( ^y: 1, x: 2 ) );" )]
    [DataRow( "var l = new List<( int x, int y )>(); l.Add( ( ^y: 1, x: 2 ) );" )]
    [DataRow( "var l = new List<( int x, int y )> { ( ^y: 1, x: 2 ) }; l;" )]
    [DataRow( "var l = new List<( int, int )>(); l.Add( ( ^y: 1, x: 2 ) );" )]
    [DataRow( "HostNames.Take( ( ^y: 1, x: 2 ) );" )]
    [DataRow( "1.TakeNames( ( ^y: 1, x: 2 ) );" )]
    [DataRow( "new HostNames( ( ^y: 1, x: 2 ) );" )]
    [DataRow( "HostNames.Many( ( x: 1, y: 2 ), ( ^y: 1, x: 2 ) );" )]
    [DataRow( "Enumerable.Repeat<( int x, int y )>( ( ^y: 1, x: 2 ), 3 );" )]
    [DataRow( "Func<int, ( int x, int y )> f = v => ( ^y: v, x: 2 ); f( 1 );" )]
    [DataRow( "Func<int, ( int x, int y )> f = v => { return ( ^y: v, x: 2 ); }; f( 1 );" )]
    [DataRow( "Func<int, ( int x, int y )> f = ( int v ) => ( ^y: v, x: 2 ); f( 1 );" )]
    [DataRow( "HostNames.Make( v => ( ^y: v, x: 2 ) );" )]
    [DataRow( "Func<int, ( long x, int y )> f = v => { if ( v > 1 ) { return ( ^y: v, x: 2 ); } return ( 1, 2 ); }; f( 1 );" )]
    [DataRow( "( ( int x, int y ), int ) p = ( ( ^y: 1, x: 2 ), 3 ); p;" )]
    [DataRow( "( int x, int y )? p = ( ^y: 1, x: 2 ); p;" )]
    [DataRow( "List<( int, int )> l = [( ^x: 1, y: 2 )]; l;" )]
    [DataRow( "new ( int, int )[] { ( ^x: 1, y: 2 ) };" )]
    [DataRow( "( int x, int y ) F() => ( ^y: 1, x: 2 ); F();" )]
    [DataRow( "( ^y: 1, x: 2 ) as ( int x, int y );" )]
    public void IgnoredName_ShouldGiveAWarning( string marked )
    {
        var offset = marked.IndexOf( '^' );
        var warning = GetWarnings( marked.Remove( offset, 1 ) ).Single();

        StringAssert.Contains( warning.Message, $"The name '{marked[offset + 1]}' is ignored" );
        Assert.AreEqual( offset + 1, warning.Column );
    }

    [TestMethod]
    [DataRow( "int F( ( int x, int y ) t ) => t.x; F( ( x: 1, y: 2 ) );" )]
    [DataRow( "int F( ( int x, int y ) t ) => t.x; F( ( 1, 2 ) );" )]
    [DataRow( "int F( ( int x, int y ) t, int a, int b, int c, int d, int e, int f, int g, int h, int i, int j, int k, int l, int m, int n, int o, int p, int q ) => t.x; F( ( x: 1, y: 2 ), 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 );" )]
    [DataRow( "var l = new[] { 1 }.Select( v => ( a: v, b: 2 ) ).ToList(); l.Add( ( a: 1, b: 2 ) );" )]
    [DataRow( "new[] { 1 }.Select( v => ( a: v, b: 2 ) ).ToList();" )]
    [DataRow( "Enumerable.Repeat( ( a: 1, b: 2 ), 3 );" )]
    [DataRow( "Tuple.Create( ( a: 1, b: 2 ) );" )]
    [DataRow( "object o = ( a: 1, b: 2 ); o;" )]
    [DataRow( "object.Equals( ( a: 1, b: 2 ), null );" )]
    [DataRow( "var ( p, q ) = ( ( a: 1, b: 2 ), 3 ); p.a;" )]
    [DataRow( "var ( p, q ) = ( a: 1, b: 2 ); p;" )]
    [DataRow( "var d = new Dictionary<string, ( int a, int b )>(); d.Add( \"k\", ( a: 1, b: 2 ) ); d[\"m\"] = ( a: 3, b: 4 );" )]
    [DataRow( "var x = 1; var y = 2; ( int, int ) p = ( x, y ); p;" )]
    [DataRow( "HostNames.Take( ( x: 1, y: 2 ) );" )]
    [DataRow( "HostNames.Make( v => ( x: v, y: 2 ) );" )]
    [DataRow( "HostNames.Many( ( x: 1, y: 2 ), ( x: 1, y: 2 ) );" )]
    [DataRow( "var rows = new HostRows(); rows.Add( ( x: 1, y: 2 ) );" )]
    [DataRow( "new[] { ( a: 1, b: 2 ), ( c: 1, d: 2 ) };" )]
    [DataRow( "new[] { 1 }.ToDictionary( v => ( a: v, b: 2 ), v => ( c: v, d: 2 ) );" )]
    [DataRow( "new[] { 1 }.Aggregate( ( a: 0, b: 0 ), ( t, v ) => ( a: t.a + v, b: t.b ) );" )]
    [DataRow( "var f = ( int v ) => ( a: v, b: 2 ); f( 1 ).a;" )]
    [DataRow( "Func<int, object> f = v => ( a: v, b: 2 ); f( 1 );" )]
    public void UsedName_ShouldGiveNoWarning( string script ) => Assert.IsEmpty( GetWarnings( script ), script );

    // Messages say what the script says

    [TestMethod]
    [DataRow( "var t = ( a: 1, b: 2 ); 5 is t.a;", "found t.a." )]
    [DataRow( "var t = ( a: 1, b: 2 ); 5 switch { t.a => 1, _ => 2 };", "found t.a." )]
    [DataRow( "var t = ( a: 1, b: 2 ); 5 is > t.a;", "found t.a." )]
    [DataRow( "var t = ( a: 1, b: 2 ); t.a?.ToString();", "found a 'System.Int32'." )]
    [DataRow( "Math?.PI;", "found the type 'System.Math'." )]
    [DataRow( "var x = 1; 5 is x + 1;", "found x + 1." )]
    [DataRow( "var a = new { A = 1 }; int x = a; x;", "'<anonymous type: System.Int32 A>'" )]
    [DataRow( "var a = new { A = 1, B = \"x\" }; Math.Abs( a );", "'<anonymous type: System.Int32 A, System.String B>'" )]
    [DataRow( "var a = new[] { new { A = 1 } }; a.Foo;", "'<anonymous type: System.Int32 A>[]'" )]
    [DataRow( "var a = new { A = new { B = 1 } }; a.C;", "'<anonymous type: <anonymous type: System.Int32 B> A>'" )]
    [DataRow( "var a = new { A = new List<int[,]>() }; a.C;", "'<anonymous type: System.Collections.Generic.List`1[System.Int32[,]] A>'" )]
    [DataRow( "var a = [ new { A = 1, B = 2 } ]; a.C;", "'System.Collections.Generic.List`1[<anonymous type: System.Int32 A, System.Int32 B>]'" )]
    [DataRow( "var a = new { A = 1 }; a + 1;", "'<anonymous type: System.Int32 A>'" )]
    [DataRow( "var a = new { A = 1 }; var b = new { B = 2 }; a = b;", "'<anonymous type: System.Int32 A>' can't be set to a value of type '<anonymous type: System.Int32 B>'" )]
    [DataRow( "throw new { A = 1 };", "<anonymous type: System.Int32 A>" )]
    public void Message_ShouldUseTheNamesOfTheScript( string script, string expected )
    {
        var message = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) ).Message;

        StringAssert.Contains( message, expected );
        Assert.DoesNotContain( "AnonymousType|", message );
    }

    [TestMethod]
    public void Warning_ShouldUseTheNamesOfTheScript()
    {
        var warning = GetWarnings( "var a = new { A = 1 }; var b = a is string; b;" ).Single();
        StringAssert.Contains( warning.Message, "'<anonymous type: System.Int32 A>'" );
    }

    // The type of an anonymous object has no name to write

    [TestMethod]
    [DataRow( "var ( a, b ) = ( new[] { new { A = 40 } }, 2 ); a[0].A + b;" )]
    [DataRow( "var ( a, b ) = ( [ new { A = 40 } ], 2 ); a[0].A + b;" )]
    [DataRow( "var ( a, b ) = ( new[] { new[] { new { A = 40 } } }, 2 ); a[0][0].A + b;" )]
    [DataRow( "var ( a, b ) = ( new { A = new[] { new { B = 40 } } }, 2 ); a.A[0].B + b;" )]
    [DataRow( "var ( a, b ) = ( ( x: new { A = 40 }, y: 1 ), 2 ); a.x.A + b;" )]
    [DataRow( "var ( a, b ) = ( new Dictionary<string, int> { { \"k\", 40 } }.Select( p => new { p.Key, p.Value } ).ToArray(), 2 ); a[0].Value + b;" )]
    [DataRow( "var ( a, b ) = ( new[] { 40 }.Select( v => new { A = v } ), 2 ); a.First().A + b;" )]
    [DataRow( "var ( a, b ) = ( new { A = 40 }, 2 ); a.A + b;" )]
    public void Writer_ShouldDeclareWhatHoldsAnonymousObjects( string script )
    {
        AssertResult( script );
        AssertResult( Xs.Parse( script ).ToXS( WriterConfig ) );
    }

    private static List<XsWarning> GetWarnings( string script )
    {
        var warnings = new List<XsWarning>();
        Xs.Parse( script, null, new XsCompileOptions { Warnings = warnings } );
        return warnings;
    }

    private static void AssertResult( string script )
    {
        var hyperbee = HyperbeeCompiler.Compile( Lambda( script ) )();
        var system = Lambda( script ).Compile()();
        var interpreted = Lambda( script ).Compile( preferInterpretation: true )();
        var written = Lambda( Xs.Parse( script ).ToXS( WriterConfig ) ).Compile()();

        Assert.AreEqual( (42, 42, 42, 42), (hyperbee, system, interpreted, written), script );

        static Expression<Func<int>> Lambda( string text ) => Expression.Lambda<Func<int>>( Xs.Parse( text ) );
    }
}

public class HostNames( (int x, int y) pair )
{
    public (int x, int y) Pair => pair;

    public static int Take( (int x, int y) pair ) => pair.x;
    public static int Many( params (int x, int y)[] pairs ) => pairs.Length;
    public static int Make( Func<int, (int x, int y)> make ) => make( 1 ).x;
}

public class HostRows : List<(int x, int y)>;

public static class HostNamesExtensions
{
    public static int TakeNames( this int value, (int x, int y) pair ) => pair.x + value;
}
