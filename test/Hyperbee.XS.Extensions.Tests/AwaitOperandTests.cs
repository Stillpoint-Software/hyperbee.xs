using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

// "await" applies to what comes directly after it, as "-" does: await f() + 1 is ( await f() ) + 1

[TestClass]
public class AwaitOperandTests
{
    private const string Start = "Func<int, Task<int>> f = x => Task.FromResult( x ); Func<string, Task<string>> t = x => Task.FromResult( x ); Func<bool, Task<bool>> b = x => Task.FromResult( x ); var y = 2; ";

    private static readonly XsVisitorConfig XsConfig = new( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] );

    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    public static IEnumerable<object[]> Scripts =>
        from test in new (string Script, object Expected)[]
        {
            // each level of operators
            ("await f( 5 ) + 1;", 6),
            ("1 + await f( 5 );", 6),
            ("await f( 5 ) - await f( 2 ) - 1;", 2),
            ("await f( 5 ) * 2 + 1;", 11),
            ("1 + await f( 5 ) * 2;", 11),
            ("await f( 5 ) % 3;", 2),
            ("await f( 5 ) ** 2 == 25;", true),
            ("await f( 5 ) << 1;", 10),
            ("await f( 5 ) > 4;", true),
            ("await f( 5 ) == 5;", true),
            ("await f( 5 ) != 5;", false),
            ("await f( 5 ) & 4;", 4),
            ("await f( 5 ) | 2;", 7),
            ("await f( 5 ) ^ 1;", 4),
            ("await b( true ) && await b( false );", false),
            ("await b( false ) || await b( true );", true),
            ("await b( true ) ? 1 : 2;", 1),
            ("await b( false ) ? await f( 1 ) : await f( 2 );", 2),
            ("await t( null ) ?? \"none\";", "none"),
            ("await t( \"a\" ) + \"b\";", "ab"),
            ("\"a\" + await t( \"b\" ) + \"c\";", "abc"),
            ("await f( 5 ) is 5;", true),
            ("await f( 5 ) is > 5 or 4;", false),
            ("await f( 5 ) switch { 5 => 1, _ => 2 };", 1),
            ("-await f( 5 ) + 1;", -4),
            ("!await b( true ) || y == 2;", true),
            ("( long ) await f( 5 ) + 1L;", 6L),

            // what belongs to the operand
            ("await Task.FromResult( \"abc\" ).ConfigureAwait( false );", "abc"),
            ("( await t( \"abc\" ) ).Length + 1;", 4),
            ("await new[] { f( 5 ), f( 6 ) }[ 1 ] + 1;", 7),
            ("await ( y == 2 ? f( 1 ) : f( 3 ) ) + 1;", 2),
            ("Task<int> n = null; await ( n ?? f( 4 ) );", 4),
            ("object o = f( 7 ); await o as Task<int> + 1;", 8),
            ("object o = f( 7 ); await ( Task<int> ) o + 1;", 8),
            ("await Task.FromResult( f( 3 ) ).Unwrap() + 1;", 4),
            ("await await Task.FromResult( f( 3 ) ) + 1;", 4),
            ("await async { 5; } + 1;", 6),

            // where an expression can stand
            ("var z = await f( 5 ) + 1; z;", 6),
            ("var z = 1; z += await f( 5 ) + 1; z;", 7),
            ("var z = 0; if ( await f( 5 ) > 4 ) { z = 1; } z;", 1),
            ("var z = 0; while ( await f( z ) < 3 ) { z++; } z;", 3),
            ("if ( true ) { return await f( 5 ) + 1; } 0;", 6),
            ("Math.Max( await f( 5 ) + 1, await f( 3 ) * 3 );", 9),
            ("new[] { await f( 5 ) + 1, 2 }[ 0 ];", 6),
            ("$\"{await f( 5 ) + 1}\";", "6")
        }
        select new object[] { test.Script, test.Expected };

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public async Task Await_ShouldApplyToItsOperand( string script, object expected )
    {
        foreach ( var compiler in new[] { "Hyperbee", "System", "Interpret" } )
            Assert.AreEqual( expected, await Run( Parse( script ), compiler ), compiler );

        // The text of the tree means the same

        var text = Parse( script ).ToXS( XsConfig );
        Assert.AreEqual( expected, await Run( Xs.Parse( text ), "System" ), text );
    }

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public async Task Await_ShouldApplyToItsOperand_WithADebugger( string script, object expected )
    {
        var debugger = new XsDebugger { Handler = _ => { }, BreakMode = BreakMode.Statements };

        Assert.AreEqual( expected, await Run( Xs.Parse( $"async {{ {Start}{script} }};", debugger ), "System" ) );
    }

    [TestMethod]
    [DataRow( "await y;" )]
    [DataRow( "await y + 1;" )]
    [DataRow( "await y ?? f( 1 );" )]
    [DataRow( "await y == 2 ? f( 1 ) : f( 2 );" )]
    public void Await_ShouldBeRefused_WhenItsOperandIsNoTask( string script )
    {
        var before = "async { " + Start;
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( before + script + " };" ) );

        Assert.Contains( "'await' needs something that can be waited for, such as a Task, but this is a 'System.Int32'.", error.Message );
        Assert.AreEqual( before.Length, error.Offset );
    }

    [TestMethod]
    [DataRow( "await;" )]
    [DataRow( "await + 1;" )]
    public void Await_ShouldBeRefused_WithoutAnOperand( string script )
    {
        Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( $"async {{ {script} }};" ) );
    }

    private static Expression Parse( string script ) => Xs.Parse( $"async {{ {Start}{script} }};" );

    private static async Task<object> Run( Expression body, string compiler )
    {
        var lambda = Expression.Lambda<Func<Task>>( body );
        var run = compiler == "Hyperbee" ? HyperbeeCompiler.Compile( lambda ) : lambda.Compile( preferInterpretation: compiler == "Interpret" );
        var task = run();

        await task;
        return ((dynamic) task).Result;
    }
}
