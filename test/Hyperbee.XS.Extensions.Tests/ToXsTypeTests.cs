using System.Linq.Expressions;
using System.Net;
using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using Microsoft.Extensions.DependencyInjection;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// The text of a script has the types of the script, and not only its result.
/// </summary>
[TestClass]
public class ToXsTypeTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] );

    [TestMethod]

    // A variable has the type of the first return, also when the returns get another type together

    [DataRow( "var x = if ( 1 > 2 ) return 5; if ( 1 > 2 ) return 2.5; x.GetType().Name.Length;", 5.0 )]
    [DataRow( "var x = if ( 1 > 2 ) return 5; ( x + 1 ) / 2 + 0.5;", 0.5 )]
    [DataRow( "var x = 3; var y = if ( x > 5 ) return x; if ( x > 9 ) return 2.5; y.GetType().Name.Length;", 5.0 )]
    [DataRow( "Func<object> f = () => { var x = if ( 1 > 2 ) return 5; if ( 1 > 2 ) return \"a\"; x.GetType().Name; }; f();", "Int32" )]
    [DataRow( "async { var x = if ( 1 > 2 ) return 5; if ( 1 > 2 ) return 2.5; x.GetType().Name.Length; }.Result;", 5.0 )]
    [DataRow( "var x = if ( 1 > 2 ) { if ( 2 > 1 ) return 5; }; if ( 1 > 2 ) return 2.5; x.GetType().Name.Length;", 5.0 )]
    [DataRow( "var x = try { if ( 1 > 2 ) return 5; } catch { return 6; }; if ( 1 > 2 ) return 2.5; x.GetType().Name.Length;", 5.0 )]
    [DataRow( "var x = using ( var m = new MemoryStream() ) { if ( 1 > 2 ) return 5; }; if ( 1 > 2 ) return 2.5; x.GetType().Name.Length;", 5.0 )]
    [DataRow( "var x = switch ( 3 ) { case 1: return 5; default: return 6; }; if ( 1 > 2 ) return 2.5; x;", 6.0 )]
    [DataRow( "var x = { return 5; }; if ( 1 > 2 ) return 2.5; x;", 5.0 )]
    [DataRow( "var x = if ( 1 > 2 ) return null; if ( 1 > 2 ) return \"a\"; x == null ? \"n\" : \"v\";", "n" )]
    [DataRow( "var x = if ( 2 > 1 ) new { A = 1 }; else return 2.5; if ( 1 > 2 ) return 5; x.A;", 1.0 )]
    [DataRow( "if ( 1 > 2 ) return 2.5; if ( 2 > 1 ) { return 5; } else { 7; }", 5.0 )]

    // The braces around a return that is a value

    [DataRow( "var x = { return 5; }; x;", 5 )]
    [DataRow( "var x = 1 + { return 5; }; x;", 5 )]
    [DataRow( "string s = null; var x = s ?? { return \"a\"; }; x;", "a" )]
    [DataRow( "Math.Max( 1, { return 5; } );", 5 )]

    // Code after a return

    [DataRow( "if ( 1 > 2 ) { return 5.5; 1; } else { return 2.5; 1; }", 2.5 )]
    [DataRow( "var f = () => { if ( 1 > 2 ) { return 5.5; 1; } else { return 2.5; 1; } }; f();", 2.5 )]
    [DataRow( "Func<double> f = () => { if ( 1 > 2 ) { return 5; 1; } else { return 2.5; 1; } }; f();", 2.5 )]
    [DataRow( "async { if ( 1 > 2 ) { return \"a\"; 1; } else { return \"b\"; 1; } }.Result;", "b" )]
    [DataRow( "async { { return 5.5; \"a\"; } }.Result;", 5.5 )]

    // The type of a function

    [DataRow( "Func<int, bool> g = v => v > 1; var f = new Predicate<int>( g ); f.GetType().Name;", "Predicate`1" )]
    [DataRow( "var f = (Predicate<int>) ( x => x > 1 ); f.GetType().Name;", "Predicate`1" )]
    [DataRow( "object f = (Predicate<int>) ( x => x > 1 ); f.GetType().Name;", "Predicate`1" )]
    [DataRow( "object f = null; f = (Predicate<int>) ( x => x > 1 ); f.GetType().Name;", "Predicate`1" )]
    [DataRow( "var f = new { P = (Predicate<int>) ( x => x > 1 ) }; f.P.GetType().Name;", "Predicate`1" )]
    [DataRow( "var f = ( (Predicate<int>) ( x => x > 1 ), 2 ); f.Item1.GetType().Name;", "Predicate`1" )]
    [DataRow( "var f = new List<object> { (Predicate<int>) ( x => x > 1 ) }; f[0].GetType().Name;", "Predicate`1" )]
    [DataRow( "Predicate<int> F() => x => x > 1; F().GetType().Name;", "Predicate`1" )]
    [DataRow( "Func<int, Predicate<int>> f = y => x => x > y; f( 1 ).GetType().Name;", "Predicate`1" )]
    [DataRow( "async { return (Predicate<int>) ( x => x > 1 ); }.Result.GetType().Name;", "Predicate`1" )]
    [DataRow( "[1, 2].Exists( x => x > 1 );", true )]

    // A block without a value isn't null

    [DataRow( "Task<object> t = null; var u = async { }; u.Wait(); u.GetType() == typeof( Task<object> );", false )]
    [DataRow( "var f = () => { }; f(); f.GetType().Name;", "Action" )]

    // The default of an object parameter is the same object in each call

    [DataRow( "Func<object> f = () => HostCounter.Same(); object.ReferenceEquals( f(), f() );", true )]
    [DataRow( "HostCounter.Same( 5 );", 5 )]
    [DataRow( "HostCounter.Same( 6 );", 6 )]
    public void Text_ShouldHaveTheTypesOfTheScript( string script, object expected )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );
        var again = Xs.Parse( text );

        Assert.AreEqual( tree.Type, again.Type, text );
        CollectionAssert.AreEqual( Variables.TypesOf( tree ), Variables.TypesOf( again ), text );

        foreach ( var parsed in new[] { tree, again } )
        {
            var lambda = Lambda<Func<object>>( parsed.Type == typeof( object ) ? parsed : Convert( parsed, typeof( object ) ) );

            foreach ( var run in new[] { HyperbeeCompiler.Compile( lambda ), lambda.Compile() } )
                Assert.AreEqual( expected, run(), text );
        }
    }

    [TestMethod]

    // The ';' of a return ends the whole statement

    [DataRow( "var y = 1; var x = if ( 1 > 2 ) return 5; -y; x;", 0 )]
    [DataRow( "var y = 1; var x = if ( 1 > 2 ) return 5; /* a */ -y; x;", 0 )]
    [DataRow( "var y = 1; var x = if ( 1 > 2 ) return 5; else return 6; -y; x;", 6 )]
    [DataRow( "var y = 1; var x = if ( 1 > 2 ) return 5; ( y );", 1 )]
    [DataRow( "var y = 1; var x = 0; x = if ( 1 > 2 ) return 5; [y]; x;", 0 )]
    [DataRow( "var y = 1; var x = 2 + if ( 1 > 2 ) return 5; -y; x;", 2 )]
    [DataRow( "var y = 1; return if ( 1 > 2 ) return 5; -y;", 0 )]
    [DataRow( "var y = 1; var x = if ( 1 > 2 ) 5; -y; x;", 0 )]
    [DataRow( "var y = 1; if ( 1 > 2 ) throw new Exception(); -y;", -1 )]
    [DataRow( "var y = 1; while ( true ) { if ( 2 > 1 ) break; ( y ); } 3;", 3 )]
    [DataRow( "var y = 1; var x = ( if ( 1 > 2 ) return 5; ) - y; x;", -1 )]
    public void Statement_ShouldEnd_AtTheSemicolonOfItsBody( string script, int expected )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            Assert.AreEqual( expected, HyperbeeCompiler.Compile( Lambda<Func<int>>( parsed ) )() );
            Assert.AreEqual( expected, Lambda<Func<int>>( parsed ).Compile()() );
        }
    }

    [TestMethod]
    [DataRow( "int F() => 42;" )]
    [DataRow( "{ }" )]
    [DataRow( "var x = 1; { }" )]
    [DataRow( "if ( true ) { }" )]
    [DataRow( "if ( true ) { } else { }" )]
    [DataRow( "while ( false ) { }" )]
    [DataRow( "for ( ; false; ) { }" )]
    [DataRow( "try { throw new Exception(); } catch { }" )]
    [DataRow( "switch ( 1 ) { case 1: break; default: break; }" )]
    [DataRow( "using ( var m = new MemoryStream() ) { }" )]
    [DataRow( "lock ( new object() ) { }" )]
    public void Text_ShouldHaveNoValue_WhenTheScriptHasNone( string script )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        Assert.AreEqual( typeof( void ), tree.Type );
        Assert.AreEqual( typeof( void ), Xs.Parse( text ).Type, text );
    }

    [TestMethod]
    [DataRow( "^if ( 1 > 2 ) return 5;", "^0" )]
    [DataRow( "^if ( 2 > 1 ) return 5;", "5" )]
    [DataRow( "var x = 1; ^if ( x > 5 ) return x;", "^0" )]
    public void IndexFromTheEnd_ShouldKeepItsValue_AsText( string script, string expected )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        foreach ( var parsed in new[] { tree, Xs.Parse( text ) } )
            Assert.AreEqual( expected, HyperbeeCompiler.Compile( Lambda<Func<Index>>( parsed ) )().ToString(), text );
    }

    [TestMethod]
    [DataRow( "json r::/$.id/" )]
    public async Task JsonOfAResponse_ShouldKeepItsPath_AsText( string json )
    {
        var tree = Xs.Parse( $"async {{ var r = await fetch( \"Test\", \"/api\" ); var all = {json}; all.First().GetInt32(); }}" );
        var text = tree.ToXS( WriterConfig );

        var services = new ServiceCollection();
        services.AddHttpClient( "Test", client => client.BaseAddress = new Uri( "https://example.com" ) ).ConfigurePrimaryHttpMessageHandler( () => new JsonHandler() );

        foreach ( var parsed in new[] { tree, Xs.Parse( text ) } )
            Assert.AreEqual( 42, await Lambda<Func<Task<int>>>( parsed ).Compile( services.BuildServiceProvider() )(), text );
    }

    [TestMethod]

    // null says nothing about the type of the other side

    [DataRow( "var x = false ? null : (object) 42; x;" )]
    [DataRow( "var x = true ? (object) 42 : null; x;" )]
    [DataRow( "var x = 1 switch { 2 => null, _ => (object) 42 }; x;" )]
    [DataRow( "var x = [null, (object) 42]; x[1];" )]
    public void Null_ShouldTakeTheTypeObject( string script )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            Assert.AreEqual( 42, HyperbeeCompiler.Compile( Lambda<Func<object>>( parsed ) )() );
            Assert.AreEqual( 42, Lambda<Func<object>>( parsed ).Compile()() );
        }
    }

    [TestMethod]
    [DataRow( "var x = true ? null : null;", "Nothing says which type this 'null' has" )]
    [DataRow( "var x = true ? null : throw new Exception();", "Nothing says which type this 'null' has" )]
    [DataRow( "return 1; while ( false ) { }", "This can end without a value, but a 'return' gives an 'int'" )]
    [DataRow( "if ( false ) return 1; { }", "This can end without a value, but a 'return' gives an 'int'" )]
    [DataRow( "async { if ( false ) return 1; while ( false ) { } };", "This can end without a value, but a 'return' gives an 'int'" )]
    [DataRow( "int F() => if ( 1 > 2 ) return 5; F();", "The function 'F' can end without a value. It has to give an 'int'" )]
    [DataRow( "int F() => { if ( 1 > 2 ) return 5; }; F();", "The function 'F' can end without a value. It has to give an 'int'" )]
    [DataRow( "int F() { if ( 1 > 2 ) return 5; } F();", "The function 'F' can end without a value. It has to give an 'int'" )]
    public void Mistake_ShouldSayWhatIsWrong( string script, string message ) =>
        StringAssert.Contains( Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) ).Message, message );

    private sealed class Variables : ExpressionVisitor
    {
        private readonly HashSet<ParameterExpression> _found = [];

        public static string[] TypesOf( Expression tree )
        {
            var visitor = new Variables();
            visitor.Visit( tree );
            return [.. visitor._found.Select( variable => variable.Type.ToString() ).Order()];
        }

        protected override Expression VisitParameter( ParameterExpression node )
        {
            _found.Add( node );
            return node;
        }
    }

    private sealed class JsonHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancellationToken ) =>
            Task.FromResult( new HttpResponseMessage( HttpStatusCode.OK ) { Content = new StringContent( "{ \"id\": 42 }", System.Text.Encoding.UTF8, "application/json" ) } );
    }
}
