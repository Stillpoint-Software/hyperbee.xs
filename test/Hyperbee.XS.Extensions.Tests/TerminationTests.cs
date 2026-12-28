using Hyperbee.Expressions.Compiler;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

// A ';' ends a statement. Only a statement that is a block, or that ends with its own body, needs none.

[TestClass]
public class TerminationTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "var x = 1 var y = 2;" )]
    [DataRow( "var x = 1" )]
    [DataRow( "var x = 1 // end" )]
    [DataRow( "1 + 2" )]
    [DataRow( "int x = 1 x;" )]
    [DataRow( "int x = 1; x = 2 x;" )]
    [DataRow( "const int x = 1 x;" )]
    [DataRow( "var a = new int[] { 1, 2 } a;" )]
    [DataRow( "var a = new List<int>() { 1 } a;" )]
    [DataRow( "new List<int>() { 1 }" )]
    [DataRow( "var f = ( int a ) => { return a; } f( 1 );" )]
    [DataRow( "var f = ( int a ) => { return a; }" )]
    [DataRow( "Func<int, int> f = a => { return a; } f( 1 );" )]
    [DataRow( "var x = 1; var s = x switch { 1 => 2, _ => 3 } s;" )]
    [DataRow( "var x = 1; x switch { 1 => 2, _ => 3 }" )]
    [DataRow( "var b = if ( true ) { 2; } else { 3; } b;" )]
    [DataRow( "var b = if ( true ) { 2; } else { 3; } // }\nb;" )]
    [DataRow( "var b = async { 1; } await b;" )]
    [DataRow( "await async { 1; }" )]
    [DataRow( "var n = nameof( String ) n;" )]
    [DataRow( "default( int )" )]
    [DataRow( "typeof( int )" )]
    [DataRow( "var i = 0; do { i++; } while ( i < 3 ) i;" )]
    [DataRow( "var i = 0; do { i++; } while ( i < 3 ) // ;\ni;" )]
    [DataRow( "var x = 1; x + { 1; }" )]
    [DataRow( "enumerable { yield 1; }.Count()" )]
    [DataRow( "var x = 1; if ( true ) { x++ }" )]
    [DataRow( "var x = 1; if ( true ) x++ else x--;" )]
    [DataRow( "var x = 1; { x++; } x" )]
    [DataRow( "var x = 1 // done;\nvar y = 2;" )]
    [DataRow( "var x = 1; x++ x;" )]
    [DataRow( "using var m = new MemoryStream() { Position = 0 } 2;" )]
    public void Statement_ShouldNeedATerminator( string script )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.StartsWith( "Invalid termination, missing ';'.", error.Message );
    }

    // Nothing after the ';' belongs to the statement before it

    [TestMethod]
    [DataRow( "var x = 5; if ( x > 1 ) x = 3; -x;", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) x = 3; +x;", 3 )]
    [DataRow( "var x = 5; if ( x > 1 ) x = 3; else x = 4; -x;", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) x = 3; /* ; */ -x;", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; } ; -x;", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; } else { x = 4; } ; -x;", -3 )]
    [DataRow( "var x = 5; while ( x > 1 ) x--; -x;", -1 )]
    [DataRow( "var x = 5; while ( x > 1 ) { x--; } ; -x;", -1 )]
    [DataRow( "var x = 5; for ( var i = 0; i < 2; i++ ) x--; -x;", -3 )]
    [DataRow( "var x = 5; foreach ( var i in new[] { 1, 2 } ) x--; -x;", -3 )]
    [DataRow( "var x = 5; { if ( x > 1 ) x = 3; -x; }", -3 )]
    [DataRow( "var x = 5; var y = if ( x > 1 ) x = 3; else 2; -y;", -3 )]
    [DataRow( "var x = 5; var y = if ( x > 1 ) x = 3; else 2; ( x + y );", 6 )]
    [DataRow( "var x = 5; var f = () => { if ( x > 1 ) return 3; -x; }; f();", 3 )]
    [DataRow( "var x = 0; var f = () => { if ( x > 1 ) return 3; -7; }; f();", -7 )]
    public void Statement_ShouldEnd_AtItsTerminator( string script, int expected )
    {
        var lambda = Lambda<Func<int>>( Xs.Parse( script ) );

        Assert.AreEqual( expected, lambda.Compile()() );
        Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )() );
    }

    [TestMethod]
    [DataRow( "if ( true ) { 1; } 2;" )]
    [DataRow( "if ( true ) { 1; } // } comment\n2;" )]
    [DataRow( "if ( true ) 1; 2;" )]
    [DataRow( "if ( true ) { 1; } else { 2; } 2;" )]
    [DataRow( "if ( true ) { 1; } else { 2; } /* } */ // ;\n2;" )]
    [DataRow( "var i = 0; while ( i < 2 ) { i++; } i;" )]
    [DataRow( "var i = 0; while ( i < 2 ) i++; i;" )]
    [DataRow( "for ( var i = 0; i < 3; i++ ) { i; } 2;" )]
    [DataRow( "foreach ( var c in \"ab\" ) { c; } 2;" )]
    [DataRow( "loop { break; } // a\n// b\n2;" )]
    [DataRow( "{ 1; } 2;" )]
    [DataRow( "{ 1; }; 2;" )]
    [DataRow( "switch ( 1 ) { case 1: 2; break; } 2;" )]
    [DataRow( "switch ( 1 ) { case 1: return 2; } 3;" )]
    [DataRow( "try { 1; } catch ( Exception e ) { 2; } 2;" )]
    [DataRow( "try { 1; } finally { 3; } 2;" )]
    [DataRow( "using ( var m = new MemoryStream() ) { 1; } /* x */ 2;" )]
    [DataRow( "async { 1; } 2;" )]
    [DataRow( "enumerable { yield 1; } 2;" )]
    [DataRow( "if ( true ) { ( ( int a ) => { return a; } )( 1 ); } 2;" )]
    [DataRow( "var i = 0; do { i++; } while ( i < 2 ); i;" )]
    [DataRow( "var x = if ( true ) 2; else 1; x;" )]
    [DataRow( "var x = if ( true ) 2; else 1; // done;\nx;" )]
    [DataRow( "var x = if ( true ) { 2; } else { 1; }; x;" )]
    [DataRow( "var f = ( int a ) => { return a; }; f( 2 );" )]
    [DataRow( "2;;" )]
    public void Statement_ShouldNeedNoOther_AfterItsOwnBody( string script ) =>
        Assert.AreEqual( 2, Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );

    // A "(" or "[" after the '}' of a statement starts the next one, as in C#. As part of a value it goes on.

    [TestMethod]
    [DataRow( "if ( true ) { 1; } ( 2 );" )]
    [DataRow( "if ( true ) { 1; } // a\n( 2 );" )]
    [DataRow( "if ( true ) 1; ( 2 );" )]
    [DataRow( "if ( true ) { 1; } else { 3; } ( 2 );" )]
    [DataRow( "{ 1; } ( 2 );" )]
    [DataRow( "{ { 1; } ( 2 ); }" )]
    [DataRow( "var f = ( int a ) => a; { f; } ( 2 );" )]
    [DataRow( "var f = ( int a ) => { if ( a > 5 ) { a; } ( 2 ); }; f( 9 );" )]
    [DataRow( "Func<int, int> f = a => { if ( a > 5 ) { a; } ( 2 ); }; f( 9 );" )]
    [DataRow( "Func<int, int> f = a => a; f( 1 ); { f; } ( 2 );" )]
    [DataRow( "while ( false ) { 1; } ( 2 );" )]
    [DataRow( "for ( var i = 0; i < 3; i++ ) { i; } ( 2 );" )]
    [DataRow( "foreach ( var c in \"ab\" ) { c; } ( 2 );" )]
    [DataRow( "loop { break; } ( 2 );" )]
    [DataRow( "switch ( 1 ) { case 1: 3; default: 4; } ( 2 );" )]
    [DataRow( "try { 1; } catch { 3; } ( 2 );" )]
    [DataRow( "try { 1; } finally { 3; } ( 2 );" )]
    [DataRow( "using ( var m = new MemoryStream() ) { 1; } ( 2 );" )]
    [DataRow( "async { 1; } ( 2 );" )]
    [DataRow( "enumerable { yield 1; } ( 2 );" )]
    [DataRow( "var x = { ( int a ) => a; } ( 2 ); x;" )]
    [DataRow( "var x = { new[] { 1, 2 }; } [ 1 ]; x;" )]
    [DataRow( "var x = if ( true ) { new[] { 1, 2 }; } else { new[] { 3, 4 }; } [ 1 ]; x;" )]
    [DataRow( "( { new[] { 1, 2 }; } [ 1 ] );" )]
    [DataRow( "new[] { 1, 2 }[ 1 ];" )]
    [DataRow( "enumerable { yield 1; yield 2; }.Last();" )]
    [DataRow( "{ new[] { 1, 2 }; }.Length;" )]
    public void Statement_ShouldEndAtItsOwnBody_BeforeABracket( string script )
    {
        Assert.AreEqual( 2, Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );
        Assert.AreEqual( 2, Lambda<Func<int>>( Xs.Parse( script ) ).Compile( preferInterpretation: true )() );
        Assert.AreEqual( 2, HyperbeeCompiler.Compile( Lambda<Func<int>>( Xs.Parse( script ) ) )() );
    }

    // So does an operator, as in JavaScript and Rust

    [TestMethod]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; } -x;", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; }\n-x;", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; } // a\n-x;", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; } +x;", 3 )]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; } - x;", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; } -x + 10;", 7 )]
    [DataRow( "var x = 5; if ( x > 1 ) { x = 3; } else { x = 4; } -x;", -3 )]
    [DataRow( "var x = 1; if ( x > 1 ) { x = 3; } else { x = 4; } -x;", -4 )]
    [DataRow( "var x = 1; if ( x > 1 ) { x = 3; } else if ( x > 0 ) { x = 7; } else { x = 4; } -x;", -7 )]
    [DataRow( "var x = 5; while ( x > 1 ) { x--; } -x;", -1 )]
    [DataRow( "var x = 5; for ( var i = 0; i < 2; i++ ) { x--; } -x;", -3 )]
    [DataRow( "var x = 5; foreach ( var i in new[] { 1, 2 } ) { x--; } -x;", -3 )]
    [DataRow( "var x = 5; loop { break; } -x;", -5 )]
    [DataRow( "var x = 5; switch ( x ) { case 5: x = 3; break; } -x;", -3 )]
    [DataRow( "var x = 5; try { x = 3; } catch { x = 4; } -x;", -3 )]
    [DataRow( "var x = 5; try { x = 3; } finally { x = 4; } -x;", -4 )]
    [DataRow( "var x = 5; using ( var m = new MemoryStream() ) { x = 3; } -x;", -3 )]
    [DataRow( "var x = 5; async { x; } -x;", -5 )]
    [DataRow( "var x = 5; enumerable { yield 1; } -x;", -5 )]
    [DataRow( "{ 5; } - 1;", -1 )]
    [DataRow( "{ 5; } + 1;", 1 )]
    [DataRow( "goto a; { a: 5; } + 1;", 1 )]
    [DataRow( "var x = 5; { if ( x > 1 ) { x = 3; } -x; }", -3 )]
    [DataRow( "var x = 5; if ( x > 1 ) { if ( x > 2 ) { x = 3; } -x; } else { 0; }", -3 )]
    [DataRow( "var x = 5; var f = () => { if ( x > 9 ) { return 3; } -x; }; f();", -5 )]
    [DataRow( "int F( int a ) { return a; } -F( 2 );", -2 )]
    public void Statement_ShouldEndAtItsOwnBody_BeforeAnOperator( string script, int expected ) =>
        AssertValue( script, expected );

    // As part of a value, the operator takes all of it, and not only the last block

    [TestMethod]
    [DataRow( "var x = 5; var y = if ( x > 1 ) { 10; } else { 20; } + 100; y;", 110 )]
    [DataRow( "var x = 1; var y = if ( x > 1 ) { 10; } else { 20; } + 100; y;", 120 )]
    [DataRow( "var x = 5; int y = if ( x > 1 ) { 10; } else { 20; } - x; y;", 5 )]
    [DataRow( "var x = 5; var y = if ( x > 1 ) { 10; } else { 20; } * x; y;", 50 )]
    [DataRow( "var x = 5; var y = 1 + if ( x > 1 ) { 10; } else { 20; } * x; y;", 51 )]
    [DataRow( "var x = 5; var y = if ( x > 1 ) { 10; } else if ( x > 0 ) { 20; } else { 30; } + 100; y;", 110 )]
    [DataRow( "var x = 5; var y = if ( x > 1 ) { 10; } else { 20; } == 10 ? 1 : 2; y;", 1 )]
    [DataRow( "var x = 5; var y = 0; y = if ( x > 1 ) { 10; } else { 20; } + 100; y;", 110 )]
    [DataRow( "var x = 5; ( if ( x > 1 ) { 10; } else { 20; } + 100 );", 110 )]
    [DataRow( "var x = 5; Math.Abs( if ( x > 1 ) { 10; } else { 20; } - 100 );", 90 )]
    [DataRow( "var x = 5; var f = () => { return if ( x > 1 ) { 10; } else { 20; } + 100; }; f();", 110 )]
    [DataRow( "var x = 5; var f = () => if ( x > 1 ) { 10; } else { 20; } + 100; f();", 110 )]
    [DataRow( "var x = 5; var y = if ( x > 1 ) { 10; } + 100; y;", 110 )]
    [DataRow( "var x = 5; var y = switch ( x ) { case 5: 10; default: 20; } + 100; y;", 110 )]
    [DataRow( "var y = try { 10; } catch { 20; } + 100; y;", 110 )]
    [DataRow( "var y = { 10; } + 100; y;", 110 )]
    [DataRow( "( { 10; } ) - 1;", 9 )]
    [DataRow( "( { 10; } - 1 );", 9 )]
    [DataRow( "var x = 5; x switch { 5 => 10, _ => 0 } - 1;", 9 )]
    [DataRow( "var x = 5; x - { 1; };", 4 )]
    [DataRow( "var a = new List<int> { 1, 2 }.Count + 1; a;", 3 )]
    [DataRow( "new List<int> { 1, 2 }.Count + 1;", 3 )]
    [DataRow( "{ new[] { 1, 2 }; }.Length + 1;", 3 )]
    public void Operator_ShouldTakeAllOfAValue( string script, int expected ) =>
        AssertValue( script, expected );

    // An operator that can't start a statement

    [TestMethod]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } * x;", "*" )]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } else { 20; } * x;", "*" )]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } == 10;", "==" )]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } != 10;", "!=" )]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } > 1;", ">" )]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } >= 1;", ">=" )]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } >> 1;", ">>" )]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } / 2;", "/" )]
    [DataRow( "var x = 5; if ( x > 1 ) { 10; } % 2;", "%" )]
    [DataRow( "{ true; } && false;", "&&" )]
    [DataRow( "{ true; } || false;", "||" )]
    [DataRow( "{ 5; } | 2;", "|" )]
    [DataRow( "{ \"a\"; } ?? \"b\";", "??" )]
    [DataRow( "{ \"a\"; } + \"b\";", "+" )]
    [DataRow( "if ( true ) { \"a\"; } else { \"b\"; } + $\"{1}\";", "+" )]
    [DataRow( "{ \"a\"; } + `{1}`;", "+" )]
    [DataRow( "{ 5; } ^ 2;", "^" )]
    [DataRow( "{ 1; } .. 5;", ".." )]
    [DataRow( "var x = 5; switch ( x ) { case 5: { x = 3; } * 2; default: 0; }", "*" )]
    [DataRow( "if ( true ) { if ( true ) { 1; } * 2; }", "*" )]
    [DataRow( "{ true; } ? 1 : 2;", "?" )]
    [DataRow( "{ 5; } = 2;", "=" )]
    [DataRow( "{ 5; } += 2;", "+=" )]
    [DataRow( "{ 5; } is int;", "is" )]
    [DataRow( "{ 5; } as object;", "as" )]
    [DataRow( "{ 5; } switch { 5 => 1, _ => 2 };", "switch" )]
    [DataRow( "{ new { A = 1 }; } with { A = 2 };", "with" )]
    public void Operator_ShouldBeRefused_AfterAStatementThatHasEnded( string script, string text )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.StartsWith( $"The '}}' has ended the statement, so '{text}' has no value before it. Put the statement in parentheses to use its value.", error.Message );
    }

    private static void AssertValue( string script, int expected )
    {
        Assert.AreEqual( expected, Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );
        Assert.AreEqual( expected, HyperbeeCompiler.Compile( Lambda<Func<int>>( Xs.Parse( script ) ) )() );
    }

    [TestMethod]
    [DataRow( "var x = 1\nvar y = 2;", 1, 10 )]
    [DataRow( "var x = 1 // one\nvar y = 2;", 1, 10 )]
    [DataRow( "var x = 1;\nvar f = ( int a ) => {\n    return a;\n}\n\nf( 1 );", 4, 2 )]
    [DataRow( "var a = new int[] { 1 } /* a */\na;", 1, 24 )]
    public void Error_ShouldPointAtTheEndOfTheStatement( string script, int line, int column )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.AreEqual( (line, column), (error.Line, error.Column) );
    }
}
