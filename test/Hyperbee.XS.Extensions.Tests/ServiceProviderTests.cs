using System.Linq.Expressions;
using System.Net;
using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core.Writer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

// One parsed script can be compiled for more than one service provider, and each delegate uses its own

[TestClass]
public class ServiceProviderTests
{
    private const string Service = "inject<ITestService>.DoSomething()";

    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "config::name;" )]
    [DataRow( "config<string>::name;" )]
    [DataRow( "( inject<ITestService>::key ).DoSomething();" )]
    [DataRow( "var s = inject<ITestService>; s.DoSomething();" )]
    [DataRow( Service + ";" )]

    // Functions
    [DataRow( "var f = () => " + Service + "; f();" )]
    [DataRow( "var f = () => { return () => config::name; }; f()();" )]
    [DataRow( "string F() => " + Service + "; F();" )]
    [DataRow( "string F( int n ) { if ( n > 0 ) { return F( n - 1 ); } return config::name; } F( 2 );" )]
    [DataRow( "string F() => G(); string G() => config::name; F();" )]
    [DataRow( "string F( string s = \"\" ) => s + config::name; F();" )]
    [DataRow( "new[] { 1 }.Select( x => config::name ).First();" )]
    [DataRow( "void F( ref string s ) { s = config::name; } var t = \"\"; F( ref t ); t;" )]

    // Blocks that become a state machine
    [DataRow( "async { config::name; }.Result;" )]
    [DataRow( "async { await Task.Delay( 1 ); " + Service + "; }.Result;" )]
    [DataRow( "async { var f = async { await Task.Delay( 1 ); config::name; }; await f; }.Result;" )]
    [DataRow( "async { var f = () => config::name; await Task.Delay( 1 ); f(); }.Result;" )]
    [DataRow( "async { string F() => config::name; await Task.Delay( 1 ); F(); }.Result;" )]
    [DataRow( "async { await Task.FromResult( config::name ); }.Result;" )]
    [DataRow( "enumerable { yield config::name; }.First();" )]
    [DataRow( "enumerable { yield \"\"; yield " + Service + "; }.Last();" )]

    // Loops and statements
    [DataRow( "var t = \"\"; foreach ( var x in new[] { 1 } ) { t += config::name; } t;" )]
    [DataRow( "var t = \"\"; foreach ( var c in ( config::name ).AsSpan() ) { t += c; } t;" )]
    [DataRow( "var t = \"\"; foreach ( var x in new[] { 1 }.AsSpan() ) { t += config::name; } t;" )]
    [DataRow( "var t = \"\"; for ( var i = 0; i < 1; i++ ) { t += config::name; } t;" )]
    [DataRow( "var t = \"\"; while ( t == \"\" ) { t = config::name; } t;" )]
    [DataRow( "var t = \"\"; loop { t = config::name; break; } t;" )]
    [DataRow( "using ( var m = new MemoryStream() ) { config::name; }" )]
    [DataRow( "using var m = new MemoryStream(); config::name;" )]
    [DataRow( "try { throw new Exception( config::name ); } catch ( Exception e ) { e.Message; }" )]
    [DataRow( "var o = new object(); lock ( o ) { config::name; }" )]
    [DataRow( "if ( config::name != null ) { config::name; } else { \"\"; }" )]
    [DataRow( "switch ( 1 ) { case 1: config::name; default: \"\"; }" )]

    // Values
    [DataRow( "$\"{config::name}\";" )]
    [DataRow( "`{config::name}`;" )]
    [DataRow( "\"\" + config::name;" )]
    [DataRow( "( config::name, 1 ).Item1;" )]
    [DataRow( "var ( a, b ) = ( config::name, 1 ); a;" )]
    [DataRow( "string a; int b; ( a, b ) = ( config::name, 1 ); a;" )]
    [DataRow( "[config::name][0];" )]
    [DataRow( "string[] a = [.. new[] { config::name }]; a[^1];" )]
    [DataRow( "new { Name = config::name }.Name;" )]
    [DataRow( "( new { Name = \"\", Id = 1 } with { Name = config::name } ).Name;" )]
    [DataRow( "new TestService { Extra = config::name }.Extra;" )]
    [DataRow( "new List<string> { config::name }[0];" )]
    [DataRow( "1 switch { 1 => config::name, _ => \"\" };" )]
    [DataRow( "config::name is string s ? s : \"\";" )]
    [DataRow( "string n = null; n ??= config::name; n;" )]
    [DataRow( "( regex config::name::/./ )[0].Value;" )]
    [DataRow( "json<string> ( \"\\\"\" + config::name + \"\\\"\" );" )]
    public void Script_ShouldUseTheProviderItIsCompiledWith( string script )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        foreach ( var lambda in new[] { Lambda<Func<string>>( tree ), Lambda<Func<string>>( Xs.Parse( script, new XsDebugger { Handler = _ => { } } ) ) } )
            AssertProviders( lambda, canInterpret: !script.Contains( "AsSpan" ) ); // .NET's interpreter can't run a span

        Assert.AreEqual( text, tree.ToXS( WriterConfig ) );
    }

    [TestMethod]
    public void Script_ShouldUseItsProvider_WhenItIsInterruptible()
    {
        const string script = "var t = \"\"; while ( t == \"\" ) { var f = () => config::name; t = f(); } t;";
        var lambda = Xs.ParseLambda<Func<CancellationToken, string>>( script, ["cancel"], new XsCompileOptions { Interruptible = true } );

        var a = lambda.Compile( CreateProvider( "a" ) );
        var b = lambda.Compile( CreateProvider( "b" ) );

        Assert.AreEqual( "a", a( default ) );
        Assert.AreEqual( "b", b( default ) );
        Assert.ThrowsExactly<OperationCanceledException>( () => a( new CancellationToken( true ) ) );
    }

    [TestMethod]
    public async Task Fetch_ShouldUseTheProviderItIsCompiledWith()
    {
        var lambda = Lambda<Func<Task<string>>>( Xs.Parse( "async { var r = await fetch( \"Test\", \"/api\" ); await r.Content.ReadAsStringAsync(); }" ) );

        var a = lambda.Compile( CreateProvider( "a" ) );
        var b = lambda.Compile( CreateProvider( "b" ) );

        Assert.AreEqual( "a", await a() );
        Assert.AreEqual( "b", await b() );
        Assert.AreEqual( "a", await a() );
    }

    // The services of a web request come from a scope, and .NET's class for that is not public

    [TestMethod]
    [DataRow( "config::name;" )]
    [DataRow( Service + ";" )]
    [DataRow( "( inject<ITestService>::key ).DoSomething();" )]
    [DataRow( "var f = () => " + Service + "; f();" )]
    [DataRow( "string F() => " + Service + "; F();" )]
    [DataRow( "async { config::name; }.Result;" )]
    [DataRow( "async { await Task.Delay( 1 ); config::name; }.Result;" )]
    [DataRow( "enumerable { yield config::name; }.First();" )]
    [DataRow( "async { " + Service + "; }.Result;" )]
    [DataRow( "async { await Task.Delay( 1 ); " + Service + "; }.Result;" )]
    [DataRow( "async { await Task.Delay( 1 ); ( inject<ITestService>::key ).DoSomething(); }.Result;" )]
    [DataRow( "async { var f = async { await Task.Delay( 1 ); " + Service + "; }; await f; }.Result;" )]
    [DataRow( "async { var f = () => " + Service + "; await Task.Delay( 1 ); f(); }.Result;" )]
    [DataRow( "enumerable { yield " + Service + "; }.First();" )]
    [DataRow( "enumerable { yield \"\"; yield " + Service + "; }.Last();" )]
    [DataRow( "async { var r = await fetch( \"Test\", \"/api\" ); await r.Content.ReadAsStringAsync(); }.Result;" )]
    [DataRow( "async { await ( await fetch( \"Test\", \"/api\" ) ).Content.ReadAsStringAsync(); }.Result;" )]
    [DataRow( "async { await Task.Delay( 1 ); await ( await fetch( \"Test\", \"/api\" ) ).Content.ReadAsStringAsync(); }.Result;" )]
    [DataRow( "async { var f = async { await ( await fetch( \"Test\", \"/api\" ) ).Content.ReadAsStringAsync(); }; await f; }.Result;" )]
    [DataRow( "enumerable { yield ( fetch( \"Test\", \"/api\" ) ).Result.Content.ReadAsStringAsync().Result; }.First();" )]
    [DataRow( "enumerable { yield \"\"; yield ( fetch( \"Test\", \"/api\" ) ).Result.Content.ReadAsStringAsync().Result; }.Last();" )]
    public void Script_ShouldUseTheProviderOfAScope( string script )
    {
        using var first = CreateProvider( "a" ).CreateScope();
        using var second = CreateProvider( "b" ).CreateScope();

        Assert.IsFalse( first.ServiceProvider.GetType().IsVisible );

        foreach ( var compiler in new IExpressionCompiler[] { SystemExpressionCompiler.Instance, HyperbeeExpressionCompiler.Instance } )
        {
            var lambda = Lambda<Func<string>>( Xs.Parse( script ) );

            var a = lambda.Compile( first.ServiceProvider, compiler );
            var b = lambda.Compile( second.ServiceProvider, compiler );

            Assert.AreEqual( "a", a(), compiler.GetType().Name );
            Assert.AreEqual( "b", b(), compiler.GetType().Name );
        }
    }

    // One provider, two scopes: each has its own instance of a scoped service

    [TestMethod]
    [DataRow( "inject<ScopedService>;" )]
    [DataRow( "async { inject<ScopedService>; }.Result;" )]
    [DataRow( "async { await Task.Delay( 1 ); inject<ScopedService>; }.Result;" )]
    [DataRow( "async { var f = () => inject<ScopedService>; await Task.Delay( 1 ); f(); }.Result;" )]
    [DataRow( "enumerable { yield inject<ScopedService>; }.First();" )]
    public void Script_ShouldGetTheServiceOfItsScope( string script )
    {
        var services = new ServiceCollection();
        services.AddScoped<ScopedService>();

        using var provider = services.BuildServiceProvider( validateScopes: true );
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        foreach ( var compiler in new IExpressionCompiler[] { SystemExpressionCompiler.Instance, HyperbeeExpressionCompiler.Instance } )
        {
            var lambda = Lambda<Func<ScopedService>>( Xs.Parse( script ) );

            var a = lambda.Compile( first.ServiceProvider, compiler );
            var b = lambda.Compile( second.ServiceProvider, compiler );

            Assert.AreSame( first.ServiceProvider.GetRequiredService<ScopedService>(), a(), compiler.GetType().Name );
            Assert.AreSame( second.ServiceProvider.GetRequiredService<ScopedService>(), b(), compiler.GetType().Name );
        }
    }

    private static void AssertProviders( Expression<Func<string>> lambda, bool canInterpret )
    {
        foreach ( var interpret in canInterpret ? new[] { false, true } : [false] )
        {
            var a = lambda.Compile( CreateProvider( "a" ), interpret );
            var b = lambda.Compile( CreateProvider( "b" ), interpret );

            Assert.AreEqual( "a", a() );
            Assert.AreEqual( "b", b() );
            Assert.AreEqual( "a", a() );
        }

        // The compiler of Hyperbee needs no other code

        foreach ( var compiler in new IExpressionCompiler[] { HyperbeeExpressionCompiler.Instance, SystemExpressionCompiler.Instance } )
        {
            var a = lambda.Compile( CreateProvider( "a" ), compiler );
            var b = lambda.Compile( CreateProvider( "b" ), compiler );

            Assert.AreEqual( "a", a() );
            Assert.AreEqual( "b", b() );
            Assert.AreEqual( "a", a() );
        }
    }

    private static IServiceProvider CreateProvider( string name )
    {
        var services = new ServiceCollection();

        services.AddSingleton<IConfiguration>( new ConfigurationBuilder().AddInMemoryCollection( new Dictionary<string, string> { ["name"] = name } ).Build() );
        services.AddSingleton<ITestService>( new NamedService( name ) );
        services.AddKeyedSingleton<ITestService>( "key", new NamedService( name ) );
        services.AddHttpClient( "Test", client => client.BaseAddress = new Uri( "https://example.com" ) ).ConfigurePrimaryHttpMessageHandler( () => new NameHandler( name ) );

        return services.BuildServiceProvider();
    }

    private sealed class NamedService( string name ) : ITestService
    {
        public string DoSomething() => name;
    }

    private sealed class NameHandler( string name ) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancellationToken ) =>
            Task.FromResult( new HttpResponseMessage( HttpStatusCode.OK ) { Content = new StringContent( name ) } );
    }
}

public sealed class ScopedService;
