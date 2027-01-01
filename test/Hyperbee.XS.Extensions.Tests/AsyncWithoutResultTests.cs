using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// An async block without a value at its end, after an await that gives one.
/// </summary>
[TestClass]
public class AsyncWithoutResultTests
{
    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create( typeof( Enumerable ).Assembly, typeof( List<> ).Assembly, typeof( AsyncWithoutResultTests ).Assembly ) )
    {
        Extensions = [.. XsExtensions.Extensions()]
    } );

    public static async Task<T> Later<T>( T value )
    {
        await Task.Delay( 1 );
        return value;
    }

    [TestMethod]
    [DataRow( "log.Add( x );", "1" )]
    [DataRow( "{ log.Add( x ); }", "1" )]
    [DataRow( "switch ( x ) { case 1: log.Add( 5 ); break; }", "5" )]
    [DataRow( "switch ( x ) { case 1: x = 5; break; default: x = 6; break; }", "" )]
    [DataRow( "if ( x == 1 ) { log.Add( 5 ); }", "5" )]
    [DataRow( "if ( x == 1 ) { x = 5; } else { \"a\"; }", "" )]
    [DataRow( "while ( x < 4 ) { log.Add( x++ ); }", "1,2,3" )]
    [DataRow( "for ( var i = 0; i < 2; i++ ) log.Add( i );", "0,1" )]
    [DataRow( "do { log.Add( x++ ); } while ( x < 3 );", "1,2" )]
    [DataRow( "foreach ( var i in [3, 4] ) { log.Add( i ); }", "3,4" )]
    [DataRow( "loop { log.Add( x ); break; }", "1" )]
    [DataRow( "try { log.Add( x ); } catch { log.Add( 9 ); }", "1" )]
    [DataRow( "try { x = 2; } catch { \"a\"; }", "" )]
    [DataRow( "try { log.Add( x ); } finally { log.Add( 2 ); }", "1,2" )]
    [DataRow( "using ( var m = new System.IO.MemoryStream() ) { log.Add( x ); }", "1" )]
    [DataRow( "lock ( log ) { log.Add( x ); }", "1" )]
    [DataRow( "log.Add( x ); return;", "1" )]
    [DataRow( "if ( x == 1 ) return; log.Add( x );", "" )]
    [DataRow( "if ( x == 2 ) return; log.Add( x );", "1" )]
    [DataRow( "again: x++; if ( x < 3 ) goto again;", "" )]
    [DataRow( "x = await Task.FromResult( 7 ); log.Add( x );", "7" )]
    [DataRow( "await Task.Delay( 1 ); x = await AsyncWithoutResultTests.Later( 8 ); log.Add( x );", "8" )]
    public void Block_ShouldEnd_AfterAnAwaitWithAValue( string end, string expected )
    {
        string[] starts =
        [
            "var x = await Task.FromResult( 1 );",
            "var x = await AsyncWithoutResultTests.Later( 1 );",
            "var x = 1; await AsyncWithoutResultTests.Later( \"a\" );",
            "var x = 1; await AsyncWithoutResultTests.Later( 2.5m );"
        ];

        foreach ( var start in starts )
        {
            var script = $"var log = new List<int>(); Task task = async {{ {start} {end} }}; task.Wait(); string.Join( \",\", log );";
            var lambda = Expression.Lambda<Func<string>>( Xs.Parse( script ) );

            Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )(), $"{script} with Hyperbee" );
            Assert.AreEqual( expected, lambda.Compile()(), $"{script} with .NET" );
            Assert.AreEqual( expected, lambda.Compile( preferInterpretation: true )(), $"{script} in the interpreter" );
        }
    }
}
