using System.Globalization;
using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;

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

    // What the parser takes, the compilers have to take on a stack of the same size

    [TestMethod]
    [DataRow( "if ( n == 9 ) { 1; } else ~5~;", 390 )]
    [DataRow( "if ( n == 0 ) { ~5; ~} ", 390 )]
    [DataRow( "n == 9 ? 1 : ~5~", 790 )]
    [DataRow( "( ~5~ )", 790 )]
    [DataRow( "{ var x = n; ~5; ~} ", 390 )]
    [DataRow( "try { ~5; ~} catch { 2; } ", 390 )]
    [DataRow( "do { ~5~; } while ( false ); 5", 390 )]
    [DataRow( "foreach ( var i in new[] { 1 } ) { ~5~; } 5", 150 )]
    [DataRow( "using ( var s = new System.IO.MemoryStream() ) { ~5~; } 5", 150 )]
    [DataRow( "Math.Abs( ~5~ )", 790 )]
    [DataRow( "new List<object> { ~5~ }.Count + 4", 790 )]
    [DataRow( "n switch { _ => ~5~ }", 790 )]
    [DataRow( "switch ( n ) { default: ~5~; break; } 5", 390 )]
    [DataRow( "new Func<int>( () => ~5~ )()", 90 )]
    [DataRow( "async { await Task.CompletedTask; ~5~; }.Result", 90 )]
    [DataRow( "enumerable { yield ~5~; }.First()", 90 )]
    public void Nesting_ShouldCompile( string form, int depth )
    {
        var script = Nest( "var n = 0; ", form, "; 5;", depth );
        var lambda = OnSmallStack( () => Expression.Lambda<Func<int>>( Xs.Parse( script ) ) );

        Assert.AreEqual( 5, OnSmallStack( () => HyperbeeCompiler.Compile( lambda )() ) );
        Assert.AreEqual( 5, OnSmallStack( () => lambda.Compile()() ) );
        Assert.AreEqual( 5, OnSmallStack( () => lambda.Compile( preferInterpretation: true )() ) );
        Assert.IsNotNull( OnSmallStack( () => lambda.Body.ToXS() ) );
    }

    [TestMethod]
    public void Nesting_ShouldKeepTheCulture_AndThePlaceOfAMistake()
    {
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo( "nl-NL" );
            var mistake = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( Nest( "", "if ( true ) { ~missing; ~} ", "", 100 ) ) );

            StringAssert.Contains( mistake.Message, "'missing' does not exist" );
            Assert.AreEqual( 5, Expression.Lambda<Func<int>>( Xs.Parse( Nest( "", "( ~(int) 5.4~ )", ";", 100 ) ) ).Compile()() );
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [TestMethod]
    [DataRow( 1 )]
    [DataRow( 5 )]
    [DataRow( 99 )]
    [DataRow( 100 )]
    [DataRow( 101 )]
    [DataRow( 250 )]
    [DataRow( 5000 )]
    public void LongText_ShouldCompile( int count )
    {
        // The parts run from left to right, and each becomes text before the next one runs

        var script = "var log = new TextLog(); var s = \"\"; var text = s" + string.Concat( Enumerable.Repeat( " + log.Next() + 1 + 'c' + s + null", count ) ) + "; text;";
        var expected = string.Concat( Enumerable.Range( 1, count ).Select( i => $"{i}1c" ) );

        var lambda = OnSmallStack( () => Expression.Lambda<Func<string>>( Xs.Parse( script ) ) );

        Assert.AreEqual( expected, OnSmallStack( () => HyperbeeCompiler.Compile( lambda )() ) );
        Assert.AreEqual( expected, OnSmallStack( () => lambda.Compile()() ) );
        Assert.AreEqual( expected, OnSmallStack( () => lambda.Compile( preferInterpretation: true )() ) );

        var again = OnSmallStack( () => Xs.Parse( lambda.Body.ToXS() ) );
        Assert.AreEqual( expected, OnSmallStack( () => Expression.Lambda<Func<string>>( again ).Compile()() ) );
    }

    [TestMethod]
    public void LongText_ShouldWait_ForItsParts()
    {
        var script = "async { var s = \"\"; var n = 0; s" + string.Concat( Enumerable.Repeat( " + await Task.FromResult( n++ % 10 )", 250 ) ) + "; }.Result;";
        var lambda = OnSmallStack( () => Expression.Lambda<Func<string>>( Xs.Parse( script ) ) );
        var expected = string.Concat( Enumerable.Range( 0, 250 ).Select( i => i % 10 ) );

        Assert.AreEqual( expected, OnSmallStack( () => HyperbeeCompiler.Compile( lambda )() ) );
        Assert.AreEqual( expected, OnSmallStack( () => lambda.Compile()() ) );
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

/// <summary>
/// Gives a value whose text shows when it was asked for.
/// </summary>
public class TextLog
{
    private int _made;
    private int _read;

    public Part Next()
    {
        // The one before has to be text by now
        return _made++ == _read ? new Part( this ) : throw new InvalidOperationException( "Not in order" );
    }

    public class Part( TextLog log )
    {
        public override string ToString() => (++log._read).ToString();
    }
}
