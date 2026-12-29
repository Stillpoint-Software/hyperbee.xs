using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Scripts that gave a wrong result, or that were refused without a good reason.
/// </summary>
[TestClass]
public class OpenBugTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "^if ( 1 > 2 ) return 5;" )]
    [DataRow( "var x = 1; ^if ( x > 5 ) { return x; }" )]
    [DataRow( "var x = 1; ^if ( x > 5 ) { return x; } else if ( x > 3 ) { return 2; }" )]
    [DataRow( "var x = 1; ^if ( x > 5 ) { if ( x > 6 ) { return x; } } else { 2; }" )]
    [DataRow( "async { var x = 1; if ( x > 5 ) { return x; } };" )]
    [DataRow( "var x = 1; ^try { if ( x > 5 ) { return 1; } } finally { x = 2; }" )]
    [DataRow( "var x = 1; ^try { 1; } catch { if ( x > 5 ) { return 1; } }" )]
    [DataRow( "var x = 1; ^using ( var m = new System.IO.MemoryStream() ) { if ( x > 5 ) { return 1; } }" )]
    [DataRow( "var x = 1; { using var m = new System.IO.MemoryStream(); if ( x > 5 ) { return 1; } }" )]
    [DataRow( "var x = 1; using var m = new System.IO.MemoryStream(); if ( x > 5 ) { return 1; }" )]
    [DataRow( "var x = 1; ^switch ( x ) { case 1: 5; default: if ( x > 5 ) { return 1; } }" )]
    [DataRow( "var f = ( int x ) => { using var m = new System.IO.MemoryStream(); if ( x > 5 ) { return 1; } }; f( 1 );" )]
    [DataRow( "async { var x = 1; using var m = new System.IO.MemoryStream(); if ( x > 5 ) { return 1; } };" )]
    [DataRow( "var f = ( int x ) => { if ( x > 5 ) { return x; } }; f( 1 );" )]
    [DataRow( "Func<int, int> f = x => { if ( x > 5 ) { return x; } }; f( 1 );" )]
    [DataRow( "var f = ( int x ) => { while ( x > 9 ) { return 5; } }; f( 1 );" )]
    public void EndWithoutValue_ShouldBeRefused( string script )
    {
        var at = script.IndexOf( '^' );
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script.Replace( "^", "" ) ) );

        StringAssert.Contains( exception.Message, "can end without a value" );

        if ( at >= 0 )
            StringAssert.Contains( exception.Message, $"(1 {at + 1})" );
    }

    [TestMethod]

    // A path that ends without a value is fine when no return gives one, or when nothing gets there

    [DataRow( "var x = 42; if ( x > 5 ) { return x; } else { return 1; }" )]
    [DataRow( "var x = 42; if ( x > 5 ) { return x; } else { 1; }" )]
    [DataRow( "var x = 42; if ( x > 5 ) { return x; } throw new Exception();" )]
    [DataRow( "var x = 0; var f = () => { if ( x > 5 ) { return; } x = 42; }; f(); x;" )]
    [DataRow( "var x = 0; var f = () => { x = 42; if ( x > 5 ) { return; } }; f(); x;" )]
    [DataRow( "var x = 42; if ( x > 5 ) { x; }" )]
    [DataRow( "var x = 42; using var m = new System.IO.MemoryStream(); if ( x > 5 ) { return x; } 1;" )]
    [DataRow( "var x = 42; try { if ( x > 5 ) { return x; } 1; } catch { 2; }" )]
    [DataRow( "var x = 42; switch ( x ) { case 1: return 5; default: if ( x > 5 ) { return x; } else { 1; } }" )]
    [DataRow( "var f = ( int x ) => { while ( true ) { if ( x > 5 ) { return x; } x++; } }; f( 42 );" )]
    [DataRow( "if ( true ) { if ( false ) { return 1; } return 42; }" )]
    [DataRow( "int F() { if ( true ) { return 42; } } F();" )]
    [DataRow( "async { var x = 42; if ( x > 5 ) { return x; } 1; }.Result;" )]

    // foreach with a type of its own

    [DataRow( "var n = 0L; foreach ( long x in new List<int> { 40, 2 } ) { n += x; } ( int ) n;" )]
    [DataRow( "var n = 0L; foreach ( long x in new[] { 40, 2 } ) n += x; ( int ) n;" )]
    [DataRow( "var n = 0; foreach ( byte x in new[] { 40, 2 } ) { n += x; } n;" )]
    [DataRow( "var n = 0; foreach ( int x in new object[] { 40, 2 } ) { n += x; } n;" )]
    [DataRow( "var n = 0; foreach ( int? x in new[] { 40, 2 } ) { n += x ?? 0; } n;" )]
    [DataRow( "var n = 0; foreach ( string x in new object[] { \"40\", \"2\" } ) { n += int.Parse( x ); } n;" )]
    [DataRow( "var n = 0; foreach ( object x in new[] { 40, 2 } ) { n += ( int ) x; } n;" )]
    [DataRow( "var n = 0L; foreach ( ( long a, long b ) x in new[] { ( 1, 2 ), ( 9, 30 ) } ) { n += x.a + x.b; } ( int ) n;" )]
    [DataRow( "var n = 0L; foreach ( long x in new[] { 40, 1, 2, 9 } ) { if ( x == 1 ) continue; if ( x == 9 ) break; n += x; } ( int ) n;" )]
    [DataRow( "async { var n = 0L; foreach ( long x in new[] { 40, 2 } ) { n += await Task.FromResult( x ); } ( int ) n; }.Result;" )]

    // A constant is worth its value

    [DataRow( "const int k = 42; byte b = k; b;" )]
    [DataRow( "const int k = 42; byte F( byte b ) => b; F( k );" )]
    [DataRow( "const long k = 42; ulong b = k; ( int ) b;" )]
    [DataRow( "const int k = 42; Math.Max( k, ( byte ) 1 );" )]

    // new Func

    [DataRow( "var f = new Func<int, int>( v => v + 1 ); f( 41 );" )]
    [DataRow( "var f = new Func<int, int>( ( int v ) => v + 1 ); f( 41 );" )]
    [DataRow( "int F( int v ) => v + 1; var f = new Func<int, int>( F ); f( 41 );" )]
    [DataRow( "Func<int, int> g = v => v + 1; var f = new Func<int, int>( g ); f( 41 );" )]
    [DataRow( "Func<int, bool> g = v => v > 1; var f = new Predicate<int>( g ); f( 2 ) ? 42 : 0;" )]
    [DataRow( "var x = 0; var f = new Action( () => { x = 42; } ); f(); x;" )]

    // A member that holds a function

    [DataRow( "var t = ( ( int a ) => a + 2, 1 ); t.Item1( 40 );" )]
    [DataRow( "var t = ( add: ( int a ) => a + 2, 1 ); t.add( 40 );" )]
    [DataRow( "var o = new { Add = ( int a, long b ) => a + b }; ( int ) o.Add( 40, 2 );" )]
    [DataRow( "var t = ( ( int a ) => ( int b ) => a + b, 1 ); t.Item1( 40 )( 2 );" )]

    // Type arguments that only the extension method takes

    [DataRow( "var a = new List<int> { 1, 42 }; a.Reverse<int>().First();" )]
    [DataRow( "var a = new List<int> { 42, 1 }; a.Reverse(); a[1];" )]
    public void Script_ShouldGiveItsValue_WithEveryCompiler_AndAsText( string script )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        foreach ( var parsed in new[] { tree, Xs.Parse( text ) } )
        {
            var lambda = Lambda<Func<int>>( parsed.Type == typeof( int ) ? parsed : Convert( parsed, typeof( int ) ) );

            foreach ( var run in new[] { HyperbeeCompiler.Compile( lambda ), lambda.Compile(), lambda.Compile( preferInterpretation: true ) } )
                Assert.AreEqual( 42, run(), text );
        }
    }

    [TestMethod]

    // A struct in a variable, a field or an array is no copy. The .NET interpreter loses these writes.

    [DataRow( "var t = ( a: 1, b: ( c: 2, d: 3 ) ); t.b.c = 42; t.b.c;" )]
    [DataRow( "var a = new[] { ( x: 1, y: 2 ) }; a[0].x = 42; a[0].x;" )]
    [DataRow( "var a = new[] { ( x: 41, y: 2 ) }; a[0].x++; a[0].x;" )]
    [DataRow( "var b = new System.Runtime.CompilerServices.StrongBox<( int a, int b )>( ( 1, 2 ) ); b.Value.a = 42; b.Value.a;" )]
    public void MemberOfAStruct_ShouldChange_WhereTheStructIsKept( string script )
    {
        var lambda = Lambda<Func<int>>( Xs.Parse( script ) );
        Assert.AreEqual( 42, lambda.Compile()() );
        Assert.AreEqual( 42, HyperbeeCompiler.Compile( lambda )() );
    }

    [TestMethod]
    [DataRow( "foreach ( string x in new[] { 1 } ) { x; }", "can't be converted" )]
    [DataRow( "const int k = 300; byte b = k;", "can't be set to" )]
    [DataRow( "var k = 5; byte b = k;", "can't be set to" )]
    [DataRow( "new Func<int, int>( 5 );", "No constructor of" )]
    [DataRow( "new Func<int, int>( ( string s ) => 1 );", "No constructor of" )]
    [DataRow( "var t = ( ( int a ) => a, 1 ); t.Item1( \"a\" );", "This function takes" )]
    [DataRow( "var t = ( 1, 2 ); t.Item1( 1 );", "Only a function can be called" )]
    [DataRow( "var a = new List<int>(); a.Clear<int>();", "can't be called with" )]
    [DataRow( "int F() { return ^k; } var k = 5; F();", "The name 'k' does not exist" )]
    [DataRow( "if ( true ) ^int F() => 1;", "A function has to stand directly in a block" )]
    [DataRow( "if ( true ) 1; else ^int F() => 1;", "A function has to stand directly in a block" )]
    [DataRow( "while ( true ) ^int F() { return 1; }", "A function has to stand directly in a block" )]
    [DataRow( "( 1, 2 ).Item1 = 3;", "changes a copy" )]
    [DataRow( "( 1, 2 ).Item1++;", "changes a copy" )]
    [DataRow( "( 1, 2 ).Item1 += 3;", "changes a copy" )]
    [DataRow( "var l = new List<( int a, int b )> { ( 1, 2 ) }; l[0].a = 3;", "changes a copy" )]
    [DataRow( "var l = new List<( int a, int b )> { ( 1, 2 ) }; l[0].a++;", "changes a copy" )]
    [DataRow( "var l = new List<( int a, ( int c, int d ) b )> { ( 1, ( 2, 3 ) ) }; l[0].b.c = 3;", "changes a copy" )]
    [DataRow( "var l = new List<( int a, int b )> { ( 1, 2 ) }; ( l[0].a, l[0].b ) = ( 3, 4 );", "changes a copy" )]
    [DataRow( "var d = new Dictionary<int, ( int a, int b )>(); d[1].a = 3;", "changes a copy" )]
    [DataRow( "( int a, int b )? t = ( 1, 2 ); t.Value.a = 3;", "changes a copy" )]
    [DataRow( "( int a, int b ) F() => ( 1, 2 ); F().a = 3;", "changes a copy" )]
    public void Mistake_ShouldSayWhatIsWrong( string script, string message )
    {
        var at = script.IndexOf( '^' );
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script.Replace( "^", "" ) ) );

        StringAssert.Contains( exception.Message, message );

        if ( at >= 0 )
            StringAssert.Contains( exception.Message, $"(1 {at + 1})" );
    }

    [TestMethod]
    [DataRow( "switch ( 3 ) { case 1: \"a\"; break; case > 2: \"b\"; break; default: \"c\"; break; }" )]
    [DataRow( "var x = 3; if ( x > 1 ) { \"a\"; } else { x = 2; }" )]
    public void ToXS_ShouldGiveNoValue_WhenTheScriptHasNone( string script )
    {
        var tree = Xs.Parse( script );
        Assert.AreEqual( typeof( void ), tree.Type );
        Assert.AreEqual( typeof( void ), Xs.Parse( tree.ToXS( WriterConfig ) ).Type );
    }

    [TestMethod]
    [DataRow( "var ( a, b ) = ( new { A = 40 }, new { B = 2 } ); a.A + b.B;" )]
    [DataRow( "var ( a, b ) = ( new { A = 40, S = \"x\", In = new { C = 1 } }, 2 ); a.A + b;" )]
    [DataRow( "var f = ( int a, int b, int c, int d, int e, int g, int h, int i, int j, int k, int l, int m, int n, int o, int p, int q, int r ) => a + r; f( 40, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2 );" )]
    public void ToXS_ShouldWrite_TypesWithoutAName( string script )
    {
        var text = Xs.Parse( script ).ToXS( WriterConfig );
        Assert.AreEqual( 42, Lambda<Func<int>>( Xs.Parse( text ) ).Compile()(), text );
    }
}
