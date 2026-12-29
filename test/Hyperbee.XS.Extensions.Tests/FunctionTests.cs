using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Functions where C# has nothing to compare with, or where the kind of code around them matters.
/// </summary>
[TestClass]
public class FunctionTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "F( 40 ); int F( int x ) => x + 2;" )]
    [DataRow( "var r = F( 40 ); int F( int x ) { return x + 2; } r;" )]
    [DataRow( "return F( 40 ); int F( int x ) => x + 2;" )]
    [DataRow( "int F( int x ) { x + 2; } F( 40 );" )]
    [DataRow( "int F( int x ) { if ( x > 0 ) { return x; } 2; } F( 40 ) + F( 0 );" )]
    [DataRow( "int F( int x ) { var y = x; y + 2; }\n( F( 40 ) );" )]
    [DataRow( "int A( int n ) => n == 0 ? 42 : B( n - 1 ); int B( int n ) => n == 0 ? 42 : A( n - 1 ); A( 5 );" )]
    [DataRow( "async { int F( int x ) => x + 2; await Task.Delay( 1 ); F( await Task.FromResult( 40 ) ); }.Result;" )]
    [DataRow( "async { var r = F( 1 ); await Task.Delay( 1 ); r; int F( int x ) => x + 41; }.Result;" )]
    [DataRow( "Task<int> F( int x ) => async { await Task.Delay( 1 ); x + 2; }; F( 40 ).Result;" )]
    [DataRow( "IEnumerable<int> F( int n ) => enumerable { yield n; yield 2; }; F( 40 ).Sum();" )]
    [DataRow( "enumerable { int F( int x ) => x + 1; yield F( 40 ); yield 1; }.Sum();" )]
    [DataRow( "int F() => 42; using var m = new System.IO.MemoryStream(); F();" )]
    [DataRow( "var f = ( int x ) => { int G( int y ) => y + 2; return G( x ); }; f( 40 );" )]
    [DataRow( "Func<int, int> f = x => { return G( x ); int G( int y ) => y + 2; }; f( 40 );" )]
    [DataRow( "var l = new List<int> { 1, 41 }; l.Select( x => { int G( int y ) => y; return G( x ); } ).Sum();" )]
    [DataRow( "var s = 0; loop { s += F(); if ( s > 41 ) break; int F() => 21; } s;" )]
    [DataRow( "( int id, int n ) F() => ( 42, 1 ); var l = new List<int> { 1 }; l.Select( x => F().id ).First();" )]
    [DataRow( "( int id, int n ) F() => ( 42, 1 ); F().id;" )]
    [DataRow( "int F( ( int id, int n ) r ) => r.id + r.n; F( ( 40, 2 ) );" )]
    [DataRow( "int F() => 42; var g = F; g();" )]
    [DataRow( "bool F( object o ) => o != null; var l = new List<string> { \"a\" }; l.FindAll( F ).Count + 41;" )]
    [DataRow( "int F( int x ) { /* } { */ var s = \"} int G() {\"; return x + 2; } F( 40 );" )]
    [DataRow( "int F( int x )\n// comment\n{\n  return x + 2;\n}\nF( 40 );" )]
    [DataRow( "int F( int x ) { goto end; end: return x + 2; } F( 40 );" )]
    [DataRow( "void F() { return; } F(); 42;" )]
    [DataRow( "var x = 0; void F() { if ( x > 0 ) return; x = 42; } F(); F(); x;" )]
    [DataRow( "int F( int a, int b, int c, int d, int e, int f, int g, int h, int i, int j, int k, int l, int m, int n, int o, int p ) => a + p; F( 40, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2 );" )]
    [DataRow( "var x = 40; int F() => x + 2; F();" )]
    [DataRow( "int F( bool b ) { return if ( b ) { 42; } else { 1; }; } F( true );" )]
    [DataRow( "return if ( true ) 42; else 1;" )]
    [DataRow( "using System; using System.Linq; var ( a, b ) = ( 40, 2 ); a + b;" )]
    [DataRow( "using System; int F( int x ) => x + 2; var r = 0; if ( int.TryParse( \"40\", out var n ) ) { r = F( n ); } r;" )]
    [DataRow( "int F( int x ) { return x; }; F( 42 );" )]
    [DataRow( "Predicate<int> p = Big; p( 2 ) ? 42 : 0; bool Big( int x ) => x > 1;" )]
    [DataRow( "bool Big( int x ) => x > 1; var c = true; Func<int, bool> p = c ? Big : null; p( 2 ) ? 42 : 0;" )]
    [DataRow( "object x = 1; var b = true; x switch { int when ( b ) => 42, _ => 0 };" )]
    [DataRow( "object x = 1; if ( x is int ) { 42; } else { 0; }" )]
    [DataRow( "var f = ( ( int a, int b, int c, int d, int e, int g, int h, int i ) => a + i ); f( 40, 0, 0, 0, 0, 0, 0, 2 );" )]
    [DataRow( "var f = 40; { int F( int f ) => f + 2; f = F( f ); } f;" )]
    [DataRow( "int F( bool b ) => if ( b ) { 42; } else { 1; }; F( true );" )]
    [DataRow( "int F() { while ( true ) { return 42; } } F();" )]
    [DataRow( "int F( int x ) { try { return x; } finally { x = 0; } } F( 42 );" )]
    [DataRow( "switch ( 1 ) { case 1: { int F() => 42; return F(); } default: return 0; }" )]
    public void Function_ShouldWork_WithEveryCompiler_AndAsText( string script )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        foreach ( var parsed in new[] { tree, Xs.Parse( text ) } )
        {
            var lambda = Lambda<Func<int>>( parsed );

            foreach ( var run in new[] { HyperbeeCompiler.Compile( lambda ), lambda.Compile(), lambda.Compile( preferInterpretation: true ) } )
                Assert.AreEqual( 42, run(), text );
        }
    }

    // The Hyperbee compiler gets these wrong: a lambda does not see a variable that a "for", a
    // "foreach" or a "using" declares. That is a bug in Hyperbee.Expressions.Compiler, not in XS.

    [TestMethod]
    [DataRow( "using var m = new System.IO.MemoryStream(); m.WriteByte( 1 ); int F() => (int) m.Length + 41; F();" )]
    [DataRow( "using var m = new System.IO.MemoryStream(); m.WriteByte( 1 ); int G() => F() + 1; int F() => (int) m.Length + 40; G();" )]
    [DataRow( "var s = 0; for ( var i = 0; i < 4; i++ ) { int F() => i * 7; s += F(); } s;" )]
    [DataRow( "var s = 0; for ( var i = 0; i < 4; i++ ) { var f = () => i * 7; s += f(); } s;" )]
    [DataRow( "var l = new List<int> { 3, 4 }; var s = 0; for ( var i = 0; i < 4; i++ ) { s += l.Sum( x => x * i ); } s;" )]
    [DataRow( "var l = new List<int> { 1, 2 }; var s = 0; foreach ( var i in l ) { s += l.Count( x => x == i ) * 21; } s;" )]
    [DataRow( "using var m = new System.IO.MemoryStream(); m.WriteByte( 1 ); var f = () => (int) m.Length + 41; f();" )]
    public void VariableOfForOrUsing_ShouldBeSeen( string script )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            var lambda = Lambda<Func<int>>( parsed );
            Assert.AreEqual( 42, lambda.Compile()() );
            Assert.AreEqual( 42, lambda.Compile( preferInterpretation: true )() );
        }
    }

    [TestMethod]
    [DataRow( "using var m = new System.IO.MemoryStream(); m.WriteByte( 1 ); int F() => (int) m.Length + 41; F();" )]
    [DataRow( "using var m = new System.IO.MemoryStream(); m.WriteByte( 1 ); int G() => F() + 1; int F() => (int) m.Length + 40; G();" )]
    [DataRow( "var s = 0; for ( var i = 0; i < 4; i++ ) { int F() => i * 7; s += F(); } s;" )]
    [DataRow( "var s = 0; for ( var i = 0; i < 4; i++ ) { var f = () => i * 7; s += f(); } s;" )]
    [DataRow( "var l = new List<int> { 3, 4 }; var s = 0; for ( var i = 0; i < 4; i++ ) { s += l.Sum( x => x * i ); } s;" )]
    [DataRow( "var l = new List<int> { 1, 2 }; var s = 0; foreach ( var i in l ) { s += l.Count( x => x == i ) * 21; } s;" )]
    [DataRow( "using var m = new System.IO.MemoryStream(); m.WriteByte( 1 ); var f = () => (int) m.Length + 41; f();" )]
    public void VariableOfForOrUsing_ShouldBeSeen_WithTheHyperbeeCompiler( string script )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            var lambda = Lambda<Func<int>>( parsed );
            Assert.AreEqual( 42, HyperbeeCompiler.Compile( lambda )() );
        }
    }

    // A stop shows the debugger every variable, but the function doesn't use them all

    [TestMethod]
    [DataRow( "var x = 1; x++; using var m = new System.IO.MemoryStream(); int F() { return (int) m.Length + 42; } F();", true )]
    [DataRow( "using var m = new System.IO.MemoryStream(); int F() { return G(); } int G() => (int) m.Length + 42; F();", true )]
    [DataRow( "using var m = new System.IO.MemoryStream(); int F() { return 42; } F();", false )]
    [DataRow( "var r = F(); using var m = new System.IO.MemoryStream(); int F() { return 42; } r;", false )]
    [DataRow( "var r = 0; using var m = new System.IO.MemoryStream(); int F() { r = 42; return r; } F();", false )]
    [DataRow( "var r = F(); using var m = new System.IO.MemoryStream(); int F() { var f = () => { return 42; }; return f(); } r;", false )]
    public void Function_ShouldWork_WithADebuggerAndAUsing( string script, bool showsStream )
    {
        var body = (Start: script.IndexOf( "int F() {", StringComparison.Ordinal ) + 9, End: script.IndexOf( '}' ));
        var shown = new List<bool>();

        var lambda = Lambda<Func<int>>( Xs.Parse( script, new XsDebugger
        {
            BreakMode = BreakMode.Statements,
            Handler = stop =>
            {
                if ( stop.Column > body.Start && stop.Column <= body.End )
                    shown.Add( stop.Variables.ContainsKey( "m" ) );
            }
        } ) );

        foreach ( var run in new[] { HyperbeeCompiler.Compile( lambda ), lambda.Compile() } )
        {
            shown.Clear();
            Assert.AreEqual( 42, run() );
            Assert.IsNotEmpty( shown );
            Assert.IsTrue( shown.All( shows => shows == showsStream ) );
        }
    }

    // "^" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    [DataRow( "^int F() { }", "can end without a value" )]
    [DataRow( "^int F( int x ) { if ( x > 0 ) return 1; }", "can end without a value" )]
    [DataRow( "int F() { ^return; }", "needs a value" )]
    [DataRow( "void F() { ^return 5; }", "can't have a value" )]
    [DataRow( "int F() { ^return \"a\"; }", "gives an 'int', but this is a 'string'" )]
    [DataRow( "int F() => ^\"a\";", "gives an 'int', but this is a 'string'" )]
    [DataRow( "int F() => ^[];", "A list can't be an 'int'" )]
    [DataRow( "int F^<T>( int x ) => x;", "can't have type parameters" )]
    [DataRow( "void F( ref int x ) => x++; var a = 1; F( a );", "'x' needs 'ref'" )]
    [DataRow( "void F( ref int x ) => x++; F( out var a );", "'x' needs 'ref'" )]
    [DataRow( "void F( out int x ) => x = 1; var a = 1; F( ref a );", "'x' needs 'out'" )]
    [DataRow( "void F( int x ) => x++; var a = 1; F( ref a );", "'x' doesn't take 'ref'" )]
    [DataRow( "void F( in int x ) => x^++;", "'x' can't be changed, because it is an 'in' parameter" )]
    [DataRow( "void F( in int x ) { ^x = 1; }", "'x' can't be changed, because it is an 'in' parameter" )]
    [DataRow( "void F( ref int x ) { var f = () => ^x; }", "'x' is a 'ref' parameter" )]
    [DataRow( "void F( ref int x ) { int G() => ^x; }", "'x' is a 'ref' parameter" )]
    [DataRow( "void F( out int x ) { Func<int, int> f = y => ^x + y; }", "'x' is an 'out' parameter" )]
    [DataRow( "void F( in int x ) { async { ^x; }; }", "'x' is an 'in' parameter" )]
    [DataRow( "void F( in int x ) { enumerable { yield ^x; }; }", "'x' is an 'in' parameter" )]
    [DataRow( "var f = ( ref int x ) => x; f( 5 );", "The parameter 'arg1' needs 'ref'" )]
    [DataRow( "switch ( 1 ) { case 1: int F() => 1; break; case 2: ^F(); break; }", "'F' does not exist" )]
    [DataRow( "int F( ^params int[] x ) => 1;", "can't have 'params'" )]
    [DataRow( "^var F( int x ) => x;", "needs its types written out" )]
    [DataRow( "int F() => 1; int ^F( int x ) => x;", "'F' is already declared" )]
    [DataRow( "int F() => 1; var ^F = 2;", "'F' is already declared" )]
    [DataRow( "int F( int x, int ^x ) => x;", "'x' is already declared" )]
    [DataRow( "int F() => 1; ^F = null;", "'F' is a function, so it can't be changed" )]
    [DataRow( "var x = ^F(); using var m = new System.IO.MemoryStream(); long F() => m.Length;", "'F' is used above a 'using'" )]
    [DataRow( "int F() => ^zz;", "'zz' does not exist" )]
    [DataRow( "int F() => ^x; var x = 5; F();", "'x' does not exist" )]
    [DataRow( "if ( true ) ^int F() => 1;", "A function has to stand directly in a block" )]
    [DataRow( "int F() => 1^", "missing ';'" )]
    [DataRow( "^Foo F() => 1;", "'Foo'" )]
    [DataRow( "while ( true ) { int F() { ^break; } }", "break" )]
    public void Mistake_ShouldSayWhatIsWrong( string marked, string message )
    {
        var offset = marked.IndexOf( '^' );
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( marked.Replace( "^", "" ) ) );

        StringAssert.Contains( error.Message, message );

        if ( offset >= 0 )
            Assert.AreEqual( offset, error.Offset, $"The place in: {marked}   {error.Message}" );
    }

    [TestMethod]
    public void Function_ShouldGiveNoWarning_AfterAReturn()
    {
        var warnings = new List<XsWarning>();
        Xs.Parse( "return F( 1 ); int F( int x ) => x;", null, new XsCompileOptions { Warnings = warnings } );
        Assert.IsEmpty( warnings, string.Join( "\n", warnings ) );

        Xs.Parse( "int F( int x ) => x; return F( 1 ); F( 2 );", null, new XsCompileOptions { Warnings = warnings } );
        Assert.AreEqual( 37, warnings.Single().Column );
    }

    [TestMethod]
    public void Prompt_ShouldKeepAFunction()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();

        Run( "var k = 2;" );
        Run( "int F( int x ) => x + k;" );
        Run( "var y = 40;" );
        Assert.AreEqual( 42, Run( "F( y );" ) );
        Assert.AreEqual( 43, Run( "int G( int x ) => F( x ) + 1; G( y );" ) );

        object Run( string line ) => Xs.ParseWithState( line, scope, state ).InvokeWithState( scope );
    }

    [TestMethod]
    public void Debugger_ShouldStopInAFunction_AndNotAtItsDeclaration()
    {
        var hits = new List<int>();
        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Handler = hit => hits.Add( hit.Line ) };

        var script = "var x = F( 40 );\nint F( int y )\n{\n    y++;\n    return y;\n}\nx + 1;";
        Assert.AreEqual( 42, Lambda<Func<int>>( Xs.Parse( script, debugger ) ).Compile()() );
        Assert.AreEqual( "1,4,5,7", string.Join( ",", hits ) );
    }

    // The stop before a statement keeps a debug() with a condition in its else

    [TestMethod]
    public void Function_ShouldNotReadAVariableOfADebugCondition_BeforeItIsThere()
    {
        const string script = "var x = F();\nvar a = 5;\nint F()\n{\n    debug( a > 1 );\n    return 1;\n}\nx;";

        var expected = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script, new XsDebugger() ) );

        StringAssert.Contains( expected.Message, "the variable 'a' that it needs" );
    }
}
