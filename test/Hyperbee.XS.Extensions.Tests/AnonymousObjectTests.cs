using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Anonymous objects where C# has nothing to compare with, or where the kind of code around them matters.
/// </summary>
[TestClass]
public class AnonymousObjectTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "async { var o = new { A = 40 }; await Task.Delay( 1 ); var p = new { o.A, B = await Task.FromResult( 2 ) }; await Task.Delay( 1 ); p.A + p.B; }.Result;" )]
    [DataRow( "async { var l = [ 1, 2 ]; var s = 0; foreach ( var p in l.Select( x => new { x } ) ) { await Task.Delay( 1 ); s += p.x; } s + 39; }.Result;" )]
    [DataRow( "var s = 0; foreach ( var p in enumerable { yield new { A = 40 }; yield new { A = 2 }; } ) s += p.A; s;" )]
    [DataRow( "var l = [ new { A = 40 }, new { A = 2 } ]; l.Sum( x => x.A );" )]
    [DataRow( "var l = [ new { A = 40 } ]; l.Add( new { A = 2 } ); l[0].A + l[1].A;" )]
    [DataRow( "var f = ( int x ) => new { A = x }; f( 42 ).A;" )]
    [DataRow( "var o = new { L = [ 1, 41 ] }; o.L.Sum();" )]
    [DataRow( "int F() => 42; var o = new { F }; o.F.Invoke();" )]
    [DataRow( "var o = ( x: new { A = 42 }, y: 1 ); o.x.A;" )]
    [DataRow( "var o = new { A = 1 }; if ( o is { A: var n } ) n + 41;" )]
    [DataRow( "var o = new\n{\n  // comment\n  A = 42,\n};\no.A;" )]
    [DataRow( "var x = 42; new { x }.x;" )]
    [DataRow( "object Make() => new { A = 1 }; Make().Equals( new { A = 1 } ) ? 42 : 0;" )]
    [DataRow( "var o = new { A = 1, B = 2, C = 3, D = 4, E = 5, F = 6, G = 7, H = 8, I = 6 }; o.A + o.B + o.C + o.D + o.E + o.F + o.G + o.H + o.I;" )]
    [DataRow( "try { throw new Exception( new { A = 42 }.ToString() ); } catch ( Exception e ) { e.Message == \"{ A = 42 }\" ? 42 : 0; }" )]
    [DataRow( "var o = new { N = null as string }; o.N == null ? 42 : 0;" )]
    [DataRow( "var o = new { A = 1 }; o = null; o == null ? 42 : 0;" )]
    [DataRow( "var o = new { A = new { B = \"x\", C = new List<int>() }, D = ( 1, 2 ) }; o = null; o == null ? 42 : 0;" )]
    [DataRow( "var l = new[] { new { A = 1 } }.ToList(); l = null; l == null ? 42 : 0;" )]
    [DataRow( "var d = new[] { new { A = 1 } }.ToDictionary( x => x ); d = null; d == null ? 42 : 0;" )]
    [DataRow( "var s = new[] { new { A = 1 } }.ToHashSet(); s = null; s == null ? 42 : 0;" )]
    [DataRow( "var ( d, n ) = ( new[] { new { A = 40 } }.ToDictionary( x => x.A ), 2 ); d[40].A + n;" )]
    [DataRow( "var ( p, n ) = ( new[] { new { A = 40 } }.ToDictionary( x => x.A ).First(), 2 ); p.Value.A + n;" )]
    public void Object_ShouldWork_WithEveryCompiler_AndAsText( string script )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        foreach ( var parsed in new[] { tree, Xs.Parse( text ) } )
        {
            var lambda = Lambda<Func<int>>( parsed );

            foreach ( var run in new[] { HyperbeeCompiler.Compile( lambda ), lambda.Compile(), lambda.Compile( preferInterpretation: true ) } )
                Assert.AreEqual( 42, run(), text );
        }
    }

    // "^" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    [DataRow( "new { ^1 };", "needs a name" )]
    [DataRow( "new { ^Math.Max( 1, 2 ) };", "needs a name" )]
    [DataRow( "var x = 1; new { x, ^x };", "two values with the name 'x'" )]
    [DataRow( "new { A = 1, ^A = 2 };", "two values with the name 'A'" )]
    [DataRow( "new { A = ^null };", "which type 'A' has" )]
    [DataRow( "new { A = ^x => 1 };", "" )]
    [DataRow( "new { A = ^[] };", "" )]
    [DataRow( "new { A = 1^ B = 2 };", "expected ',' or '}'" )]
    [DataRow( "var o = new { A = 1 }; o.^B;", "'B'" )]
    [DataRow( "var o = new { A = 1 }; o.A = 2;", "A" )]
    [DataRow( "var o = new { A = 1 }; ^o = new { A = \"x\" };", "" )]
    [DataRow( "var c = true; c ? new { A = 1 } : new { B = 1 };", "" )]
    public void Mistake_ShouldSayWhatIsWrong( string marked, string message )
    {
        var offset = marked.IndexOf( '^' );
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( marked.Replace( "^", "" ) ) );

        StringAssert.Contains( error.Message, message );

        if ( offset >= 0 )
            Assert.AreEqual( offset, error.Offset, $"The place in: {marked}   {error.Message}" );
    }

    [TestMethod]
    public void ToXS_ShouldSayWhy_WhenItNeedsTheNameOfTheType()
    {
        var tree = Xs.Parse( "var a = new[] { new { A = 40 } }.ToLookup( x => x.A ); var f = () => a[40].First().A + 2; if ( a == null ) a = null; f();" );

        Assert.AreEqual( 42, Lambda<Func<int>>( tree ).Compile()() );
        StringAssert.Contains( Assert.ThrowsExactly<NotSupportedException>( () => tree.ToXS( WriterConfig ) ).Message, "anonymous object has no name" );
    }

    [TestMethod]
    public void Host_ShouldReadTheValues()
    {
        var result = Lambda<Func<object>>( Xs.Parse( "new { Id = 7, Name = \"a\" };" ) ).Compile()();

        Assert.AreEqual( 7, ((dynamic) result).Id );
        Assert.AreEqual( "{\"Id\":7,\"Name\":\"a\"}", System.Text.Json.JsonSerializer.Serialize( result ) );
    }

    [TestMethod]
    public void Prompt_ShouldKeepAnObject()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();

        Run( "var o = new { A = 40 };" );
        Run( "o = new { A = 41 };" );
        Assert.AreEqual( 42, Run( "o.A + 1;" ) );
        Assert.AreEqual( true, Run( "o.Equals( new { A = 41 } );" ) );

        object Run( string line ) => Xs.ParseWithState( line, scope, state ).InvokeWithState( scope );
    }

    [TestMethod]
    public void Objects_ShouldHaveOneType_WhenScriptsRunAtTheSameTime()
    {
        var types = new Type[40];
        Parallel.For( 0, types.Length, i => types[i] = Xs.Parse( "new { SameTime = 1, Other = 2 };" ).Type );
        Assert.HasCount( 1, types.Distinct() );
        Assert.IsTrue( AnonymousTypes.IsAnonymous( types[0] ) );
    }
}
