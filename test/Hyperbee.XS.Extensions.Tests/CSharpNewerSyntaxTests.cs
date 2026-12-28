using System.Diagnostics;
using System.Linq.Expressions;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Patterns, "out var", "using var" and lambdas without types, with the parts of XS that read a
/// script in pieces: the prompt, the debugger, and a lambda that is parsed for more than one type.
/// </summary>
[TestClass]
public class CSharpNewerSyntaxTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    // A notebook gives and reads the values of variables between two commands

    [TestMethod]
    public void AHost_ShouldChangeAndReadAVariableThatALambdaUses()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();

        Run( "var x = 1; Action add = () => { x++; };" );
        state["x"] = 10;

        Assert.AreEqual( 11, Run( "add(); x;" ) );

        ((Action) state["add"])();
        Assert.AreEqual( 11, state["x"] );

        scope.RefreshState( state );
        Assert.AreEqual( 12, state["x"] );

        state["x"] = 20;
        scope.RefreshState( state );
        Assert.AreEqual( 20, state["x"] );
        Assert.AreEqual( 21, Run( "add(); x;" ) );

        object Run( string script ) => Xs.ParseWithState( script, scope, state ).InvokeWithState( scope );
    }

    [TestMethod]
    [DataRow( "7", "int.TryParse( \"7\", out var n );", "n;" )]
    [DataRow( "3", "object o = \"abc\";", "o is string s;", "s.Length;" )]
    [DataRow( "12", "var l = new List<int> { 1, 5 };", "var k = 2;", "l.Select( x => x * k ).Sum();" )]
    [DataRow( "6", "Func<int, int> f = x => x + 1;", "f( 5 );" )]
    [DataRow( "True", "var m = new System.IO.MemoryStream();", "m is { CanWrite: true };" )]
    [DataRow( "2", "int.TryParse( \"1\", out var n );", "int.TryParse( \"2\", out n );", "n;" )]
    [DataRow( "b", "var x = 2;", "x switch { 1 => \"a\", var y when y > 1 => \"b\", _ => \"c\" };" )]
    [DataRow( "True", "int.TryParse( \"1\", out _ );" )]
    [DataRow( "6", "( 2 + 1 ) switch { var y => y * 2 };" )]
    [DataRow( "7", "object o = 7;", "o;" )]
    [DataRow( "5", "string s = null;", "s ?? \"5\";" )]
    [DataRow( "9", "IEnumerable<int> e = new List<int> { 4, 5 };", "e.Sum();" )]
    [DataRow( "5", "int? x = null;", "x = 5;", "x;" )]
    [DataRow( "a1", "var x = 1;", "var x = \"a\" + x;", "x;" )]
    [DataRow( "11", "var x = 1;", "Func<int, int> f = x => x + 1;", "f( 10 );" )]
    [DataRow( "1", "var x = 1;", "{ var y = 5; y; }", "x;" )]
    [DataRow( "2", "var x = 0; Action f = () => { x++; };", "f(); f();", "x;" )]
    [DataRow( "2", "var x = 0;", "Action f = () => { x++; };", "f();", "f(); x;" )]
    [DataRow( "7", "var x = 0; Func<int> f = () => x;", "x = 7;", "f();" )]
    [DataRow( "5 b", "var x = 5; Func<int> f = () => x;", "var x = \"b\";", "f() + \" \" + x;" )]
    [DataRow( "6 9", "var x = 5; Func<int> f = () => x;", "var x = x + 4;", "Action g = () => { x = x; }; g(); ( f() + 1 ) + \" \" + x;" )]
    [DataRow( "3 4", "var t = ( 1, 4 ); Action f = () => { t.Item1++; };", "f();", "t.Item1++;", "t.Item1 + \" \" + t.Item2;" )]
    [DataRow( "3", "var t = ( 1, 4 ); Action f = () => { t.Item1++; }; void Add( ref int a ) { a++; }", "Add( ref t.Item1 );", "f(); t.Item1;" )]
    [DataRow( "2", "var e = new List<int> { 1, 2 }.GetEnumerator(); Func<bool> f = () => e.MoveNext();", "f(); e.MoveNext();", "e.Current;" )]
    [DataRow( "5", "var x = 1; Action f = () => { int.TryParse( \"5\", out x ); };", "f();", "x;" )]
    [DataRow( "3", "var n = 0; void Add() { n++; }", "Add(); Add();", "n++; n;" )]
    [DataRow( "9", "var x = 1; var t = async { await Task.Delay( 150 ); x = 9; };", "x;", "t.Wait();", "x;" )]
    [DataRow( "5", "var x = 1; var go = new TaskCompletionSource<int>(); var t = async { var d = await go.Task; x += d; };", "x = 3;", "go.SetResult( 2 ); t.Wait(); x;" )]
    [DataRow( "3", "var x = 1; var go = new TaskCompletionSource<int>(); var t = async { x += await go.Task; };", "x = 3;", "go.SetResult( 2 ); t.Wait(); x;" )]
    [DataRow( "5", "int a, b;", "b = 5;", "a + b;" )]
    [DataRow( "2 1", "int a, b = 1;", "`{a + 2} {b}`;" )]
    [DataRow( "12", "var r = 0;", "try { throw new Exception( \"12\" ); } catch ( Exception e ) when ( int.TryParse( e.Message, out var n ) ) { r = n; }", "r;" )]
    [DataRow( "3", "var i = 0;", "for ( ; ; ) { i++; if ( i == 3 ) break; }", "i;" )]
    // A lambda that uses the exception, which the interpreter of .NET loses
    [DataRow( "3", "var r = 0;", "try { throw new Exception( \"abc\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; r = f(); }", "r;" )]
    [DataRow( "5", "var r = 0;", "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( new[] { \"a\", \"b\" }.Any( x => x == e.Message ) ) { r = 5; }", "r;" )]
    [DataRow( "2", "var r = 0;", "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( new[] { \"b\" }.Any( x => x == e.Message ) ) { r = 1; } catch { r = 2; }", "r;" )]
    [DataRow( "1", "var r = 0;", "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( e.Message == \"a\" ) { Func<int> f = () => e.Message.Length; r = f(); }", "r;" )]
    [DataRow( "2", "var r = 0;", "try { throw new Exception( \"a\" ); } catch ( Exception e ) { e = new Exception( \"ab\" ); Func<int> f = () => e.Message.Length; r = f(); }", "r;" )]
    [DataRow( "3", "var r = 0;", "try { throw new Exception( \"a\" ); } catch ( Exception e ) { try { throw new Exception( \"ab\" ); } catch ( Exception i ) { Func<int> f = () => e.Message.Length + i.Message.Length; r = f(); } }", "r;" )]
    [DataRow( "1 2 3", "var l = new List<Func<int>>();", "for ( var i = 1; i < 4; i++ ) { try { throw new Exception( new string( 'a', i ) ); } catch ( Exception e ) { l.Add( () => e.Message.Length ); } }", "string.Join( \" \", l.Select( f => f() ) );" )]
    [DataRow( "7", "var f = ( int n ) => { try { throw new Exception( \"ab\" ); } catch ( Exception e ) { Func<int> g = () => e.Message.Length + n; return g(); } };", "f( 5 );" )]
    [DataRow( "1", "var r = 0;", "try { try { throw new Exception( \"a\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; r = f(); throw; } } catch { }", "r;" )]
    [DataRow( "3", "var t = async { var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; r = await Task.FromResult( f() ); } r; };", "t.Result;" )]
    [DataRow( "5", "var t = async { var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( new[] { \"a\" }.Contains( e.Message ) ) { r = await Task.FromResult( 5 ); } r; };", "t.Result;" )]
    [DataRow( "3", "var q = enumerable { var n = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; n = f(); } yield n; };", "q.First();" )]
    [DataRow( "6 3", "var t = ( 1, 2 ); Func<int> f = () => { t.Item2++; return 5; };", "t.Item1 = f() + 1;", "t.Item1 + \" \" + t.Item2;" )]
    [DataRow( "7", "var t = ( ( 1, 2 ), 3 ); Action f = () => { t.Item1.Item2 = 7; };", "f();", "t.Item1.Item2;" )]
    [DataRow( "9", "var t = ( 1, 2, 3, 4, 5, 6, 7, 8 ); Action f = () => { t.Item8++; };", "f();", "t.Item8;" )]
    [DataRow( "3", "var t = ( 1, 2 ); Set( ref t.Item1 ); t.Item1; void Set( ref int a ) { a = 3; t = t; }" )]
    [DataRow( "4", "var x = 1; IEnumerable<int> q = enumerable { yield x; yield x; };", "x = 2;", "q.Sum();" )]
    [DataRow( "2", "var x = 0; Action f = () => { Action g = () => { x++; }; g(); g(); };", "f();", "x;" )]
    public void Prompt_ShouldKeepVariables( string expected, params string[] scripts )
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();
        object result = null;

        foreach ( var script in scripts )
            result = Xs.ParseWithState( script, scope, state ).InvokeWithState( scope );

        Assert.AreEqual( expected, result?.ToString() );
    }

    // A host can compile the expression itself, with the interpreter of .NET

    [TestMethod]
    [DataRow( "var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; r = f(); } r;", 3 )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( new[] { \"a\" }.Any( x => x == e.Message ) ) { r = 5; } r;", 5 )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( new[] { \"a\" }.Any( x => x == e.Message ) ) { r = e.Message.Length; } r;", 1 )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) { e = new Exception( \"ab\" ); Func<int> f = () => e.Message.Length; r = f(); } r;", 2 )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( new[] { \"b\" }.Any( x => x == e.Message ) ) { r = 5; } catch ( Exception ) { r = 6; } r;", 6 )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( r == 1 ) { Func<int> f = () => e.Message.Length; r = f(); } catch { r = 7; } r;", 7 )]
    [DataRow( "try { throw new Exception( \"abc\" ); 1; } catch ( Exception e ) { Func<int> f = () => e.Message.Length; f(); };", 3 )]
    [DataRow( "var r = 0; try { try { throw new Exception( \"ab\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; r = f(); throw; } } catch { } r;", 2 )]
    [DataRow( "async { var r = 0; try { throw new Exception( \"abc\" ); } catch ( Exception e ) { Func<int> f = () => e.Message.Length; r = await Task.FromResult( f() ); } r; }.Result;", 3 )]
    public void Interpreter_ShouldKeepTheException_ThatALambdaUses( string script, int expected )
    {
        var expression = Xs.Parse( script );

        Assert.AreEqual( expected, System.Linq.Expressions.Expression.Lambda<Func<int>>( expression ).Compile( preferInterpretation: true )() );
        Assert.AreEqual( expected, System.Linq.Expressions.Expression.Lambda<Func<int>>( expression ).Compile()() );

        // It is written as the script had it

        var text = expression.ToXS( new XsVisitorConfig( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] ) );

        Assert.DoesNotContain( "e = e", text );
        Assert.AreEqual( expected, System.Linq.Expressions.Expression.Lambda<Func<int>>( Xs.Parse( text ) ).Compile( preferInterpretation: true )() );
    }

    [TestMethod]
    public void Prompt_ShouldCloseUsing_WhenTheScriptEnds()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();

        Xs.ParseWithState( "var m = new System.IO.MemoryStream();", scope, state ).InvokeWithState( scope );

        Assert.AreEqual( true, Xs.ParseWithState( "using var c = m; c.CanWrite;", scope, state ).InvokeWithState( scope ) );
        Assert.AreEqual( false, Xs.ParseWithState( "m.CanWrite;", scope, state ).InvokeWithState( scope ) );
    }

    [TestMethod]
    [DataRow( "var l = new List<int> { 1 };\nl.Sum( x => {\n    var y = x;\n    return y + 41;\n} );", "1|2|3|4" )]
    [DataRow( "object o = 42;\nif ( o is int n )\n    n;\nelse\n    0;", "1|2|3" )]
    [DataRow( "var x = 1;\nvar f = ( int x ) => {\n    return x + 40;\n};\nf( 2 );", "1|2|5|3" )]
    [DataRow( "using var m = new System.IO.MemoryStream();\nm.WriteByte( 1 );\n42;", "1|2|3" )]
    [DataRow( "int a, b;\na = 40;\nb = 2;\n`{a + b}`.Length + 40;", "1|2|3|4" )]
    [DataRow( "var x = 0;\ntry {\n    throw new Exception( \"a\" );\n} catch ( Exception e ) when ( e.Message == \"a\" ) {\n    x = 42;\n}\nx;", "1|2|3|4|5|7" )]
    [DataRow( "var x = 0;\ntry {\n    throw new Exception( \"a\" );\n} catch ( Exception e ) {\n    x = 42;\n}\nx;", "1|2|3|4|5|7" )]
    [DataRow( "var x = 41;\nfor ( ; ; ) {\n    x++;\n    break;\n}\nx;", "1|2|3|4|6" )]
    [DataRow( "var x = 41;\nfor ( var i = 0; i < 9; i++ ) {\n    x++;\n    break;\n}\nx;", "1|2|3|4|6" )]
    public void Debugger_ShouldStopOnceOnEachStatement( string script, string lines )
    {
        var hits = new List<int>();
        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Handler = hit => hits.Add( hit.Line ) };

        var result = Expression.Lambda<Func<int>>( Xs.Parse( script, debugger ) ).Compile()();

        Assert.AreEqual( 42, result );
        Assert.AreEqual( lines, string.Join( "|", hits ) );
    }

    [TestMethod]
    public void NestedLambdas_ShouldParseQuickly()
    {
        var script = "x0";

        for ( var i = 7; i >= 0; i-- )
            script = $"new List<int> {{ 1, 2 }}.Select( x{i} => {script} ).Sum()";

        var watch = Stopwatch.StartNew();
        var result = Expression.Lambda<Func<int>>( Xs.Parse( script + ";" ) ).Compile()();

        Assert.AreEqual( 3 * 128, result );
        Assert.IsLessThan( 5, watch.Elapsed.TotalSeconds, $"It took {watch.Elapsed.TotalSeconds:F1} s." );
    }
}
