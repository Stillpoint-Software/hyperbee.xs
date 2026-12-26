using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Tuples where C# has nothing to compare with, or where the kind of code around them matters.
/// </summary>
[TestClass]
public class TupleTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    // Code that waits, or that gives items one at a time, keeps its variables somewhere else

    [TestMethod]
    [DataRow( "async { var ( a, b ) = await Task.FromResult( ( 40, 2 ) ); a + b; }.Result;" )]
    [DataRow( "async { var ( a, b ) = ( await Task.FromResult( 40 ), 2 ); await Task.Delay( 1 ); a + b; }.Result;" )]
    [DataRow( "async { var a = 2; var b = 40; ( a, b ) = ( await Task.FromResult( b ), a ); a + b; }.Result;" )]
    [DataRow( "async { var x = new int[2]; ( x[0], x[1] ) = ( await Task.FromResult( 40 ), 2 ); x[0] + x[1]; }.Result;" )]
    [DataRow( "async { var s = 0; foreach ( var ( a, b ) in new[] { ( 1, 2 ), ( 30, 9 ) } ) { s += await Task.FromResult( a ); s += b; } s; }.Result;" )]
    [DataRow( "async { if ( ( await Task.FromResult( 1 ), 2 ) == ( 1, await Task.FromResult( 2 ) ) ) { 42; } else { 0; } }.Result;" )]
    [DataRow( "async { ( long, long ) t = await Task.FromResult( ( 40, 2 ) ); (int) ( t.Item1 + t.Item2 ); }.Result;" )]
    [DataRow( "enumerable { var ( a, b ) = ( 40, 2 ); yield a; yield b; }.Sum();" )]
    [DataRow( "enumerable { foreach ( var ( a, b ) in new[] { ( 40, 2 ) } ) { yield a; yield b; } }.Sum();" )]
    [DataRow( "enumerable { yield ( 40, 2 ); }.Select( t => t.Item1 + t.Item2 ).First();" )]
    [DataRow( "var ( a, b ) = ( 40, 2 ); a + b;" )]
    [DataRow( "var x = 0; { var ( a, b ) = ( 40, 2 ); x = a + b; } var ( a, b ) = ( 1, 2 ); x;" )]
    [DataRow( "( typeof( Dictionary<string, int> ) == ( Dictionary<string, int> as Type ) ) ? 42 : 0;" )]
    [DataRow( "var var = ( int a, int b ) => a + b; var( 40, 2 );" )]
    [DataRow( "var f = ( int a, int b ) => a + b; f( 40, 2 );" )]
    [DataRow( "( ( int a, int b ) => a + b )( 40, 2 );" )]
    [DataRow( "Func<int, int, int> f = ( a, b ) => a + b; f( 40, 2 );" )]
    [DataRow( "var a = 40; var b = 2; if ( a > 0 ) { b = 2; } ( a, b ) = ( b, a ); a + b;" )]
    [DataRow( "var ( a, b ) = ( 40, 2 );\n( a, b ) = ( b, a );\nreturn a + b;" )]
    [DataRow( "loop { var ( a, b ) = ( 40, 2 ); if ( a == 40 ) { return a + b; } }" )]
    [DataRow( "var r = 0; switch ( ( 40, 2 ).Item1 ) { case 40: r = 42; break; default: r = 1; break; } r;" )]
    [DataRow( "try { var ( a, b ) = ( 40, 2 ); a + b; } catch { 0; }" )]
    [DataRow( "var o = (object) ( 40, 2 ); if ( o is ValueTuple<int, int> t ) { t.Item1 + t.Item2; } else { 0; }" )]
    public void Tuple_ShouldWork_WithEveryCompiler_AndAsText( string script )
    {
        Check( script );
        Check( Xs.Parse( script ).ToXS( WriterConfig ) );

        static void Check( string text )
        {
            Expression<Func<int>> Tree() => Lambda<Func<int>>( Xs.Parse( text ) );

            Assert.AreEqual( 42, Tree().Compile()(), text );
            Assert.AreEqual( 42, Tree().Compile( preferInterpretation: true )(), text );
            Assert.AreEqual( 42, HyperbeeCompiler.Compile( Tree() )(), text );
        }
    }

    // The interpreter of .NET loses what is written to a field of a struct in an array, with any tree

    [TestMethod]
    public void Parts_ShouldGoToAStructInAnArray()
    {
        const string script = "var x = new Pair[1]; ( x[0].A, x[0].B ) = ( 1, 2 ); x[0].A * 10 + x[0].B;";

        var parser = new XsParser( new XsConfig( TypeResolver.Create( typeof( object ).Assembly, typeof( Pair ).Assembly ) ) );

        Assert.AreEqual( 12, Lambda<Func<int>>( parser.Parse( script ) ).Compile()() );
        Assert.AreEqual( 12, HyperbeeCompiler.Compile( Lambda<Func<int>>( parser.Parse( script ) ) )() );
    }

    [TestMethod]
    [DataRow( "( 1, 2 );", "( 1, 2 )" )]
    [DataRow( "var x = 1; ( x, \"a\" );", "( x, \"\"\"a\"\"\" )" )]
    [DataRow( "new ValueTuple<int, int>( 1, 2 );", "( 1, 2 )" )]
    [DataRow( "( ( 1, 2 ), 3 );", "( ( 1, 2 ), 3 )" )]
    public void Writer_ShouldWriteTuples( string script, string expected )
    {
        StringAssert.Contains( Xs.Parse( script ).ToXS( WriterConfig ), expected );
    }

    // "^" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    [DataRow( "^( 1, 2, 3, 4, 5, 6, 7, 8 );", "at most 7" )]
    [DataRow( "^( int, int, int, int, int, int, int, int ) t;", "at most 7" )]
    [DataRow( "var t = ( 1, ^Console.WriteLine() );", "A value is needed here" )]
    [DataRow( "^var ( a, b ) = ( 1, 2, 3 );", "2 values, but the right side gives 3" )]
    [DataRow( "var t = ( 1, 2, 3 ); ^var ( a, b ) = t;", "2 values, but the right side gives 3" )]
    [DataRow( "int a, b; ^( a, b ) = ( 1, 2, 3 );", "2 values, but the right side gives 3" )]
    [DataRow( "^var ( a, b ) = 5;", "'System.Int32' can't be taken apart into 2 values" )]
    [DataRow( "^var ( a, b, c ) = new KeyValuePair<int, int>( 1, 2 );", "can't be taken apart into 3 values" )]
    [DataRow( "^var ( a, b ) = x => x;", "can't be inferred here" )]
    [DataRow( "int a; ( a, ^5 ) = ( 1, 2 );", "can't be assigned" )]
    [DataRow( "int a; ( a, ^Math.Abs( 1 ) ) = ( 1, 2 );", "can't be assigned" )]
    [DataRow( "const int a = 1; int b; ( ^a, b ) = ( 1, 2 );", "The constant 'a' cannot be changed" )]
    [DataRow( "var ( a, ^a ) = ( 1, 2 );", "'a' is already declared" )]
    [DataRow( "var a = 1; var ( ^a, b ) = ( 1, 2 );", "'a' is already declared" )]
    [DataRow( "int a; string b; ^( a, b ) = ( 1, 2 );", "can't be set to" )]
    [DataRow( "^( int, string ) t = ( 1, 2 );", "can't be set to" )]
    [DataRow( "( 1, 2 ) ^== ( 1, 2, 3 );", "can't be compared" )]
    [DataRow( "( 1, 2 ) ^== 5;", "'=='" )]
    [DataRow( "( 1, 2 ) ^+ ( 1, 2 );", "'+'" )]
    [DataRow( "( ^x: 1, y: 2 );", "names" )]
    [DataRow( "( 1, ^y: 2 );", "names" )]
    [DataRow( "( 1, ^zz );", "'zz' does not exist" )]
    public void Mistake_ShouldSayWhatIsWrong( string marked, string message )
    {
        var offset = marked.IndexOf( '^' );
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( marked.Remove( offset, 1 ) ) );

        StringAssert.Contains( error.Message, message );
        Assert.AreEqual( offset, error.Offset, $"The place in: {marked}   {error.Message}" );
    }

    [TestMethod]
    public void Prompt_ShouldKeepTheParts()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();

        Run( "var ( a, b ) = ( 40, 1 );" );
        Run( "( b, var c ) = ( 2, 5 );" );
        Run( "var t = ( a, b );" );

        Assert.AreEqual( 47, Run( "a + b + c;" ) );
        Assert.AreEqual( (40, 2), Run( "t;" ) );

        object Run( string script ) => Xs.ParseWithState( script, scope, state ).InvokeWithState( scope );
    }

    [TestMethod]
    public void Debugger_ShouldStopOnce_AndShowTheParts()
    {
        var hits = new List<(int Line, string Names)>();
        var debugger = new XsDebugger
        {
            BreakMode = BreakMode.Statements,
            Handler = hit => hits.Add( (hit.Line, string.Join( ",", hit.Variables.Select( pair => $"{pair.Key}={pair.Value}" ).Order() )) )
        };

        var script = "var ( a, b ) = ( 1, 2 );\n( a, b ) = ( b, a );\na + b;";
        Assert.AreEqual( 3, Lambda<Func<int>>( Xs.Parse( script, debugger ) ).Compile()() );

        Assert.AreEqual( "1|2|3", string.Join( "|", hits.Select( hit => hit.Line ) ) );
        Assert.AreEqual( "a=1,b=2", hits[1].Names );
        Assert.AreEqual( "a=2,b=1", hits[2].Names );
    }

    [TestMethod]
    public void Script_ShouldGiveItsHostATuple()
    {
        var tree = Xs.Parse( "( 1, \"a\" );" );

        Assert.AreEqual( (1, "a"), Lambda<Func<(int, string)>>( tree ).Compile()() );
    }
}
