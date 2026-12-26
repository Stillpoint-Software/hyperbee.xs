using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

// A part of an "if", a "switch" or a "try" that throws has no value to give, so it takes the type of the others

[TestClass]
public class ThrowingBranchTests
{
    private const string Start = "var Fail = () => new InvalidOperationException( \"failed\" ); var n = 0; ";

    private static readonly XsVisitorConfig XsConfig = new( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] );

    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    public static IEnumerable<object[]> Scripts =>
        from test in new (string Script, object Expected)[]
        {
            ("var x = if ( true ) { 5; } else { throw Fail(); }; x + 1;", 6),
            ("var x = if ( false ) { throw Fail(); } else { 5; }; x + 1;", 6),
            ("var x = if ( false ) { n = 1; throw Fail(); } else { 5; }; x + 1;", 6),
            ("var x = if ( false ) throw Fail(); else 5; x + 1;", 6),
            ("var x = if ( n > 5 ) { throw Fail(); } else if ( n > 4 ) { throw Fail(); } else { 5; }; x;", 5),
            ("var x = if ( n > 5 ) { if ( n > 6 ) { throw Fail(); } else { throw Fail(); } } else { \"a\"; }; x;", "a"),
            ("var x = if ( false ) { throw Fail(); } else { null; }; x == null;", true),
            ("if ( false ) { throw Fail(); } else { 5; }", 5),
            ("if ( true ) { 5; } else { throw Fail(); }", 5),
            ("var x = if ( true ) { throw Fail(); } else { 5; }; x;", "failed"),

            ("var x = switch ( 2 ) { case 1: throw Fail(); case 2: 5; default: 6; }; x + 1;", 6),
            ("var x = switch ( 2 ) { case 1: 4; default: throw Fail(); }; x + 1;", "failed"),
            ("var x = switch ( 1 ) { case 1: 4; default: throw Fail(); }; x + 1;", 5),
            ("var x = switch ( 1 ) { case 1: case 2: 4; case 3: n = 1; throw Fail(); default: throw Fail(); }; x + 1;", 5),
            ("var x = switch ( 7 ) { case > 9: throw Fail(); case > 5: 4; default: throw Fail(); }; x + 1;", 5),
            ("object o = 7; var x = switch ( o ) { case string: throw Fail(); case int i when i > 5: i; default: 0; }; x + 1;", 8),
            ("switch ( 2 ) { case 1: throw Fail(); default: 5; }", 5),

            ("var x = try { throw Fail(); } catch { 5; }; x + 1;", 6),
            ("var x = try { n = 1; throw Fail(); } catch ( InvalidOperationException e ) { e.Message; }; x;", "failed"),
            ("var x = try { 5; } catch { n = 1; throw; }; x + 1;", 6),
            ("var x = try { throw Fail(); } catch ( ArgumentException ) { throw; } catch { 5; } finally { n = 9; }; x + n;", 14),
            ("var x = try { try { throw Fail(); } catch { throw; } } catch { 5; }; x;", 5),
            ("try { throw Fail(); } catch { 5; }", 5),
            ("var x = try { throw Fail(); (object) 1; } catch { \"a\"; }; x;", "a"),
            ("var x = if ( n == 0 ) { 5; } else { try { throw Fail(); } catch ( Exception e ) { throw new Exception( e.Message ); } finally { n = 2; } }; x;", 5),
            ("var x = if ( n == 0 ) { 5; } else { switch ( n ) { case 1: throw Fail(); default: n = 3; throw Fail(); } }; x;", 5),
            ("var x = if ( n == 0 ) { 5; } else { switch ( n ) { case > 1: throw Fail(); default: n = 3; throw Fail(); } }; x;", 5),
            ("try { 5; } catch { n = 1; throw; }", 5),

            // in functions and blocks
            ("var f = ( int x ) => { if ( x > 5 ) { throw Fail(); } else { x; } }; f( 5 ) + 1;", 6),
            ("Func<int, int> f = x => { if ( x > 1 ) { x; } else { throw Fail(); } }; f( 5 );", 5),
            ("Func<int, object> f = x => { if ( x > 5 ) { throw Fail(); } else { \"a\"; } }; f( 5 );", "a"),
            ("Action f = () => { if ( n > 5 ) { throw Fail(); } else { n = 5; } }; f(); n;", 5),
            ("Action f = () => { if ( n > 9 ) { return; } if ( n > 5 ) { throw Fail(); } else { n = 5; } }; f(); n;", 5),
            ("for ( var i = 0; i < 3; i++ ) { if ( i > 5 ) { throw Fail(); } else { n += i; } } n;", 3),
            ("if ( n > 5 ) { return 1; } if ( n > 4 ) { throw Fail(); } else { 5; }", 5),
            ("( await async { if ( n > 5 ) { throw Fail(); } else { await Task.FromResult( 5 ); } } ) + 1;", 6),
            ("( await async { try { await Task.Yield(); throw Fail(); } catch { await Task.FromResult( 5 ); } } ) + 1;", 6),
            ("( await async { switch ( await Task.FromResult( 1 ) ) { case 1: 5; default: throw Fail(); } } ) + 1;", 6),

            // no value on either side
            ("if ( n > 5 ) { throw Fail(); } else { Console.Write( \"\" ); } 1;", 1),
            ("if ( n < 5 ) { n = 7; } else { throw Fail(); } n;", 7),
            ("switch ( n ) { case 0: n = 7; break; default: throw Fail(); } n;", 7)
        }
        select new object[] { test.Script, test.Expected };

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void Script_ShouldTakeTheTypeOfTheOtherParts( string script, object expected )
    {
        Verify( Xs.Parse( Start + script ), expected );
    }

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void Script_ShouldDoTheSame_AsWrittenText( string script, object expected )
    {
        Verify( Xs.Parse( Xs.Parse( Start + script ).ToXS( XsConfig ) ), expected );
    }

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void Script_ShouldDoTheSame_WithADebugger( string script, object expected )
    {
        var debugger = new XsDebugger { BreakMode = BreakMode.Statements, Handler = _ => { } };

        Verify( Xs.Parse( Start + script, null, new XsCompileOptions { Debugger = debugger } ), expected );
    }

    [TestMethod]
    [DataRow( "var x = if ( true ) { throw new Exception(); } else { throw new Exception(); };", "has no value" )]
    [DataRow( "var x = try { throw new Exception(); } catch { throw; };", "has no value" )]
    [DataRow( "var x = switch ( 1 ) { case 1: throw new Exception(); default: throw new Exception(); };", "has no value" )]
    [DataRow( "var x = if ( true ) { throw new Exception(); } else { Console.WriteLine(); };", "has no value" )]
    [DataRow( "var x = switch ( 1 ) { case 1: 5; case 2: \"a\"; default: throw new Exception(); };", "has no value" )]
    [DataRow( "var x = switch ( 1 ) { case 1: 5; case 2: throw new Exception(); };", "has no value" )]
    [DataRow( "var x = try { throw new Exception(); } catch ( ArgumentException ) { 5; } catch { \"a\"; };", "has no value" )]
    [DataRow( "var x = if ( true ) { 5; } else { switch ( 1 ) { case 1: throw new Exception(); default: Console.WriteLine(); } };", "has no value" )]
    [DataRow( "var x = if ( true ) { 5; } else { switch ( 1 ) { case 1: Console.WriteLine(); default: throw new Exception(); } };", "has no value" )]
    [DataRow( "var x = if ( true ) { 5; } else { switch ( 1 ) { case 1: throw new Exception(); case 2: Console.WriteLine(); default: throw new Exception(); } };", "has no value" )]
    [DataRow( "var x = if ( true ) { 5; } else { try { throw new Exception(); } catch ( ArgumentException ) { throw; } catch { Console.WriteLine(); } };", "has no value" )]
    [DataRow( "var x = try { \"a\"; } catch { new List<int>(); };", "has no value" )]
    [DataRow( "var x = try { (object) 1; } catch { 5; };", "has no value" )]
    public void Script_ShouldBeRefused_WhenNoPartOrNotEachOtherPartHasTheValue( string script, string message )
    {
        Assert.Contains( message, Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) ).Message );
    }

    private static void Verify( Expression body, object expected )
    {
        var lambda = Expression.Lambda<Func<object>>( Expression.Convert( body, typeof( object ) ) );

        foreach ( var run in new[] { HyperbeeCompiler.Compile( lambda ), lambda.Compile(), lambda.Compile( preferInterpretation: true ) } )
            Assert.AreEqual( expected, Outcome( run ) );
    }

    private static object Outcome( Func<object> run )
    {
        try
        {
            return run();
        }
        catch ( InvalidOperationException exception )
        {
            return exception.Message;
        }
    }
}
