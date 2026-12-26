using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Each pass of a <c>foreach</c> has a variable of its own, as in C#. All passes of a <c>for</c> share one.
/// </summary>
[TestClass]
public class LoopVariableTests
{
    private const string Saved = "var fs = new List<Func<int>>(); ";
    private const string Read = " fs[0]() * 100 + fs[1]() * 10 + fs[2]();";

    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( Saved + "foreach ( var x in new[] { 1, 2, 3 } ) { fs.Add( () => x ); }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var x in new[] { 1, 2, 3 } ) fs.Add( () => x );" + Read, 123 )]
    [DataRow( Saved + "foreach ( var x in new List<int> { 1, 2, 3 } ) { int Get() => x; fs.Add( Get ); }" + Read, 123 )]
    [DataRow( Saved + "foreach ( int x in new List<object> { 1, 2, 3 } ) { fs.Add( () => x ); }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var ( x, y ) in new[] { ( 1, 0 ), ( 1, 1 ), ( 1, 2 ) } ) { fs.Add( () => x + y ); }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var t in new[] { ( a: 1, b: 0 ), ( a: 2, b: 0 ), ( a: 3, b: 0 ) } ) { fs.Add( () => t.a ); }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var x in new[] { 1, 2, 3 } ) { var y = x; fs.Add( () => y ); }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var x in new[] { 9, 1, 2, 3, 9 } ) { if ( x == 9 && fs.Count == 0 ) continue; if ( x == 9 ) break; fs.Add( () => x ); }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var x in new[] { 1, 2, 3 } ) { try { throw new Exception(); } catch { fs.Add( () => x ); } }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var x in new[] { 1, 2 } ) { foreach ( var y in new[] { 1, 2 } ) { fs.Add( () => x * 2 + y - 2 ); } }" + Read, 123 )]
    [DataRow( "new List<Func<int>>( new[] { 1, 2, 3 }.Select( a => { Func<int> f = null; foreach ( var x in new[] { a } ) f = () => x; return f; } ) ).Sum( f => f() );", 6 )]

    // A change stays in its own pass, and a function sees a later one

    [DataRow( Saved + "foreach ( var x in new[] { 0, 1, 2 } ) { fs.Add( () => x ); x++; }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var x in new[] { 0, 1, 2 } ) { fs.Add( () => ++x ); }" + Read, 123 )]
    [DataRow( Saved + "foreach ( var x in new[] { 0, 1, 2 } ) { fs.Add( () => ++x ); fs[0](); } fs[0]() * 100 + fs[1]() * 10 + fs[2]();", 423 )]

    // All passes of the others share one variable

    [DataRow( Saved + "for ( var i = 1; i < 4; i++ ) { fs.Add( () => i ); }" + Read, 444 )]
    [DataRow( Saved + "for ( var i = 1; i < 4; i++ ) { var x = i; fs.Add( () => x ); }" + Read, 123 )]
    [DataRow( Saved + "var i = 0; while ( i < 3 ) { i++; fs.Add( () => i ); }" + Read, 333 )]
    [DataRow( Saved + "var s = 0; foreach ( var x in new[] { 1, 2, 3 } ) { s = x; fs.Add( () => s ); }" + Read, 333 )]

    // In an async block, also when it waits in the loop

    [DataRow( "await async { " + Saved + "foreach ( var x in new[] { 1, 2, 3 } ) { fs.Add( () => x ); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "foreach ( var x in new[] { 1, 2, 3 } ) { await Task.Yield(); fs.Add( () => x ); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "foreach ( var x in new[] { 1, 2, 3 } ) { fs.Add( () => x ); await Task.Yield(); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "foreach ( var x in new[] { 0, 1, 2 } ) { fs.Add( () => x ); await Task.Yield(); x++; }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "foreach ( var x in await Task.FromResult( new[] { 1, 2, 3 } ) ) { await Task.Yield(); int Get() => x; fs.Add( Get ); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "foreach ( var ( x, y ) in new[] { ( 1, 0 ), ( 1, 1 ), ( 1, 2 ) } ) { await Task.Yield(); fs.Add( () => x + y ); await Task.Yield(); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "foreach ( int x in new List<object> { 1, 2, 3 } ) { await Task.Yield(); fs.Add( () => x ); await Task.Yield(); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "foreach ( long x in new[] { 1, 2, 3 } ) { await Task.Yield(); fs.Add( () => (int) x ); await Task.Yield(); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "foreach ( var x in new[] { 1, 2, 3 } ) { await Task.Yield(); var y = x; fs.Add( () => y ); await Task.Yield(); }" + Read + " };", 123 )]
    [DataRow( "var ts = new List<Task<int>>(); foreach ( var x in new[] { 1, 2, 3 } ) { ts.Add( async { await Task.Delay( 5 ); return x; } ); } ts[0].Result * 100 + ts[1].Result * 10 + ts[2].Result;", 123 )]
    [DataRow( "await async { var ts = new List<Task<int>>(); foreach ( var x in new[] { 1, 2, 3 } ) { await Task.Yield(); ts.Add( async { await Task.Delay( 5 ); return x; } ); } await ts[0] * 100 + await ts[1] * 10 + await ts[2]; };", 123 )]

    [DataRow( "await async { " + Saved + "for ( var i = 1; i < 4; i++ ) { await Task.Yield(); fs.Add( () => i ); }" + Read + " };", 444 )]
    [DataRow( "await async { " + Saved + "for ( var i = 1; i < 4; i++ ) { var y = i; fs.Add( () => y ); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "for ( var i = 1; i < 4; i++ ) { await Task.Yield(); var y = i; fs.Add( () => y ); }" + Read + " };", 123 )]
    [DataRow( "await async { " + Saved + "var i = 0; while ( i < 3 ) { await Task.Yield(); i++; var y = i; fs.Add( () => y ); }" + Read + " };", 123 )]

    // In an enumerable block, which stops at each yield

    [DataRow( "var fs = enumerable { foreach ( var x in new[] { 1, 2, 3 } ) { var y = x; Func<int> f = () => y; yield f; } }.ToList();" + Read, 123 )]

    [DataRow( "var fs = enumerable { foreach ( var x in new[] { 1, 2, 3 } ) { Func<int> f = () => x; yield f; } }.ToList();" + Read, 123 )]
    [DataRow( "var fs = enumerable { foreach ( var x in new[] { 0, 1, 2 } ) { Func<int> f = () => x; yield f; x++; } }.ToList();" + Read, 123 )]
    [DataRow( "var fs = enumerable { foreach ( var ( x, y ) in new[] { ( 1, 0 ), ( 1, 1 ), ( 1, 2 ) } ) { Func<int> f = () => x + y; yield f; } }.ToList();" + Read, 123 )]
    public void Function_ShouldSeeTheVariableOfItsPass( string script, int expected ) => AssertResult( script, expected );

    // A loop in a block, with a variable that the code around it has too

    [TestMethod]
    [DataRow( "var i = 5; var t = async { var s = 0; for ( i = 0; i < 3; i++ ) { s += i; } return s; }; t.Result * 10 + i;", 33 )]
    [DataRow( "var i = 5; var t = async { var s = 0; for ( i = 0; i < 3; i++ ) { await Task.Yield(); s += i; } return s; }; t.Result * 10 + i;", 33 )]
    [DataRow( "var i = 5; var f = () => async { for ( i = 0; i < 3; i++ ) { await Task.Yield(); } return i; }; f().Result * 10 + i;", 33 )]
    [DataRow( "var i = 5; var s = enumerable { for ( i = 0; i < 3; i++ ) { yield i; } }.Sum(); s * 10 + i;", 33 )]
    [DataRow( "var s = 0; for ( var i = 0; i < 3; i++ ) { s += async { var t = 0; for ( var j = 0; j <= i; j++ ) { await Task.Yield(); t += j; } return t; }.Result; } s;", 4 )]
    [DataRow( "for ( var i = 0; i < 2; i++ ) { } var t = async { var s = 0; for ( var i = 0; i < 3; i++ ) { await Task.Yield(); s += i; } return s; }; t.Result;", 3 )]
    [DataRow( "await async { var s = 0; for ( var i = 0; i < 3; i++ ) { s += i; } for ( var i = 0; i < 3; i++ ) { await Task.Yield(); s += i; } s; };", 6 )]
    public void Loop_ShouldUseTheVariableAroundTheBlock( string script, int expected ) => AssertResult( script, expected );

    private static void AssertResult( string script, int expected )
    {
        Check( script );
        Check( Xs.Parse( script ).ToXS( WriterConfig ) ); // what ToXS() writes gives the same

        void Check( string code )
        {
            // A block keeps what it was reduced to, so each compiler gets a tree of its own

            var hyperbee = HyperbeeCompiler.Compile( Lambda() )();
            var system = Lambda().Compile()();
            var interpreted = Lambda().Compile( preferInterpretation: true )();

            Assert.AreEqual( (expected, expected, expected), (hyperbee, system, interpreted), code );

            Expression<Func<int>> Lambda() => Expression.Lambda<Func<int>>( Xs.Parse( code ) );
        }
    }
}
