using System.Linq.Expressions;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A script that nests too deeply is refused. Without that, the stack overflows, which ends the process of the host.
/// </summary>
[TestClass]
public class NestingTests
{
    private const int StackSize = 1 << 20; // the main thread on Windows has 1 MB

    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    // "~" stands between what is repeated before and after the middle

    public static IEnumerable<object[]> Forms =>
    [
        ["", "( ~1~ )", ";"],
        ["", "{ ~1; ~} ", ""],
        ["", "if ( true ) { ~1; ~} ", ""],
        ["", "while ( true ) { ~break; ~} ", ""],
        ["", "try { ~1; ~} catch { 2; } ", ""],
        ["", "Math.Abs( ~1~ )", ";"],
        ["var a = new int[] { 0 }; ", "a[ ~0~ ]", ";"],
        ["var x = ", "[ ~1~ ]", "; 5;"],
        ["var x = ", "( 1, ~2~ )", "; 5;"],
        ["var x = ", "new { a = ~1~ }", "; 5;"],
        ["var f = ", "() => ~1~", "; 5;"],
        ["", "1 switch { _ => ~1~ }", ";"],
        ["", "async { ~1; ~}", ";"],
        ["1 is ", "( ~1~ )", ";"],
        ["1 is ", "not ~1~", ";"],
        ["1 is ", "not ( ~1~ )", ";"],
        ["var x = default( ", "List<~int~>", " ); 5;"],
        ["var x = default( ", "( int, ~int~ )", " ); 5;"],
        ["List<", "( int a, ~int b~ )", "> x = null; 5;"]
    ];

    private static string Nest( string start, string form, string end, int depth )
    {
        var parts = form.Split( '~' );
        return start + string.Concat( Enumerable.Repeat( parts[0], depth ) ) + parts[1] + string.Concat( Enumerable.Repeat( parts[2], depth ) ) + end;
    }

    private static T OnSmallStack<T>( Func<T> read )
    {
        T result = default;
        Exception exception = null;

        var thread = new Thread( () =>
        {
            try
            {
                result = read();
            }
            catch ( Exception e )
            {
                exception = e;
            }
        }, StackSize );

        thread.Start();
        thread.Join();

        return exception == null ? result : throw exception;
    }

    [TestMethod]
    [DynamicData( nameof( Forms ) )]
    public void Nesting_ShouldBeRefused_WhenTooDeep( string start, string form, string end )
    {
        foreach ( var depth in new[] { 100, 300, 600, 1000, 2000, 4000, 7000, 10_000 } )
        {
            try
            {
                OnSmallStack( () => Xs.Parse( Nest( start, form, end, depth ) ) );
                Assert.IsLessThan( 10_000, depth );
            }
            catch ( SyntaxException exception )
            {
                StringAssert.Contains( exception.Message, "nested too deeply" );
            }
        }
    }

    [TestMethod]
    [DynamicData( nameof( Forms ) )]
    public void Nesting_ShouldBeRefused_WhenNotClosed( string start, string form, string end )
    {
        var script = start + string.Concat( Enumerable.Repeat( form.Split( '~' )[0], 10_000 ) );

        Assert.ThrowsExactly<SyntaxException>( () => OnSmallStack( () => Xs.Parse( script ) ) );
    }

    [TestMethod]
    [DynamicData( nameof( Forms ) )]
    public void Nesting_ShouldWork_WhenTheStackHasRoom( string start, string form, string end )
    {
        var parsed = OnSmallStack( () => Xs.Parse( Nest( start, form, end, 20 ) ) );

        Assert.IsInstanceOfType<Expression>( parsed );
    }

    [TestMethod]
    [DataRow( "1", " + " )]
    [DataRow( "x", " + " )]
    [DataRow( "true", " && " )]
    [DataRow( "x == 1", " || " )]
    public void LongChain_ShouldParse( string term, string @operator )
    {
        var script = $"var x = 1; {string.Join( @operator, Enumerable.Repeat( term, 5000 ) )};";

        Assert.IsInstanceOfType<Expression>( OnSmallStack( () => Xs.Parse( script ) ) );
    }

    [TestMethod]
    public void Parser_ShouldWork_AfterRefusingANestedScript()
    {
        Assert.ThrowsExactly<SyntaxException>( () => OnSmallStack( () => Xs.Parse( new string( '(', 10_000 ) ) ) );

        var lambda = Expression.Lambda<Func<int>>( Xs.Parse( "var x = ( 1 + 2 ) * 3; x;" ) );

        Assert.AreEqual( 9, lambda.Compile()() );
    }
}
