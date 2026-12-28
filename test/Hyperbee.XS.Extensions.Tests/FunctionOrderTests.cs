using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A function can be called above its declaration, but only below the variables that it uses.
/// </summary>
[TestClass]
public class FunctionOrderTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    // "^" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    [DataRow( "var r = ^F(); var start = 41; int F() => start; r;", "start" )]
    [DataRow( "var r = ^F(); const int start = 41; int F() => start; r;", "start" )]
    [DataRow( "var r = ^F(); int start; start = 41; int F() => start; r;", "start" )]
    [DataRow( "var r = ^F(); int start = 41; int F() => start; r;", "start" )]
    [DataRow( "var x = ^F(); int F() => x; x;", "x" )]
    [DataRow( "^F(); var x = 1; void F() { x = 2; } x;", "x" )]
    [DataRow( "^F(); var x = 1; void F() { x++; } x;", "x" )]
    [DataRow( "var r = ^F(); var ( a, b ) = ( 1, 2 ); int F() => b; r;", "b" )]
    [DataRow( "var ( a, b ) = ( ^F(), 1 ); int F() => b; a;", "b" )]
    [DataRow( "var r = ^F(); int.TryParse( \"5\", out var n ); int F() => n; r;", "n" )]
    [DataRow( "int.TryParse( ^F().ToString(), out var n ); int F() => n; n;", "n" )]
    [DataRow( "object o = 5; var r = ^F(); var s = o is int n ? n : 0; int F() => n; r;", "n" )]

    // By way of another function, a lambda, a delegate or a block

    [DataRow( "var r = ^G(); var start = 41; int G() => F(); int F() => start; r;", "start" )]
    [DataRow( "int G() => F(); var r = ^G(); var start = 41; int F() => start; r;", "start" )]
    [DataRow( "int G( int n ) => n == 0 ? 0 : F( n - 1 ); var r = ^G( 2 ); var start = 41; int F( int n ) => G( n ) + start; r;", "start" )]
    [DataRow( "Func<int> f = () => ^F(); var start = 41; int F() => start; f();", "start" )]
    [DataRow( "Func<int> f = ^F; var start = 41; int F() => start; f();", "start" )]
    [DataRow( "var r = new[] { 1 }.Select( ^F ).First(); var start = 41; int F( int x ) => start; r;", "start" )]
    [DataRow( "var r = 0; if ( r == 0 ) { r = ^F(); } var start = 41; int F() => start; r;", "start" )]
    [DataRow( "var r = 0; { int G() => ^F(); r = G(); } var start = 41; int F() => start; r;", "start" )]
    [DataRow( "var r = 0; while ( r < 1 ) { r += ^F(); } var start = 41; int F() => start; r;", "start" )]
    [DataRow( "var r = ^F(); var start = 41; int F() { int G() => start; return G(); } r;", "start" )]
    [DataRow( "var r = ^F(); var start = 41; int F() { var g = () => start; return g(); } r;", "start" )]
    [DataRow( "var r = async { ^F(); }.Result; var start = 41; int F() => start; r;", "start" )]

    [DataRow( "var ( a, b ) = ( 1, ^F() ); int F() => a; b;", "a" )]
    [DataRow( "var ( a, ( b, c ) ) = ( 1, ( 2, ^F() ) ); int F() => b; c;", "b" )]
    [DataRow( "( int a, var b ) = ( 1, ^G() ); int G() => F(); int F() => a; b;", "a" )]

    // In a block, a lambda, a function, an async block and an enumerable block

    [DataRow( "{ var r = ^F(); var start = 41; int F() => start; r; }", "start" )]
    [DataRow( "Func<int> f = () => { var r = ^F(); var start = 41; int F() => start; return r; }; f();", "start" )]
    [DataRow( "int H() { var r = ^F(); var start = 41; int F() => start; return r; } H();", "start" )]
    [DataRow( "var r = 1 switch { 1 => ^F(), _ => 0 }; var start = 41; int F() => start; r;", "start" )]
    [DataRow( "var r = $\"{^F()}\"; var start = 41; int F() => start; r;", "start" )]
    [DataRow( "var r = new List<int> { ^F() }; var start = 41; int F() => start; r;", "start" )]
    [DataRow( "return ^F(); var start = 41; int F() => start;", "start" )]
    [DataRow( "async { var r = ^F(); var start = 41; int F() => start; r; }.Result;", "start" )]
    [DataRow( "enumerable { yield ^F(); var start = 41; int F() => start; }.First();", "start" )]
    [DataRow( "for ( var i = 0; i < 1; i++ ) { var r = ^F(); var start = i; int F() => start; }", "start" )]
    [DataRow( "try { ^F(); var start = 41; int F() => start; } catch { }", "start" )]
    public void Function_ShouldBeRefused_AboveAVariableThatItUses( string marked, string variable )
    {
        var script = marked.Replace( "^", "" );

        foreach ( var debugger in new[] { null, new XsDebugger() } )
        {
            var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script, debugger ) );

            StringAssert.Contains( error.Message, $"is used above the variable '{variable}' that it needs" );
            Assert.AreEqual( marked.IndexOf( '^' ), error.Offset, marked );
        }
    }

    [TestMethod]
    [DataRow( "var start = 41; var r = F(); int F() => start + 1; r;" )]
    [DataRow( "int start; var r = F(); start = 1; int F() => start + 42; r;" )]
    [DataRow( "var r = F(); var start = 41; int F() => 42; r;" )]
    [DataRow( "var r = F(); var start = 41; int F() { return 42; } r;" )]
    [DataRow( "var r = F(); var start = 41; int F() => 42; int G() => start; G(); r;" )]
    [DataRow( "int G() => F(); var start = 42; int F() => start; G();" )]
    [DataRow( "var start = 42; { var r = F(); int F() => start; r; }" )]
    [DataRow( "var start = 1; { var r = F(); start = 2; int F() => start + 41; r; }" )]
    [DataRow( "{ var r = F(); int F() => 42; r; }" )]
    [DataRow( "Func<int, int> f = x => { var r = F(); int F() => x + 1; return r; }; f( 41 );" )]
    [DataRow( "int H( int x ) { var r = F(); int F() => x + 1; return r; } H( 41 );" )]
    [DataRow( "var s = 0; for ( var i = 0; i < 4; i++ ) { s += F(); int F() => i * 7; } s;" )]
    [DataRow( "var s = 0; foreach ( var i in new[] { 40, 2 } ) { s += F(); int F() => i; } s;" )]
    [DataRow( "try { throw new Exception( \"42\" ); } catch ( Exception e ) { var r = F(); int F() => int.Parse( e.Message ); r; }" )]
    [DataRow( "int.TryParse( \"42\", out var n ) ? F() : 0; int F() => n;" )]
    [DataRow( "object o = 42; var r = o is int n && F() == 42 ? 42 : 0; int F() => n; r;" )]
    [DataRow( "var ( a, b ) = ( 40, 2 ); var r = F(); int F() => a + b; r;" )]
    [DataRow( "var start = 40; start += F(); int F() => start - 38; start;" )]
    [DataRow( "async { var start = 41; await Task.Yield(); var r = F(); int F() => start + 1; r; }.Result;" )]
    [DataRow( "enumerable { var start = 42; yield F(); int F() => start; }.First();" )]
    [DataRow( "var r = F( 3 ); int F( int start ) => start * 14; r;" )]
    [DataRow( "var r = F(); int F() { var start = 42; return start; } r;" )]
    public void Function_ShouldRun_BelowTheVariablesThatItUses( string script )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ), Xs.Parse( script, new XsDebugger() ) } )
        {
            var lambda = Expression.Lambda<Func<int>>( parsed );

            Assert.AreEqual( 42, HyperbeeCompiler.Compile( lambda )() );
            Assert.AreEqual( 42, lambda.Compile()() );
        }
    }

    // A prompt parses each script into the scope of the ones before

    [TestMethod]
    public void Prompt_ShouldUseTheVariablesOfScriptsBefore()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );

        Xs.Parse( "var start = 41;", scope: scope );
        Xs.Parse( "var r = F(); start = 5; int F() => start; r;", scope: scope );

        Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( "G(); var late = 1; int G() => start + late;", scope: scope ) );
    }
}
