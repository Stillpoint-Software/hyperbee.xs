using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class ValueTaskTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    // An async block is a Task, and a ValueTask where one is asked for

    [TestMethod]
    [DataRow( "ValueTask<int> t = async { 42; }; t.AsTask().Result;" )]
    [DataRow( "ValueTask<int> t = async { await Task.Yield(); return 42; }; t.AsTask().Result;" )]
    [DataRow( "ValueTask<long> t = async { await Task.Yield(); return 42; }; (int) t.AsTask().Result;" )]
    [DataRow( "ValueTask<object> t = async { if ( 1 > 2 ) return \"a\"; return 42; }; (int) t.AsTask().Result;" )]
    [DataRow( "var r = 0; ValueTask t = async { await Task.Delay( 1 ); r = 42; }; t.AsTask().Wait(); r;" )]
    [DataRow( "ValueTask t = async { }; t.IsCompleted ? 42 : 0;" )]
    [DataRow( "Func<ValueTask<int>> f = () => async { await Task.Yield(); return 42; }; f().AsTask().Result;" )]
    [DataRow( "Func<int, ValueTask<long>> f = x => async { await Task.Yield(); return x; }; (int) f( 42 ).AsTask().Result;" )]
    [DataRow( "ValueTask<int> F( int x ) => async { await Task.Yield(); return x; }; F( 42 ).AsTask().Result;" )]
    [DataRow( "async { ValueTask<int> t = async { await Task.Yield(); return 42; }; return await t; }.Result;" )]
    [DataRow( "ValueTask t = async { throw new FormatException(); }; t.IsFaulted ? 42 : 0;" )]
    [DataRow( "ValueTask<int> t = async { throw new FormatException(); }; t.IsFaulted ? 42 : 0;" )]
    [DataRow( "ValueTaskHost.Take( async { 42; } );" )]
    [DataRow( "ValueTaskHost.Run( () => async { await Task.Yield(); return 42; } );" )]
    [DataRow( "ValueTaskHost.Either( () => async { await Task.Yield(); return 42; } ) == \"task\" ? 42 : 0;" )]
    [DataRow( "var r = 0; ValueTaskHost.ForEach( new[] { 40, 2 }, ( x, c ) => async { await Task.Yield(); Interlocked.Add( ref r, x ); } ).Wait(); r;" )]

    // A ';' on its own does nothing

    [DataRow( "async { ; }.Wait(); 42;" )]
    [DataRow( "async { ;; await Task.Delay( 1 ); ; 42; ; }.Result;" )]
    [DataRow( "{ ; } 42;" )]
    [DataRow( "; 42;" )]
    [DataRow( "var f = () => { ; ; return 42; }; f();" )]
    [DataRow( "int F() { ; return 42; } F();" )]
    [DataRow( "if ( true ) { ; } 42;" )]
    [DataRow( "enumerable { ; yield 42; }.First();" )]
    [DataRow( "var r = 0; switch ( 1 ) { case 1: ; r = 42; break; default: ; break; } r;" )]
    [DataRow( "try { ; } finally { ; } 42;" )]
    public void Script_ShouldWork_WithEveryCompiler_AndAsText( string script )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            var lambda = Expression.Lambda<Func<int>>( parsed );

            Assert.AreEqual( 42, HyperbeeCompiler.Compile( lambda )() );
            Assert.AreEqual( 42, lambda.Compile()() );
            Assert.AreEqual( 42, lambda.Compile( preferInterpretation: true )() );
        }
    }

    [TestMethod]
    [DataRow( "ValueTask<int> t = async { \"a\"; };" )]
    [DataRow( "ValueTask<int> t = Task.FromResult( 42 );" )] // as in C#
    [DataRow( "if ( true ) ; 42;" )]
    [DataRow( "enumerable { ; };" )]
    public void Mistake_ShouldBeRefused( string script ) => Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
}

public static class ValueTaskHost
{
    public static int Take( ValueTask<int> task ) => task.AsTask().Result;
    public static int Run( Func<ValueTask<int>> run ) => run().AsTask().Result;

    // One after the other: .NET's expression interpreter gives a method a copy of a 'ref' variable,
    // so Interlocked.Add isn't atomic there, and one of two adds at the same time can get lost

    public static async Task ForEach( int[] items, Func<int, CancellationToken, ValueTask> each )
    {
        foreach ( var item in items )
            await each( item, default );
    }

    public static string Either( Func<Task<int>> run ) => "task";
    public static string Either( Func<ValueTask<int>> run ) => "value";
}
