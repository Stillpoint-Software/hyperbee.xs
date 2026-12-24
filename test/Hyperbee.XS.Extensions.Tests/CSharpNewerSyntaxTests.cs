using System.Diagnostics;
using System.Linq.Expressions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Patterns, "out var", "using var" and lambdas without types, with the parts of XS that read a
/// script in pieces: the prompt, the debugger, and a lambda that is parsed for more than one type.
/// </summary>
[TestClass]
public class CSharpNewerSyntaxTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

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
    [DataRow( "5", "int a, b;", "b = 5;", "a + b;" )]
    [DataRow( "2 1", "int a, b = 1;", "`{a + 2} {b}`;" )]
    [DataRow( "12", "var r = 0;", "try { throw new Exception( \"12\" ); } catch ( Exception e ) when ( int.TryParse( e.Message, out var n ) ) { r = n; }", "r;" )]
    [DataRow( "3", "var i = 0;", "for ( ; ; ) { i++; if ( i == 3 ) break; }", "i;" )]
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
    [DataRow( "var x = 0;\ntry {\n    throw new Exception( \"a\" );\n} catch ( Exception e ) when ( e.Message == \"a\" ) {\n    x = 42;\n}\nx;", "1|2|2|3|4|5|7" )]
    [DataRow( "var x = 0;\ntry {\n    throw new Exception( \"a\" );\n} catch ( Exception e ) {\n    x = 42;\n}\nx;", "1|2|2|3|4|5|7" )]
    [DataRow( "var x = 41;\nfor ( ; ; ) {\n    x++;\n    break;\n}\nx;", "1|2|2|3|4|6" )]
    [DataRow( "var x = 41;\nfor ( var i = 0; i < 9; i++ ) {\n    x++;\n    break;\n}\nx;", "1|2|2|3|4|6" )]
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
