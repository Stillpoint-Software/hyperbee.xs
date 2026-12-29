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
    [DataRow( "async { var ( a, _, _, _, _, _, _, h, i ) = await Task.FromResult( ( 1, 2, 3, 4, 5, 6, 7, 40, 1 ) ); a + h + i; }.Result;" )]
    [DataRow( "async { var t = ( 1, 2, 3, 4, 5, 6, 7, h: await Task.FromResult( 40 ), i: 2 ); await Task.Yield(); t.h += t.i; t.Item8; }.Result;" )]
    [DataRow( "enumerable { yield ( 1, 2, 3, 4, 5, 6, 7, h: 40, 2 ); }.Select( t => t.h + t.Item9 ).First();" )]
    [DataRow( "var t = new ValueTuple<int, int, int, int, int, int, int, ValueTuple<int>>( 1, 2, 3, 4, 5, 6, 7, new ValueTuple<int>( 42 ) ); t.Item8;" )]
    [DataRow( "var r = new ValueTuple<int, int>( 40, 2 ); var t = new ValueTuple<int, int, int, int, int, int, int, ValueTuple<int, int>>( 1, 2, 3, 4, 5, 6, 7, r ); t.Item8 + t.Item9;" )]
    [DataRow( "List<ValueTuple<int, int, int, int, int, int, int, ValueTuple<( int x, int y )>>> l = [( 1, 2, 3, 4, 5, 6, 7, ( 40, 2 ) )]; l[0].Item8.x + l[0].Item8.y;" )]
    [DataRow( "( int a, int, int, int, int, int, int, string s ) t = ( 42, 2, 3, 4, 5, 6, 7, null ); t.s == null ? t.a : 0;" )]
    [DataRow( "( int a, int, int, int, int, int, int, Func<int, int> f ) t = ( 41, 2, 3, 4, 5, 6, 7, x => x + 1 ); t.f( t.a );" )]
    [DataRow( "( int, int, int, int, int, int, int, int h )? t = ( 1, 2, 3, 4, 5, 6, 7, 42 ); t is { h: 42 } ? t.Value.h : 0;" )]
    [DataRow( "var x = 0; { ( int, int, int, int, int, int, int, int h ) t; t.h = 42; x = t.Item8; } x;" )]
    [DataRow( "async { var t = await Task.FromResult( ( id: 40, n: 2 ) ); t.id + t.n; }.Result;" )]
    [DataRow( "async { ( await Task.FromResult( ( id: 42, n: 2 ) ) ).id; }.Result;" )]
    [DataRow( "async { await Task.Delay( 1 ); ( id: 40, n: 2 ); }.Result.id + 2;" )]
    [DataRow( "async { if ( await Task.FromResult( true ) ) { return ( id: 42, n: 1 ); } return ( id: 0, n: 1 ); }.Result.id;" )]
    [DataRow( "async { var s = 0; foreach ( var t in new[] { ( id: 40, n: 2 ) } ) { s += await Task.FromResult( t.id ); s += t.n; } s; }.Result;" )]
    [DataRow( "enumerable { yield ( id: 40, n: 2 ); yield ( id: 0, n: 0 ); }.Select( t => t.id + t.n ).First();" )]
    [DataRow( "var x = { ( id: 42, n: 2 ); }; x.id;" )]
    [DataRow( "object o = ( 1, 41 ); o is ( _, _ ) q ? ( ( ( int, int ) ) q ).Item2 + 1 : 0;" )] // C# refuses the name
    [DataRow( "var t = ( 40, 2 ); if ( t is not var ( a, b ) ) return 0; a + b;" )]
    [DataRow( "var l = new List<( int id, int n )> { ( 40, 1 ), ( 2, 1 ) }; var s = 0; foreach ( var r in l ) if ( r is ( var id, 1 ) ) s += id; s;" )]
    [DataRow( "var t = await async { await Task.Yield(); ( 40, 2 ); }; t is ( var a, > 1 and var b ) ? a + b : 0;" )]
    [DataRow( "var a = true; Func<( int id, int n ), int> f = a ? r => r.id : r => r.n; f( ( 42, 2 ) );" )]
    [DataRow( "var a = 1; Func<( int id, int n ), int> f = a switch { 1 => r => r.id, _ => r => r.n }; f( ( 42, 2 ) );" )]
    [DataRow( "var f = ( int x, int y ) => x; var g = ( int x, int y ) => y; var x = 40; f( x, 1 ) + g( 1, 2 );" )]
    [DataRow( "var s = 0; foreach ( object x in new[] { 40, 2 } ) s += (int) x; s;" )]
    [DataRow( "var l = new List<( int id, int n )> { ( 42, 2 ) }; using var e = l.GetEnumerator(); e.MoveNext(); e.Current.id;" )]
    [DataRow( "var x = if ( true ) { ( id: 42, n: 2 ); } else { ( id: 1, n: 2 ); }; x.id;" )]
    [DataRow( "var x = try { ( id: 42, n: 2 ); } catch { ( id: 1, n: 2 ); }; x.id;" )]
    [DataRow( "var f = () => { using var m = new System.IO.MemoryStream(); ( id: 42, n: m.Length ); }; f().id;" )]
    [DataRow( "var l = new List<( int id, int n )> { ( 40, 2 ) }; var t = l as IEnumerable<( int id, int n )>; t.First().id + 2;" )]
    [DataRow( "Enumerable.Empty<( int id, int n )>().FirstOrDefault().id + 42;" )]
    [DataRow( "var e = Enumerable.Empty<( int id, int n )>().ToList(); e.Add( ( 42, 1 ) ); e[0].id;" )]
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

    // The interpreter of .NET loses what is written to a field of a struct, unless a variable holds the struct

    [TestMethod]
    [DataRow( "var x = new Pair[1]; ( x[0].A, x[0].B ) = ( 1, 2 ); x[0].A * 10 + x[0].B;" )]
    [DataRow( "var x = new Pair[1]; x[0].A = 1; x[0].B = 2; x[0].A * 10 + x[0].B;" )]
    [DataRow( "var x = new Pair[1]; x[0].A += 10; x[0].A++; x[0].A++;  x[0].A;" )]
    [DataRow( "var x = new Pair[2]; var i = 0; x[i++].A = 5; x[i].A = 7; x[0].A + x[1].A + ( i == 1 ? 0 : 100 );" )]
    [DataRow( "var x = new Pair[1]; Func<int> f = () => { x[0].B = 2; return 10; }; x[0].A = f(); x[0].A + x[0].B;" )]
    [DataRow( "var t = ( 1, new Pair() ); t.Item2.A = 12; t.Item2.A;" )]
    [DataRow( "var t = ( 1, ( 2, ( 3, 4 ) ) ); t.Item2.Item2.Item1 = 8; t.Item2.Item2.Item1 + t.Item2.Item2.Item2;" )]
    [DataRow( "var x = new[] { ( a: 1, b: ( c: 2, d: 3 ) ) }; x[0].b.c = x[0].b.d = 6; x[0].b.c + x[0].b.d;" )]
    [DataRow( "var h = new PairHolder(); h.Pair.A = 12; h.Pair.A;" )]
    [DataRow( "var x = new Pair[1]; var y = x[0].A = 12; y;" )]
    public void Parts_ShouldGoToAStructInAnArray( string script )
    {
        var parser = new XsParser( new XsConfig( TypeResolver.Create( typeof( object ).Assembly, typeof( Pair ).Assembly ) ) );

        Assert.AreEqual( 12, Lambda<Func<int>>( parser.Parse( script ) ).Compile()() );
        Assert.AreEqual( 12, Lambda<Func<int>>( parser.Parse( script ) ).Compile( preferInterpretation: true )() );
        Assert.AreEqual( 12, HyperbeeCompiler.Compile( Lambda<Func<int>>( parser.Parse( script ) ) )() );
        Assert.AreEqual( 12, Lambda<Func<int>>( parser.Parse( parser.Parse( script ).ToXS( WriterConfig ) ) ).Compile()() );
    }

    [TestMethod]
    [DataRow( "( 1, 2 );", "( 1, 2 )" )]
    [DataRow( "var x = 1; ( x, \"a\" );", "( x, \"\"\"a\"\"\" )" )]
    [DataRow( "new ValueTuple<int, int>( 1, 2 );", "( 1, 2 )" )]
    [DataRow( "( ( 1, 2 ), 3 );", "( ( 1, 2 ), 3 )" )]
    [DataRow( "( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "( 1, 2, 3, 4, 5, 6, 7, 8, 9 )" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, h: 8, 9 ); t.h + t.Item9;", "t.h + t.Item9" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, h: 8, 9 ); t.h = 5; t;", "t.h = 5;" )]
    [DataRow( "( int, int, int, int, int, int, int, int h ) t; t;", "( int, int, int, int, int, int, int, int h ) t" )]
    public void Writer_ShouldWriteTuples( string script, string expected )
    {
        StringAssert.Contains( Xs.Parse( script ).ToXS( WriterConfig ), expected );
    }

    // "^" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, 8 ); t.^Item9;", "'Item9' not found" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, h: 8 ); t.Rest.^h;", "'h' not found" )]
    [DataRow( "^var ( a, b, c, d, e, f, g, h ) = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "8 values, but the right side gives 9" )]
    [DataRow( "( 1, 2, 3, 4, 5, 6, 7, 8 ) ^== ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "8 values can't be compared with one that has 9" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, 8 ); t is ^( 1, 2, 3, 4, 5, 6, 7 );", "The pattern has 7 values, but the tuple has 8" )]
    [DataRow( "( 1, 2, 3, 4, 5, 6, 7, 8, ^Item8: 9 );", "'Item8' can only name the value in place 8" )]
    [DataRow( "( 1, 2, 3, 4, 5, 6, 7, ^Rest: 8 );", "'Rest' can't name a value" )]
    [DataRow( "^( int, int, int, int, int, int, int, string ) t = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "can't be set to" )]
    [DataRow( "^( 1, 2, 3, 4, 5, 6, 7, 8 ).Item8 = 5;", "changes a copy" )]
    [DataRow( "var t = ( 1, ^Console.WriteLine() );", "A value is needed here" )]
    [DataRow( "^var ( a, b ) = ( 1, 2, 3 );", "2 values, but the right side gives 3" )]
    [DataRow( "var t = ( 1, 2, 3 ); ^var ( a, b ) = t;", "2 values, but the right side gives 3" )]
    [DataRow( "int a, b; ^( a, b ) = ( 1, 2, 3 );", "2 values, but the right side gives 3" )]
    [DataRow( "^var ( a, b ) = 5;", "'int' can't be taken apart into 2 values" )]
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
    [DataRow( "( x: 1, ^x: 2 );", "'x' is used twice" )]
    [DataRow( "( ^Item2: 1, y: 2 );", "'Item2' can only name the value in place 2" )]
    [DataRow( "( x: 1, ^ToString: 2 );", "'ToString' can't name a value" )]
    [DataRow( "( int x, int ^x ) t;", "'x' is used twice" )]
    [DataRow( "var t = ( x: 1, y: 2 ); t.^z;", "'z' not found" )]
    [DataRow( "object o = ( x: 1, y: 2 ); o.^x;", "'x' not found" )]
    [DataRow( "( int, int ) t = ( x: 1, y: 2 ); t.^x;", "'x' not found" )]
    [DataRow( "var b = true; var t = b ? ( x: 1, y: 2 ) : ( a: 3, y: 4 ); t.^x;", "'x' not found" )]
    [DataRow( "var x = 1; var t = ( x, x ); t.^x;", "'x' not found" )]
    [DataRow( "( 1, ^zz );", "'zz' does not exist" )]
    [DataRow( "var t = ( 1, 2 ); t is ^( 1, 2, 3 );", "The pattern has 3 values, but the tuple has 2" )]
    [DataRow( "var t = 5; t is ^( 1, 2 );", "'int' can't be taken apart into 2 values" )]
    [DataRow( "var t = ( x: 1, y: 2 ); t is ( ^y: 1, x: 2 );", "The value in place 1 is not called 'y'" )]
    [DataRow( "object o = ( x: 1, y: 2 ); o is ( ^x: 1, y: 2 );", "The value in place 1 is not called 'x'" )]
    [DataRow( "var t = ( 1, 2 ); t switch { ( _, _ ) => 1, ^( 1, 2 ) => 2 };", "This case never runs" )]
    [DataRow( "var t = ( true, 2 ); t switch { ( true, _ ) => 1, ( false, _ ) => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "object o = ( 1, 2 ); o switch { ( _, _ ) => 1, ^( 1, 2 ) => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "var p = new KeyValuePair<int, int>( 1, 2 ); p switch { ( 1, _ ) => 1, ^( 1, 2 ) => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "var t = ( 1, 2 ); t switch { ( 1, _ ) => 1, ^{ Item1: 1 } => 2, _ => 3 };", "This case never runs" )]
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
    [DataRow( "object o = ( id: 1, n: 2 ); ( ( ( int, int ) ) o ).^id;" )]
    [DataRow( "var r = new TupleRows(); r.Add( ( 1, 2 ) ); r[0].^id;" )]
    public void Names_ShouldBeLost_WhereTheDocsSaySo( string marked )
    {
        var script = marked.Replace( "^", "" );

        var error = Assert.Throws<SyntaxException>( () => Xs.Parse( script ) );
        StringAssert.Contains( error.Message, "'id' not found" );

        Xs.Parse( script.Replace( "].id", "].Item1" ).Replace( ").id", ").Item1" ) );
    }

    public delegate int PairDelegate( (int id, int n) pair );

    [TestMethod]
    public void Input_ShouldHaveTheNames_OfTheHostsDelegate()
    {
        Assert.AreEqual( 1, Xs.Compile<PairDelegate>( "pair.id;", ["pair"] )( (1, 2) ) );
        Assert.AreEqual( 1, Xs.Compile<Func<(int id, int n), int>>( "pair.Item1;", ["pair"] )( (1, 2) ) );
        Assert.Throws<SyntaxException>( () => Xs.Compile<Func<(int id, int n), int>>( "pair.id;", ["pair"] ) );
    }

    [TestMethod]
    public void Prompt_ShouldKeepTheNames()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();

        Run( "var t = ( id: 40, n: 2 );" );
        Run( "var l = new[] { t };" );
        Run( "( int x, int y ) p = t;" );

        Assert.AreEqual( 42, Run( "t.id + t.n;" ) );
        Assert.AreEqual( 42, Run( "l.Select( r => r.id + r.n ).First();" ) );
        Assert.AreEqual( 42, Run( "p.x + p.y;" ) );

        object Run( string script ) => Xs.ParseWithState( script, scope, state ).InvokeWithState( scope );
    }

    [TestMethod]
    public void Prompt_ShouldKeepALongTuple()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();

        Run( "var t = ( 1, 2, 3, 4, 5, 6, 7, h: 39, i: 2 );" );
        Run( "t.h++;" );
        Run( "var ( a, _, _, _, _, _, _, b, c ) = t;" );

        Assert.AreEqual( 42, Run( "t.h + t.Item9;" ) );
        Assert.AreEqual( 43, Run( "a + b + c;" ) );
        Assert.AreEqual( (1, 2, 3, 4, 5, 6, 7, 40, 2), Run( "t;" ) );

        object Run( string script ) => Xs.ParseWithState( script, scope, state ).InvokeWithState( scope );
    }

    [TestMethod]
    public void Tuple_ShouldHoldAHundredValues()
    {
        var script = $"var t = ( {string.Join( ", ", Enumerable.Range( 1, 100 ) )} ); t.Item100++; t.Item50 + t.Item100;";

        Assert.AreEqual( 151, Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );
        Assert.AreEqual( 151, HyperbeeCompiler.Compile( Lambda<Func<int>>( Xs.Parse( script ) ) )() );
    }

    [TestMethod]
    [DataRow( "( int x, int y ) p = ( ^y: 1, x: 2 ); p;", "'y' is ignored" )]
    [DataRow( "( int, int, int, int, int, int, int, int h, int i ) p = ( 1, 2, 3, 4, 5, 6, 7, ^i: 8, h: 9 ); p;", "'i' is ignored" )]
    [DataRow( "( int x, int y ) p = ( 1, 2 ); p = ( ^a: 1, y: 2 ); p;", "'a' is ignored" )]
    [DataRow( "Func<int, ( int x, int y )> f = v => ( x: v, y: 2 ); f( 1 );", null )]
    [DataRow( "( int x, int y ) p = ( x: 1, y: 2 ); p;", null )]
    [DataRow( "( int, int ) p = ( ^x: 1, y: 2 ); p;", "'x' is ignored, because this value has no name" )]
    [DataRow( "var y = 1; var x = 2; ( int x1, int y1 ) p = ( y, x ); p;", null )]
    public void Warning_ShouldSayWhenANameIsIgnored( string marked, string message )
    {
        var offset = marked.IndexOf( '^' );
        var warnings = new List<XsWarning>();

        Xs.Parse( offset < 0 ? marked : marked.Remove( offset, 1 ), null, new XsCompileOptions { Warnings = warnings } );

        if ( message == null )
        {
            Assert.IsEmpty( warnings );
            return;
        }

        StringAssert.Contains( warnings.Single().Message, message );
        Assert.AreEqual( offset + 1, warnings[0].Column );
    }

    [TestMethod]
    [DataRow( "var t = ( id: 1, n: 2 ); t.id;", "t.id" )]
    [DataRow( "( int x, int y ) t = ( 1, 2 ); t.y;", "( int x, int y ) t" )]
    [DataRow( "var l = new List<( int id, int n )>(); l.Where( r => r.id > 1 ).Count();", "r.id" )]
    [DataRow( "var x = 1; var t = ( x, n: 2 ); t.x;", "( x, n: 2 )" )]
    public void Writer_ShouldWriteTheNames( string script, string expected )
    {
        StringAssert.Contains( Xs.Parse( script ).ToXS( WriterConfig ), expected );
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

    [TestMethod]
    [DataRow( "( id: 1, name: \"a\" );", "id Int32,name String" )]
    [DataRow( "( 1, name: \"a\" );", " Int32,name String" )]
    [DataRow( "( 1, 2 );", " Int32, Int32" )]
    [DataRow( "( 1, 2, 3, 4, 5, 6, 7, 8L, last: 9.5 );", " Int32, Int32, Int32, Int32, Int32, Int32, Int32, Int64,last Double" )]
    [DataRow( "var l = [( id: 1, name: \"a\" )]; l[0];", "id Int32,name String" )]
    [DataRow( "5;", null )]
    public void GetTupleValues_ShouldHaveTheNames( string script, string expected )
    {
        var values = Xs.Parse( script ).GetTupleValues();

        Assert.AreEqual( expected, values == null ? null : string.Join( ",", values.Select( item => $"{item.Name} {item.Value.Type.Name}" ) ) );
    }
}

public class PairHolder
{
    public Pair Pair;
}

public class TupleRows : List<(int id, int n)>;
