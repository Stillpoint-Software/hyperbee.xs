using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Lists where C# has nothing to compare with, or where the kind of code around them matters.
/// </summary>
[TestClass]
public class ListTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "var x = [40, 1]; x.Add( 1 ); x.Sum();" )]
    [DataRow( "var x = [40.5, 1]; (int) x.Sum() + 1;" )]
    [DataRow( "var x = [null, 40]; ( x[0] ?? 2 ) + x[1].Value;" )]
    [DataRow( "[40, 2].Sum();" )]
    [DataRow( "[1, 42][1];" )]
    [DataRow( "[1, 2, 3].Where( v => v > 1 ).Count() + 40;" )]
    [DataRow( "var s = 0; foreach ( var v in [40, 2] ) s += v; s;" )]
    [DataRow( "var s = 0; foreach ( var ( a, b ) in [( 40, 1 ), ( 0, 1 )] ) s += a + b; s;" )]
    [DataRow( "var x = [[40], [1, 1]]; x[0][0] + x[1].Count;" )]
    [DataRow( "var a = [40, 1]; var x = [.. a, 1]; x.Sum();" )]
    [DataRow( "int[] a = [1]; var x = new int[][] { a, [.. a, 40] }; x[0][0] + x[1].Sum();" )]
    [DataRow( "int[] a = [2]; var x = new List<int[]> { [.. a, 40] }; x[0].Sum();" )]
    [DataRow( "var x = new Dictionary<int, int> { [1] = 40, [2] = 2 }; x[1] + x[2];" )]
    [DataRow( "var x = [( id: 42, n: 1 ), ( id: 0, n: 1 )]; x[0].id;" )]
    [DataRow( "var x = [( id: 40, n: 2 )]; x.Select( r => r.id + r.n ).First();" )]
    [DataRow( "var a = [( id: 42, n: 1 )]; var x = [.. a]; x[0].id;" )]
    [DataRow( "var a = [( id: 42, n: 1 )]; ( int id, int n )[] x = [.. a]; x[0].id;" )]
    [DataRow( "var x = 0; if ( x == 0 ) { x = 2; } [1, 2].Count + 40;" )]
    [DataRow( "var x = 1;\n[40, 2].Sum();" )]
    [DataRow( "var x = true ? [42] : [1, 2]; x[0];" )]
    [DataRow( "int[] a = null; ( a ?? [42] )[0];" )]
    [DataRow( "async { var x = [await Task.FromResult( 40 ), 2]; x.Sum(); }.Result;" )]
    [DataRow( "async { int[] x = [await Task.FromResult( 40 ), 2]; x.Sum(); }.Result;" )]
    [DataRow( "async { int[] x = [1, .. await Task.FromResult( new[] { 40, 1 } )]; x.Sum(); }.Result;" )]
    [DataRow( "async { var a = [40]; await Task.Delay( 1 ); HashSet<int> x = [.. a, 2]; x.Sum(); }.Result;" )]
    [DataRow( "enumerable { var x = [40, 2]; yield x[0]; yield x[1]; }.Sum();" )]
    [DataRow( "enumerable { foreach ( var v in [40, 2] ) yield v; }.Sum();" )]
    [DataRow( "async { var x = [1, 41]; await Task.Delay( 1 ); x is [var a, var b] ? a + b : 0; }.Result;" )]
    [DataRow( "var x = [40, 0, 2]; x is [var a, .., var b] ? a + b : 0;" )]
    [DataRow( "var x = [40, 0, 2]; var r = 0; while ( x is [var a, ..] ) { r += a; x.RemoveAt( 0 ); } r;" )]
    [DataRow( "var x = [( id: 42, n: 1 )]; x is [var a] ? a.id : 0;" )]
    [DataRow( "var f = ( int[] v ) => v.Length; f( [1, 2] ) + 40;" )]
    [DataRow( "string.Join( \"\", [4, 2] ) == \"42\" ? 42 : 0;" )]
    [DataRow( "var d = new Dictionary<string, int[]> { [\"a\"] = [42] }; d[\"a\"][0];" )]
    [DataRow( "new List<int[]> { new[] { 1 }, [42] }[1][0];" )]
    [DataRow( "var b = true; int[] x = [1, .. b ? [40, 1] : []]; x.Sum();" )] // C# refuses the choice
    [DataRow( "var b = true; var x = [1, .. b ? [40, 1] : []]; x.Sum();" )]
    [DataRow( "var b = false; var x = [42, .. b ? [40, 1] : []]; x.Sum();" )]
    [DataRow( "var b = true; var x = [.. b ? [] : [1.5], 42]; (int) x.Sum();" )]
    [DataRow( "var n = 2; var x = [1, .. n switch { 1 => [], 2 => [41], _ => n > 5 ? [] : [7] }]; x.Sum();" )]
    [DataRow( "var b = true; var x = [.. b ? [( id: 42, n: 1 )] : []]; x[0].id;" )]
    [DataRow( "IList<int> x = new List<int> { 1, 40, 2 }; x is [1, .. var rest] ? rest.Sum() : 0;" )] // C# needs a Slice
    [DataRow( "var x = [40, 0, 2]; x is [var a, .. [_, var b]] ? a + b : 0;" )]
    [DataRow( "async { var x = [40, 2]; await Task.Delay( 1 ); x is [.. var rest] ? rest.Sum() : 0; }.Result;" )]
    public void List_ShouldWork_WithEveryCompiler_AndAsText( string script )
    {
        var tree = Xs.Parse( script );
        var again = Xs.Parse( tree.ToXS( WriterConfig ) );

        foreach ( var parsed in new[] { tree, again } )
        {
            var lambda = Lambda<Func<int>>( parsed );

            foreach ( var run in new[] { HyperbeeCompiler.Compile( lambda ), lambda.Compile(), lambda.Compile( preferInterpretation: true ) } )
                Assert.AreEqual( 42, run(), parsed.ToXS( WriterConfig ) );
        }
    }

    [TestMethod]
    public void List_ShouldBeAList_OfTheCommonType()
    {
        Assert.AreEqual( typeof( List<int> ), Xs.Parse( "[1, 2];" ).Type );
        Assert.AreEqual( typeof( List<double> ), Xs.Parse( "[1, 2.5];" ).Type );
        Assert.AreEqual( typeof( List<int?> ), Xs.Parse( "[1, null];" ).Type );
        Assert.AreEqual( typeof( List<char> ), Xs.Parse( "[.. \"abc\"];" ).Type );
    }

    [TestMethod]
    public void Script_ShouldGiveItsHostACollection()
    {
        Assert.AreEqual( 3, Xs.Compile<Func<IReadOnlyList<int>>>( "[1, 2];" )().Sum() );
        CollectionAssert.AreEqual( new[] { 1, 2 }, Xs.Compile<Func<int[]>>( "int[] x = [1, 2]; x;" )() );
        CollectionAssert.AreEqual( new[] { 1, 2 }, Xs.Compile<Func<int[]>>( "return (int[]) [1, 2];" )() );
    }

    // "^" marks the place that the error has to show, and is not part of the script

    // .NET's interpreter can't hold a span

    [TestMethod]
    [DataRow( "Span<int> x = [40, 0, 2]; x.Length + 39;" )]
    [DataRow( "ReadOnlySpan<int> x = [40, 0, 2]; x.ToArray().Sum();" )]
    [DataRow( "int[] a = [1, 1]; Span<int> x = [40, .. a]; x.ToArray().Sum();" )]
    [DataRow( "new ListHost().First( [42, 6] );" )]
    [DataRow( "new ListHost().Pick( [42, 6] ) == \"array\" ? 42 : 0;" )]
    [DataRow( "string.Format( \"{0}{1}\", [4, 2] ) == \"42\" ? 42 : 0;" )]
    [DataRow( "async { var x = await Task.WhenAll( [Task.FromResult( 40 ), Task.FromResult( 2 )] ); x.Sum(); }.Result;" )]
    [DataRow( "new ListHost().Take( [42, 6] ) == \"list\" ? 42 : 0;" )]
    [DataRow( "new ListHost().Keep( [42, 6] ) == \"read-only\" ? 42 : 0;" )]
    [DataRow( "string.Concat( [\"4\", \"2\"] ) == \"42\" ? 42 : 0;" )]
    [DataRow( "string.Join( ',', [\"4\", \"2\"] ) == \"4,2\" ? 42 : 0;" )]
    [DataRow( "Task.WhenAll( [Task.FromResult( 40 ), Task.FromResult( 2 )] ).Result.Sum();" )]
    public void List_ShouldBecomeASpan( string script )
    {
        Assert.AreEqual( 42, Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );
        Assert.AreEqual( 42, HyperbeeCompiler.Compile( Lambda<Func<int>>( Xs.Parse( script ) ) )() );
        Assert.AreEqual( 42, HyperbeeCompiler.Compile( Lambda<Func<int>>( Xs.Parse( Xs.Parse( script ).ToXS( WriterConfig ) ) ) )() );
    }

    [TestMethod]
    [DataRow( "Span<int> s = [1, 2]; s^[0];" )]
    [DataRow( "Span<int> s = [1, 2]; s^[^1];" )]
    [DataRow( "Span<int> s = [1, 2]; s^[0] = 5;" )]
    [DataRow( "var s = \"abc\".AsSpan(); s^[1];" )]
    public void Item_ShouldBeRefused_WhenItIsInASpan( string script ) =>
        AssertRefused( script, "Copy the items first, as in 'ToArray()'" );

    [TestMethod]
    [DataRow( "Span<int> s = [1, 2]; var f = () => ^s.Length;" )]
    [DataRow( "var s = \"abc\".AsSpan(); int F() => ^s.Length; F();" )]
    [DataRow( "var s = \"abc\".AsSpan(); if ( true ) { var f = ( int x ) => ^s.Length + x; }" )]
    [DataRow( "var s = \"abc\".AsSpan(); async { ^s.Length; };" )]
    [DataRow( "var s = \"abc\".AsSpan(); enumerable { yield ^s.Length; };" )]
    public void Span_ShouldBeRefused_WhenALambdaUsesIt( string script ) =>
        AssertRefused( script, "so a lambda, a function or an 'async' or 'enumerable' block can't use it" );

    [TestMethod]
    [DataRow( "var f = () => { var s = \"abc\".AsSpan(); s.Length; }; f();", 3 )]
    [DataRow( "int F( string t ) { var s = t.AsSpan(); if ( s.Length > 1 ) { return s.Length; } 0; } F( \"abc\" );", 3 )]
    [DataRow( "async { var s = \"abc\".AsSpan(); if ( true ) { s.Length; } else { 0; } }.Result;", 3 )]
    [DataRow( "var s = \"abc\".AsSpan(); var f = ( int s ) => s + 1; f( 2 );", 3 )]
    [DataRow( "var s = \"abc\".AsSpan(); s[1..].ToString() + s.Length;", "bc3" )]
    public void Span_ShouldWork_WhereItIsDeclared( string script, object expected ) =>
        Assert.AreEqual( expected, HyperbeeCompiler.Compile( Lambda<Func<object>>( Convert( Xs.Parse( script ), typeof( object ) ) ) )() );

    [TestMethod]
    [DataRow( "^var x = [];", "An empty list needs a type" )]
    [DataRow( "^[1, \"a\"];", "no common type" )]
    [DataRow( "^var x = [v => v];", "no common type" )]
    [DataRow( "[] ^== [];", "An empty list needs a type" )]
    [DataRow( "^int x = [];", "A list can't be an 'int'" )]
    [DataRow( "^int[] x = [1, \"a\"];", "can't hold a 'string'" )]
    [DataRow( "^int[] x = [\"a\"];", "can't be set to" )]
    [DataRow( "var x = [1, .. ^5];", "'..' takes the items of a collection, but this is an 'int'" )]
    [DataRow( "var x = [1, ^Console.WriteLine()];", "A value is needed here" )]
    [DataRow( "var x = [1^ 2];", "expected ',' or ']'" )]
    [DataRow( "var x = [1, ^throw new Exception()];", "A value is needed here" )]
    [DataRow( "^(int) [];", "A list can't be an 'int'" )]
    [DataRow( "var x = 5; x is ^[1];", "A list pattern needs a value with a 'Length' or a 'Count'" )]
    [DataRow( "object x = [1]; x is ^[1];", "A list pattern needs a value with a 'Length' or a 'Count'" )]
    [DataRow( "var b = true; ^byte x = b ? 1 : 2;", "can't be set to" )]
    [DataRow( "var x = [1]; x is [.., ^..];", "can have one '..'" )]
    [DataRow( "var x = [1]; x is [.. var y^ 1];", "expected ',' or ']'" )]
    [DataRow( "var x = [1, .. ^null];", "'..' takes the items of a collection" )]
    [DataRow( "var x = [1]; x switch { [.. var y] => 1, ^[1] => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "var x = [1]; x switch { [_, ..] => 1, ^[1, 2] => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "var x = [1]; x switch { [1, ..] => 1, ^[1, 2] => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "var x = new[] { 1 }; x switch { [] => 1, [_, ..] => 2, null => 3, ^_ => 4 };", "This case never runs" )]
    [DataRow( "var x = new[] { 1 }; x switch { { Length: > 1 } => 1, ^[_, _] => 2, _ => 3 };", "This case never runs" )]
    public void Mistake_ShouldSayWhatIsWrong( string marked, string message ) => AssertRefused( marked, message );

    private static void AssertRefused( string marked, string message )
    {
        var offset = marked.IndexOf( '^' );
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( marked.Remove( offset, 1 ) ) );

        StringAssert.Contains( error.Message, message );
        Assert.AreEqual( offset, error.Offset, $"The place in: {marked}   {error.Message}" );
    }

    // The end and the start of a list can be one item, so these can all run

    [TestMethod]
    [DataRow( "var x = [1]; x switch { [1, ..] => 1, [.., 1] => 2, _ => 3 };" )]
    [DataRow( "var x = [1]; x switch { [1, .. [2]] => 1, [1, ..] => 2, [.. [2]] => 3, [2] => 4, _ => 5 };" )]
    [DataRow( "var x = [1]; x switch { [.., 1] => 1, [1] => 2, _ => 3 };" )]
    [DataRow( "var x = [1]; x switch { [_] => 1, [_, _] => 2, [] => 3, _ => 4 };" )]
    public void Case_ShouldBeAccepted_WhenItCanRun( string script ) => Assert.AreEqual( typeof( int ), Xs.Parse( script ).Type );

    [TestMethod]
    public void Warning_ShouldSayWhenANameIsIgnored()
    {
        var warnings = new List<XsWarning>();
        Xs.Parse( "( int x, int y )[] a = [( y: 1, x: 2 )]; a;", null, new XsCompileOptions { Warnings = warnings } );
        StringAssert.Contains( warnings.Single().Message, "'y' is ignored" );
    }
}
