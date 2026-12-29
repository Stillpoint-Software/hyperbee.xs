using Hyperbee.Expressions;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class ConfigExtensionsTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    // The first ":" of "config::hello" doesn't make "config" the name of an argument or an item

    [TestMethod]
    [DataRow( "string.Concat( config::hello );" )]
    [DataRow( "string.Concat( str0: config::hello, str1: \"\" );" )]
    [DataRow( "new Exception( config::hello ).Message;" )]
    [DataRow( "string F( string a ) => a; F( config::hello );" )]
    [DataRow( "async { await Task.FromResult( config::hello ); }.Result;" )]
    [DataRow( "new[] { 1 }.Select( x => config::hello ).First();" )]
    [DataRow( "new[] { 1 }.Select( x => x > 0 ? config::hello : \"\" ).First();" )]
    [DataRow( "new[] { 1 }.Select( x => { return config::hello; } ).First();" )]
    [DataRow( "Func<string, string> f = x => x; f( config::hello );" )]
    [DataRow( "( config::hello, 1 ).Item1;" )]
    [DataRow( "( 1, config::hello ).Item2;" )]
    [DataRow( "( a: config::hello, 1 ).a;" )]
    [DataRow( "var ( a, b ) = ( config::hello, 1 ); a;" )]
    [DataRow( "string a; int b; ( a, b ) = ( config::hello, 1 ); a;" )]
    [DataRow( "( config::hello );" )]
    [DataRow( "true ? config::hello : \"\";" )]
    [DataRow( "false ? \"\" : config::hello;" )]
    [DataRow( "1 switch { 1 => config::hello, _ => \"\" };" )]
    [DataRow( "new Dictionary<string, int> { [config::hello] = 1 }.Keys.First();" )]
    [DataRow( "new[] { \"Hello, World!\" }.Select( x => ( regex x::/.+/ )[0].Value ).First();" )]
    [DataRow( "new[] { \"[1]\" }.Select( x => ( json x::/$[0]/ ).First().GetInt32() ).First() == 1 ? config::hello : \"\";" )]
    [DataRow( "new[] { \"a:b\" }.Select( x => ( regex x::/a:b/ ).Count ).First() == 1 ? config::hello : \"\";" )]
    [DataRow( "new[] { \"a:b\" }.Select( x => regex x::/a:b/ ).First().Count == 1 ? config::hello : \"\";" )]
    [DataRow( "new[] { \"a,b\" }.Select( x => regex x::/a,b/ ).First().Count == 1 ? config::hello : \"\";" )]
    [DataRow( "new[] { \"a)b\" }.Select( x => regex x::/a\\\\)b/ ).First().Count == 1 ? config::hello : \"\";" )]
    [DataRow( "new[] { \"a/b\" }.Select( x => regex x::/a\\/b/ ).First().Count == 1 ? config::hello : \"\";" )]
    [DataRow( "new[] { \"a\\\"b\" }.Select( x => regex x::/a\"b/ ).First().Count == 1 ? config::hello : \"\";" )]
    [DataRow( "var n = F( \"a\\\"{b\" ); int F( string t ) { return ( regex t::/a\"{b/ ).Count; } n == 1 ? config::hello : \"\";" )]
    [DataRow( "new[] { \"[1,2]\" }.Select( x => json x::/$[0,1]/ ).First().Count() == 2 ? config::hello : \"\";" )]
    [DataRow( "Enumerable.Count( json \"[1,2]\"::/$[0,1]/ ) == 2 ? config::hello : \"\";" )]
    [DataRow( "( regex \"a:b\"::/a:b/, 1 ).Item1.Count == 1 ? config::hello : \"\";" )]
    [DataRow( "var t = \"a:b\"; Enumerable.Count( regex t::/a:b/ ) == 1 ? config::hello : \"\";" )]
    public void Config_ShouldWork_WhereAColonCanFollowAName( string script )
    {
        var tree = Xs.Parse( script );
        var services = ServiceProvider.GetServiceProvider();

        Assert.AreEqual( "Hello, World!", Lambda<Func<string>>( tree ).Compile( services )() );

        var writer = new XsVisitorConfig( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] );
        Assert.AreEqual( "Hello, World!", Lambda<Func<string>>( Xs.Parse( tree.ToXS( writer ) ) ).Compile( services )() );
    }

    [TestMethod]
    public void Compile_ShouldSucceed_WithConfigDefaultType()
    {
        var serviceProvider = ServiceProvider.GetServiceProvider();
        var expression = Xs.Parse(
            """
            config::hello;
            """ );

        var lambda = Lambda<Func<string>>( expression );

        var compiled = lambda.Compile( serviceProvider );
        var result = compiled();

        Assert.AreEqual( "Hello, World!", result );
    }

    [TestMethod]
    public void Compile_ShouldSucceed_WithConfigWithType()
    {
        var serviceProvider = ServiceProvider.GetServiceProvider();
        var expression = Xs.Parse(
            """
            config<int>::number;
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var compiled = lambda.Compile( serviceProvider );
        var result = compiled();

        Assert.AreEqual( 10, result );
    }

    [TestMethod]
    public void Compile_ShouldSucceed_WithConfigNestedKeys()
    {
        var serviceProvider = ServiceProvider.GetServiceProvider();
        var expression = Xs.Parse(
            """
            config<bool>::connections.sql.secure;
            """ );

        var lambda = Lambda<Func<bool>>( expression );

        var compiled = lambda.Compile( serviceProvider );
        var result = compiled();

        Assert.IsTrue( result );
    }
}
