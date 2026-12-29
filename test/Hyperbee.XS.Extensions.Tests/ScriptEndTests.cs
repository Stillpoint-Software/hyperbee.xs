using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

// A script with a "return" gives a value at its end, unless its end is never reached.

[TestClass]
public class ScriptEndTests
{
    private const string First = "var x = 1; if ( x == 1 ) { return 5; } ";

    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    public static IEnumerable<object[]> Scripts =>
        from compiler in new[] { "Hyperbee", "System", "Interpret" }
        from test in new (string Script, int Expected)[]
        {
            (First + "throw new Exception();", 5),
            (First + "{ throw new Exception(); }", 5),
            (First + "if ( x == 2 ) { throw new Exception(); } else { return 6; }", 5),
            (First + "try { throw new Exception(); } catch { return 7; }", 5),
            (First + "try { x = 2; } finally { throw new Exception(); }", 5),
            (First + "switch ( x ) { case 1: return 7; default: throw new Exception(); }", 5),
            (First + "loop { x++; }", 5),
            (First + "loop { loop { break; } }", 5),
            (First + "while ( true ) { x++; }", 5),
            (First + "while ( true ) { while ( true ) { break; } }", 5),
            (First + "for ( ;; ) { x++; }", 5),
            (First + "for ( var i = 0; true; i++ ) { x++; }", 5),
            ("var x = 1; a: x++; if ( x > 5 ) { return x; } goto a;", 6),
            ("var x = 1; loop { x++; if ( x > 5 ) { return x; } }", 6),
            ("var x = 1; while ( true ) { x++; if ( x > 5 ) { return x; } }", 6),
            ("for ( var x = 1; ; x++ ) { if ( x > 5 ) { return x; } }", 6),
            ("var x = 1; switch ( x ) { case 1: return 7; default: throw new Exception(); }", 7),
            ("var x = 1; switch ( x ) { case > 0: return 7; default: throw new Exception(); }", 7),
            ("using var m = new MemoryStream(); if ( m.Length == 0 ) { return 5; } throw new Exception();", 5),
            ("var x = 1; using var m = new MemoryStream(); using var n = new MemoryStream(); if ( x == 1 ) { return 5; } throw new Exception();", 5),
            ("using ( var m = new MemoryStream() ) { if ( m.Length == 0 ) { return 5; } throw new Exception(); }", 5),
            ("foreach ( var x in new int[1] ) { return 5; } throw new Exception();", 5),
            ("Func<int> f = () => { " + First + "throw new Exception(); }; f();", 5)
        }
        select new object[] { compiler, test.Script, test.Expected };

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void Script_ShouldReturn_WhenItsEndIsNeverReached( string compiler, string script, int expected )
    {
        Assert.AreEqual( expected, Compile<Func<int>>( Xs.Parse( script ), compiler )() );
    }

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void Script_ShouldReturn_WithADebuggerAndAnInterrupt( string compiler, string script, int expected )
    {
        if ( compiler == "Interpret" )
            return;

        var debugger = new XsDebugger { Handler = _ => { }, BreakMode = BreakMode.Statements };

        Assert.AreEqual( expected, Compile<Func<int>>( Xs.Parse( script, debugger ), compiler )() );
        Assert.AreEqual( expected, Xs.Compile<Func<CancellationToken, int>>( script, ["cancel"], new XsCompileOptions { Interruptible = true } )( CancellationToken.None ) );
    }

    [TestMethod]
    [DataRow( "Hyperbee" )]
    [DataRow( "System" )]
    [DataRow( "Interpret" )]
    public async Task Async_ShouldReturn_WhenItsEndIsNeverReached( string compiler )
    {
        foreach ( var (body, expected) in new[]
        {
            (First + "await Task.Yield(); throw new Exception();", 5),
            ("var x = 1; while ( true ) { x++; await Task.Delay( 1 ); if ( x > 5 ) { return x; } }", 6),
            ("using var m = new MemoryStream(); await Task.Delay( 1 ); if ( m.Length == 0 ) { return 5; } throw new Exception();", 5)
        } )
        {
            Assert.AreEqual( expected, await Compile<Func<Task<int>>>( Xs.Parse( $"async {{ {body} }};" ), compiler )(), body );
        }
    }

    [TestMethod]
    [DataRow( First + "throw new Exception( \"end\" );" )]
    [DataRow( "var x = 1; switch ( x ) { case 0: return 7; default: throw new Exception( \"end\" ); }" )]
    [DataRow( "using var m = new MemoryStream(); if ( m.Length == 1 ) { return 5; } throw new Exception( \"end\" );" )]
    public void Script_ShouldThrow_AtItsEnd( string script )
    {
        var run = Expression.Lambda<Func<int>>( Xs.Parse( script.Replace( "x == 1", "x == 2" ) ) ).Compile();

        Assert.AreEqual( "end", Assert.ThrowsExactly<Exception>( () => run() ).Message );
    }

    [TestMethod]
    [DataRow( First + "Console.WriteLine();" )]
    [DataRow( First + "while ( x < 3 ) { x++; }" )]
    [DataRow( First + "while ( true ) { break; }" )]
    [DataRow( First + "for ( ;; ) { if ( x == 1 ) { break; } }" )]
    [DataRow( First + "loop { if ( x == 1 ) { break; } }" )]
    [DataRow( First + "if ( x == 1 ) { throw new Exception(); }" )]
    [DataRow( First + "switch ( x ) { case 1: return 7; }" )]
    [DataRow( First + "switch ( x ) { case 1: return 7; default: Console.WriteLine(); }" )]
    [DataRow( First + "switch ( x ) { case 1: Console.WriteLine(); break; default: return 7; }" )]
    [DataRow( First + "switch ( x ) { case 1: if ( x == 1 ) { break; } return 6; default: return 7; }" )]
    [DataRow( "using var m = new MemoryStream(); if ( m.Length == 0 ) { return 5; } Console.WriteLine();" )]
    [DataRow( "using ( var m = new MemoryStream() ) { if ( m.Length == 0 ) { return 5; } Console.WriteLine(); }" )]
    [DataRow( "goto a; { return 1; a: Console.WriteLine(); }" )]
    public void Script_ShouldBeRefused_WhenItsEndHasNoValue( string script )
    {
        Assert.Contains( "This can end without a value", Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) ).Message );
        Assert.Contains( "This can end without a value", Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( $"async {{ {script} }};" ) ).Message );
    }

    private static T Compile<T>( Expression body, string compiler ) where T : Delegate
    {
        var lambda = Expression.Lambda<T>( body );

        return compiler == "Hyperbee"
            ? HyperbeeCompiler.Compile( lambda )
            : lambda.Compile( preferInterpretation: compiler == "Interpret" );
    }
}
