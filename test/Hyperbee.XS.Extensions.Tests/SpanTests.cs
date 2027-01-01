using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

// What CSharpSpanCases can't compare with C#: errors, and spans in async and enumerable blocks

[TestClass]
public class SpanTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] );

    private const string Ints = "var s = new[] { 1, 2 }.AsSpan(); ";
    private const string Chars = "var s = \"abc\".AsSpan(); ";

    // "^" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    [DataRow( "async ^{ Span<int> s = [1, 2]; await Task.Delay( 1 ); s.Length; };", "'s' is a 'Span<int>', so it can't be kept across an 'await'. Copy its items" )]
    [DataRow( "async ^{ await Task.Delay( 1 ); var s = \"abc\".AsSpan(); if ( s.Length > 1 ) { await Task.Delay( 1 ); } s[0]; };", "'s' is a 'ReadOnlySpan<char>', so it can't be kept across an 'await'" )]
    [DataRow( "async ^{ Span<int> s = [1, 2]; for ( var i = 0; i < 2; i++ ) { var x = s[i]; await Task.Delay( x ); } 5; };", "'s' is a 'Span<int>'" )]
    [DataRow( "async ^{ Span<int> s = [1, 2]; s[0] = await Task.FromResult( 1 ); };", "'s' is a 'Span<int>'" )]
    [DataRow( "async ^{ foreach ( var x in new[] { 1 }.AsSpan() ) { await Task.Delay( x ); } };", "A 'foreach' over a 'Span<int>' can't hold an 'await'. Copy the items first" )]
    [DataRow( "enumerable ^{ Span<int> s = [1, 2]; yield 1; yield s.Length; };", "'s' is a 'Span<int>', so it can't be kept across a 'yield'" )]
    [DataRow( "enumerable ^{ foreach ( var x in new[] { 1 }.AsSpan() ) { yield x; } };", "A 'foreach' over a 'Span<int>' can't hold a 'yield'" )]
    [DataRow( "var f = () => { var t = async ^{ Span<int> s = [1, 2]; await Task.Delay( 1 ); s.Length; }; t; };", "'s' is a 'Span<int>'" )]
    [DataRow( "async { var t = async ^{ Span<int> s = [1, 2]; await Task.Delay( 1 ); s.Length; }; await t; };", "'s' is a 'Span<int>'" )]
    [DataRow( "enumerable ^{ Span<int> s = [1, 2]; yield s[0]; yield s[1]; };", "'s' is a 'Span<int>', so it can't be kept across a 'yield'" )]
    [DataRow( "enumerable ^{ Span<int> s = [1, 2]; for ( var i = 0; i < 2; i++ ) { yield s[i]; } };", "'s' is a 'Span<int>', so it can't be kept across a 'yield'" )]
    [DataRow( "async ^{ Span<int> s = [1, 2]; await Task.FromResult( s[0] ); s.Length; };", "'s' is a 'Span<int>', so it can't be kept across an 'await'" )]
    [DataRow( "async ^{ Span<int> s = [1, 2]; await Task.FromResult( s[0] ) + s[1]; };", "'s' is a 'Span<int>', so it can't be kept across an 'await'" )]
    [DataRow( "async ^{ Span<int> s = [1, 2]; s[await Task.FromResult( s[0] )]; };", "'s' is a 'Span<int>', so it can't be kept across an 'await'" )]
    public void Span_ShouldBeRefused_WhenABlockHasToKeepIt( string marked, string message ) => AssertRefused( marked, message );

    [TestMethod]
    [DataRow( "async { Span<int> s = [1, 2]; var t = 0; foreach ( var x in s ) { t += x; } await Task.Delay( 1 ); t; }.Result;", 3 )]
    [DataRow( "async { await Task.Delay( 1 ); { Span<int> s = [1, 2]; s[1]; } }.Result;", 2 )]
    [DataRow( "async { \"abc\".AsSpan().Slice( await Task.FromResult( 1 ) ).Length; }.Result;", 2 )]
    [DataRow( "async { var n = 0; foreach ( var x in new[] { 1, 2 } ) { var s = \"abc\".AsSpan(); n += s[x]; await Task.Delay( 1 ); } n; }.Result;", 'b' + 'c' )]
    [DataRow( "enumerable { yield 1; { Span<int> s = [1, 2]; var x = s[1]; yield x; } yield 3; }.Sum();", 6 )]
    [DataRow( "async { var t = async { Span<int> s = [1, 2]; s[1]; }; await t; }.Result;", 2 )]
    [DataRow( "Span<int> s = [1, 2]; await Task.Delay( 1 ); s[1];", 2 )]
    [DataRow( "enumerable { Span<int> s = [1, 2]; yield s[0]; }.Sum();", 1 )]
    [DataRow( "enumerable { Span<int> s = [1, 2]; yield s.Length; }.Sum();", 2 )]
    [DataRow( "enumerable { Span<int> s = [1, 2]; yield s[0] + s[^1]; }.Sum();", 3 )]
    [DataRow( "enumerable { for ( var i = 1; i < 4; i++ ) { Span<int> s = [i, 2]; yield s[0]; } }.Sum();", 6 )]
    [DataRow( "enumerable { ReadOnlySpan<char> s = \"abc\"; yield (int) s[1]; yield 1; }.Sum();", 'b' + 1 )]
    [DataRow( "async { Span<int> s = [1, 2]; await Task.FromResult( s[0] ); }.Result;", 1 )]
    [DataRow( "async { Span<int> s = [1, 2]; var x = await Task.FromResult( s[1] ); x + 1; }.Result;", 3 )]
    [DataRow( "async { Span<int> s = [1, 2]; await Task.FromResult( s[0] ) + 1; }.Result;", 2 )]
    [DataRow( "async { Span<int> s = [1, 2]; s[0] + await Task.FromResult( 1 ); }.Result;", 2 )]
    [DataRow( "async { var n = 0; for ( var i = 1; i < 4; i++ ) { Span<int> s = [i, 2]; n += await Task.FromResult( s[0] ); } n; }.Result;", 6 )]
    [DataRow( "Span<int> s = [1, 2]; await Task.FromResult( s[1] );", 2 )]
    public void Span_ShouldWork_WhenNoBlockHasToKeepIt( string script, int expected )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            Assert.AreEqual( expected, HyperbeeCompiler.Compile( Lambda<Func<int>>( parsed ) )() );
            Assert.AreEqual( expected, Lambda<Func<int>>( parsed ).Compile()() );
        }
    }

    [TestMethod]
    [DataRow( Chars + "^s[0] = 'x';", "Only a variable, an element of an array, or a property or field that can be written" )]
    [DataRow( Chars + "^s[^1] = 'x';", "Only a variable" )]
    [DataRow( Chars + "s[0]^++;", "Only a variable" )]
    [DataRow( Chars + "void F( ref char c ) { } F( ref s[0]^ );", "'ref' can't take this element, because it can't be written." )]
    [DataRow( Chars + "s[^0L];", "The indexer of 'ReadOnlySpan<char>' can't be used with 'long'" )]
    [DataRow( Chars + "s[^\"a\"];", "The indexer of 'ReadOnlySpan<char>' can't be used with 'string'" )]
    [DataRow( "new RefItems()^[0];", "The items of a 'RefItems' can't be used one by one" )]
    public void Item_ShouldBeRefused_WhenItCannotBeUsed( string marked, string message ) => AssertRefused( marked, message );

    // .NET calls a span an object, but it can't be one

    [TestMethod]
    [DataRow( Ints + "object o = s;", "A variable of type 'object' can't be set to a value of type 'Span<int>'." )]
    [DataRow( Ints + "(object) s;", "can't be converted to 'object'" )]
    [DataRow( Ints + "s as object;", "can't be converted to 'object'" )]
    [DataRow( Ints + "s as? int;", "can't be converted to 'int?'" )]
    [DataRow( Ints + "s is object;", "A value of type 'Span<int>' can't be an 'object'." )]
    [DataRow( Ints + "s is int[];", "A value of type 'Span<int>' can't be an 'int[]'." )]
    [DataRow( Ints + "\"x\" + s;", "Text can't hold a 'Span<int>'." )]
    [DataRow( Ints + "var t = \"x\"; t += s;", "Text can't hold a 'Span<int>'." )]
    [DataRow( Ints + "$\"x{s}\";", "Text can't hold a 'Span<int>'." )]
    [DataRow( Ints + "`x{s}`;", "Text can't hold a 'Span<int>'." )]
    [DataRow( Ints + "new[] { s };", "An array can't hold a 'Span<int>'." )]
    [DataRow( "new Span<int>[2];", "An array can't hold a 'Span<int>'." )]
    [DataRow( "Span<int>[] a = null;", "An array can't hold a 'Span<int>'." )]
    [DataRow( Ints + "[s];", "A list can't hold a 'Span<int>'." )]
    [DataRow( Ints + "s.GetType();", "The method 'GetType' of 'Span<int>' can't be called" )]
    [DataRow( Ints + "string.Format( \"{0}\", s );", "The method 'Format' of 'string' can't be called" )]
    [DataRow( "async { \"abc\".AsSpan(); };", "A task can't hold a 'ReadOnlySpan<char>'." )]
    [DataRow( "async { return \"abc\".AsSpan(); };", "A task can't hold a 'ReadOnlySpan<char>'." )]
    [DataRow( "enumerable { yield \"abc\".AsSpan(); };", "An enumerable can't hold a 'ReadOnlySpan<char>'." )]
    [DataRow( "Span<int> s = \"abc\";", "A variable of type 'Span<int>' can't be set to a value of type 'string'." )]
    [DataRow( "Span<char> s = \"abc\";", "A variable of type 'Span<char>' can't be set to a value of type 'string'." )]
    [DataRow( "Span<int> s = new long[1];", "A variable of type 'Span<int>' can't be set to a value of type 'long[]'." )]
    [DataRow( Chars + "Span<char> t = s;", "A variable of type 'Span<char>' can't be set to a value of type 'ReadOnlySpan<char>'." )]
    [DataRow( Ints + "foreach ( string x in s ) { }", "A value of type 'int' can't be converted to 'string'." )]
    [DataRow( "foreach ( var x in 5 ) { }", "is not a collection" )]
    public void Span_ShouldBeRefused_WhereItCannotGo( string script, string message ) =>
        StringAssert.Contains( Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) ).Message, message );

    // C# compares where two spans are, and not what they hold, so XS has no "==" for a span and text

    [TestMethod]
    [DataRow( Chars + "`x{s}`;", "xabc" )]
    [DataRow( Chars + "\"x\" + s;", "xabc" )]
    [DataRow( Chars + "s + \"x\";", "abcx" )]
    [DataRow( Chars + "var t = \"x\"; t += s; t;", "xabc" )]
    [DataRow( "var s = new[] { 'a', 'b' }.AsSpan(); s[0] = 'c'; \"x\" + s;", "xcb" )]
    public void Characters_ShouldBecomeText( string script, string expected )
    {
        Assert.AreEqual( expected, HyperbeeCompiler.Compile( Lambda<Func<string>>( Xs.Parse( script ) ) )() );
        Assert.AreEqual( expected, Lambda<Func<string>>( Xs.Parse( script ) ).Compile()() );
    }

    [TestMethod]
    public void Item_ShouldBeReadAndWritten_ByThePublicTypes()
    {
        var span = Variable( typeof( Span<int> ), "span" );
        var item = SpanItems.Item( span, Constant( 1 ) );
        var array = Parameter( typeof( int[] ), "array" );

        var body = Block( [span], Assign( span, Call( typeof( MemoryExtensions ), "AsSpan", [typeof( int )], array ) ), Assign( item, Add( item, Constant( 5 ) ) ), item );
        Assert.AreEqual( 7, Lambda<Func<int[], int>>( body, array ).Compile()( [1, 2] ) );

        Assert.AreEqual( typeof( char ), SpanItems.TypeOf( typeof( ReadOnlySpan<char> ) ) );
        Assert.IsNull( SpanItems.TypeOf( typeof( char[] ) ) );
    }

    private static void AssertRefused( string marked, string message )
    {
        var offset = marked.IndexOf( '^' );

        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( marked.Remove( offset, 1 ) ) );

        StringAssert.Contains( error.Message, message );
        Assert.AreEqual( offset, error.Offset, $"The place in: {marked}   {error.Message}" );
    }
}

public class RefItems
{
    private readonly int[] _items = [1, 2];

    public ref int this[int index] => ref _items[index];
}
