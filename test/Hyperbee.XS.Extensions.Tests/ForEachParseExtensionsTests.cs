using System.Collections;
using System.Collections.Immutable;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class ForEachParseExtensionTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    public void Compile_ShouldSucceed_WithExtensions()
    {
        var expression = Xs.Parse(
            """
            var array = new int[] { 1,2,3 };
            var x = 0;
            foreach ( var item in array )
            {
                x = x + item;
            }
            x;
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var compiled = lambda.Compile();
        var result = compiled();

        Assert.AreEqual( 6, result );
    }

    [TestMethod]
    [DataRow( "new List<int>() { 1, 2, 3 }" )]
    [DataRow( "new HashSet<int>() { 1, 2, 3 }" )]
    [DataRow( "ForEachSource.Lazy()" )]
    [DataRow( "ForEachSource.Interface()" )]
    [DataRow( "ForEachSource.Struct()" )]
    [DataRow( "enumerable { yield 1; yield 2; yield 3; }" )]
    public void Compile_ShouldSumItems_ForEveryKindOfCollection( string collection )
    {
        Assert.AreEqual( 6, Run<int>( $"var x = 0; var items = {collection}; foreach ( var item in items ) {{ x += item; }} x;" ) );
    }

    [TestMethod]
    public void Compile_ShouldGiveItemsTheirOwnType()
    {
        Assert.AreEqual( 7, Run<int>( "var x = 0; foreach ( var item in new List<string>() { \"four\", \"two\" } ) { x += item.Length; } x;" ) );
        Assert.AreEqual( 42, Run<int>( "var x = 0; foreach ( var item in ForEachSource.Map() ) { x += item.Value + item.Key.Length; } x;" ) );
        Assert.AreEqual( 'c', Run<char>( "var x = 'z'; foreach ( var item in \"abc\" ) { x = item; } x;" ) );
    }

    [TestMethod]
    [DataRow( "ForEachSource.Untyped()" )]
    [DataRow( "ForEachSource.Ambiguous()" )]
    public void Compile_ShouldGiveObjects_WhenTheItemTypeIsNotClear( string collection )
    {
        Assert.AreEqual( 6, Run<int>( $"var x = 0; foreach ( var item in {collection} ) {{ x += item as int; }} x;" ) );
    }

    [TestMethod]
    public void Compile_ShouldBreakAndContinue_OverAList()
    {
        Assert.AreEqual( 4, Run<int>( "var x = 0; foreach ( var item in new List<int>() { 1, 2, 3, 4 } ) { if ( item == 2 ) { continue; } if ( item == 4 ) { break; } x += item; } x;" ) );
    }

    [TestMethod]
    public void Parse_ShouldSayWhatIsWrong_WhenItIsNotACollection()
    {
        var ex = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( "foreach ( var item in 42 ) { item; }" ) );

        StringAssert.Contains( ex.Message, "System.Int32 is not a collection" );
        Assert.IsInstanceOfType<InvalidOperationException>( ex.InnerException );
    }

    private static T Run<T>( string script ) => Lambda<Func<T>>( Xs.Parse( script ) ).Compile()();
}

public static class ForEachSource
{
    public static IEnumerable<int> Lazy()
    {
        yield return 1;
        yield return 2;
        yield return 3;
    }

    public static IReadOnlyList<int> Interface() => [1, 2, 3];
    public static ImmutableArray<int> Struct() => [1, 2, 3];
    public static Dictionary<string, int> Map() => new() { ["a"] = 40, ["b"] = 0 };
    public static ArrayList Untyped() => [1, 2, 3];
    public static Both Ambiguous() => new();

    public class Both : IEnumerable<int>, IEnumerable<string>
    {
        IEnumerator<int> IEnumerable<int>.GetEnumerator() => Lazy().GetEnumerator();
        IEnumerator<string> IEnumerable<string>.GetEnumerator() => throw new NotSupportedException();
        IEnumerator IEnumerable.GetEnumerator() => Lazy().GetEnumerator();
    }
}
