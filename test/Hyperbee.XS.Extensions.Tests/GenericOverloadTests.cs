using System.Collections;
using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A call takes the method whose parameters fit its arguments best, also when that one is generic, as C# does.
/// </summary>
[TestClass]
public class GenericOverloadTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "string.Concat( new List<int> { 1, 2 } );", "12" )]
    [DataRow( "string.Concat( new[] { 1, 2 } );", "12" )]
    [DataRow( "string.Concat( new List<string> { \"a\", \"b\" } );", "ab" )]
    [DataRow( "string.Concat( new[] { \"a\", \"b\" } );", "ab" )]
    [DataRow( "string.Concat( 1, 2 );", "12" )]
    [DataRow( "string.Concat( 1 );", "1" )]
    [DataRow( "string.Join( \",\", new List<int> { 1, 2 } );", "1,2" )]
    [DataRow( "string.Join( \",\", new[] { 1, 2 } );", "1,2" )]
    [DataRow( "string.Join( \",\", 1, 2 );", "1,2" )]
    [DataRow( "string.Join( \",\", \"a\", \"b\" );", "a,b" )]
    [DataRow( "string.Join( \",\", new object[] { 1, \"b\" } );", "1,b" )]
    [DataRow( "string.Join( \",\", Task.WhenAll( Task.FromResult( 1 ), Task.FromResult( 2 ) ).Result );", "1,2" )]
    [DataRow( "string.Join( \",\", Task.WhenAll( async { 1; }, async { 2; } ).Result );", "1,2" )]
    [DataRow( "string.Join( \",\", async { await Task.WhenAll( Task.FromResult( 1 ), Task.FromResult( 2 ) ); }.Result );", "1,2" )]
    [DataRow( "Task.WhenAll( Task.CompletedTask, Task.FromResult( 2 ) ).Wait(); \"done\";", "done" )]
    [DataRow( "new[] { 1, 2 }.AsQueryable().Count().ToString();", "2" )]
    [DataRow( "new List<int> { 1, 2 }.AsQueryable().Where( x => x > 1 ).First().ToString();", "2" )]
    [DataRow( "Array.IndexOf( new[] { 1, 2 }, 2 ).ToString();", "1" )]
    [DataRow( "Array.IndexOf( new object[] { 1, \"b\" }, \"b\" ).ToString();", "1" )]
    [DataRow( "Array.BinarySearch( new[] { 1, 2 }, 2 ).ToString();", "1" )]
    [DataRow( "var a = new[] { 2, 1, 3 }; Array.Sort( a ); string.Join( \",\", a );", "1,2,3" )]
    [DataRow( "var a = new[] { 2, 1, 3 }; Array.Reverse( a ); string.Join( \",\", a );", "3,1,2" )]
    [DataRow( "var x = 1; System.Threading.Interlocked.Exchange( ref x, 2 ); x.ToString();", "2" )]
    [DataRow( "new ArrayList { 1, 2 }.Cast<int>().Count().ToString();", "2" )]
    public void NetMethod_ShouldFitItsArguments( string script, string expected ) => AssertResult( script, expected );

    [TestMethod]
    [DataRow( "Overloads.Items( new List<int> { 1 } );", "typed Int32" )]
    [DataRow( "Overloads.Items( new[] { 1 } );", "typed Int32" )]
    [DataRow( "Overloads.Items( new ArrayList { 1 } );", "plain" )]
    [DataRow( "Overloads.Items<int>( [1] );", "typed Int32" )]
    [DataRow( "Overloads.One( 5 );", "typed Int32" )]
    [DataRow( "Overloads.One( 5L );", "long" )]
    [DataRow( "Overloads.One( \"a\" );", "typed String" )]
    [DataRow( "object o = 5; Overloads.One( o );", "object" )]
    [DataRow( "Overloads.Two( 1, 2 );", "plain" )]
    [DataRow( "Overloads.Many( 1, 2 );", "typed Int32" )]
    [DataRow( "Overloads.Many( 1, \"b\" );", "plain" )]
    [DataRow( "Overloads.Many( new object[] { 1 } );", "plain" )]
    [DataRow( "Overloads.Tasks( Task.FromResult( 1 ), Task.FromResult( 2 ) );", "typed Int32" )]
    [DataRow( "Overloads.Tasks( Task.FromResult( 1 ), Task.CompletedTask );", "plain" )]
    [DataRow( "Overloads.Tasks( Task.FromResult( 1 ), Task.FromResult( \"b\" ) );", "plain" )]
    public void HostMethod_ShouldFitItsArguments( string script, string expected ) => AssertResult( script, expected );

    // The values that "params" gathers say what T is

    [TestMethod]
    [DataRow( "Overloads.Names( 1 );", "Int32[1]" )]
    [DataRow( "Overloads.Names( 1, 2, 3 );", "Int32[3]" )]
    [DataRow( "Overloads.Names( \"a\", \"b\" );", "String[2]" )]
    [DataRow( "Overloads.Names( new[] { 1, 2 } );", "Int32[2]" )]
    [DataRow( "Overloads.Names( new[] { 1 }, new[] { 2 } );", "Int32[][2]" )]
    [DataRow( "Overloads.Names<long>( 1, 2 );", "Int64[2]" )]
    [DataRow( "Overloads.Names( \"a\", null );", "String[2]" )]
    [DataRow( "Overloads.Names( new List<int>(), new List<int>() );", "List`1[2]" )]
    [DataRow( "Overloads.Results( Task.FromResult( 1 ), Task.FromResult( 2 ) );", "Int32[2]" )]
    [DataRow( "Overloads.After( 'x', 1, 2 );", "Char Int32[2]" )]
    [DataRow( "Overloads.After( 1, 2, 3 );", "Int32 Int32[2]" )]
    public void Params_ShouldSayWhatTIs( string script, string expected ) => AssertResult( script, expected );

    [TestMethod]
    [DataRow( "Overloads.Names();" )]
    [DataRow( "Overloads.Names( 1, \"b\" );" )]
    [DataRow( "Overloads.Results( Task.FromResult( 1 ), Task.FromResult( \"b\" ) );" )]
    public void Params_ShouldBeRefused_WhenTheyDoNotSayWhatTIs( string script ) =>
        StringAssert.Contains( Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) ).Message, "can't be called with" );

    private static void AssertResult( string script, string expected )
    {
        var parser = new XsParser( new XsConfig( TypeResolver.Create( typeof( Overloads ).Assembly, typeof( ArrayList ).Assembly, typeof( Queryable ).Assembly ) ) { Extensions = [.. XsExtensions.Extensions()] } );
        var tree = parser.Parse( script );

        foreach ( var parsed in new[] { tree, parser.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            var lambda = Expression.Lambda<Func<string>>( parsed );

            Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )() );
            Assert.AreEqual( expected, lambda.Compile()() );
            Assert.AreEqual( expected, lambda.Compile( preferInterpretation: true )() );
        }
    }
}

public static class Overloads
{
    public static string Items( IEnumerable items ) => "plain";
    public static string Items<T>( IEnumerable<T> items ) => "typed " + typeof( T ).Name;

    public static string One( object value ) => "object";
    public static string One( long value ) => "long";
    public static string One<T>( T value ) => "typed " + typeof( T ).Name;

    public static string Two( int a, int b ) => "plain";
    public static string Two<T>( T a, T b ) => "typed " + typeof( T ).Name;

    public static string Many( params object[] values ) => "plain";
    public static string Many<T>( params T[] values ) => "typed " + typeof( T ).Name;

    public static string Tasks( params Task[] tasks ) => "plain";
    public static string Tasks<T>( params Task<T>[] tasks ) => "typed " + typeof( T ).Name;

    public static string Names<T>( params T[] values ) => $"{typeof( T ).Name}[{values.Length}]";
    public static string Results<T>( params Task<T>[] tasks ) => $"{typeof( T ).Name}[{tasks.Length}]";
    public static string After<TFirst, T>( TFirst first, params T[] values ) => $"{typeof( TFirst ).Name} {typeof( T ).Name}[{values.Length}]";
}
