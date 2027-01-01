using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hyperbee.Expressions;
using Hyperbee.Xs.Extensions;
using Hyperbee.Xs.Extensions.Lab;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Turns a script into C# and into XS, reads each back, and expects the result of the original.
/// </summary>
[TestClass]
public class WriterRoundTripTests
{
    private static readonly IParseExtension[] Extensions =
        [.. XsExtensions.Extensions(), new FetchParseExtension(), new JsonParseExtension(), new RegexParseExtension()];

    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create(
        typeof( object ).Assembly, typeof( Enumerable ).Assembly, typeof( HttpClient ).Assembly,
        typeof( JsonElement ).Assembly, typeof( Regex ).Assembly, typeof( WriterRoundTripTests ).Assembly ) )
    {
        Extensions = [.. Extensions]
    } );

    private static readonly ExpressionVisitorConfig CSharpConfig = new( Writers: [.. Extensions.OfType<IExpressionWriter>()] );
    private static readonly XsVisitorConfig XsConfig = new( "  ", [.. Extensions.OfType<IXsWriter>()] );

    [TestMethod]

    // A variable that reuses a name
    [DataRow( "var x = 1; { var x = 2; x = 5; } x;" )]
    [DataRow( "var x = 1; var y = 0; { var x = 2; y = x; } y * 10 + x;" )]
    [DataRow( "var x = 1; var x1 = 7; { var x = 2; x1 = x; } x * 10 + x1;" )]
    [DataRow( "var x = 1; var s = \"\"; { var x = 2; s = `{x}`; } s;" )]
    [DataRow( "var x = 1; var s = \"\"; { var x = 2; x = 3; s = `a{x}b`; } `{s} {x}`;" )]
    [DataRow( "var x = 1; var f = ( int x ) => x + 1; f( 5 ) + x;" )]
    [DataRow( "var x = 1; var f = ( int x ) => { var x = 9; x; }; f( 5 ) + x;" )]
    [DataRow( "var f = ( int x ) => x + 1; var g = ( int x ) => x + 2; f( 1 ) + g( 1 );" )]
    [DataRow( "var i = 100; var t = 0; for ( var i = 0; i < 3; i++ ) { t += i; } t + i;" )]
    [DataRow( "var item = 100; var t = 0; foreach ( var item in new int[] { 1, 2 } ) { t += item; } t + item;" )]
    [DataRow( "var e = 1; var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) { r = e.Message.Length; } r + e;" )]
    [DataRow( "try { throw new Exception( \"a\" ); } catch ( Exception ) { 5; }" )]

    [DataRow( "try { throw new Exception( \"a\" ); } catch { 5; }" )]
    [DataRow( "try { throw new Exception( \"abc\" ); } catch ( Exception e ) when ( e.Message == \"x\" ) { 1; } catch ( Exception e ) when ( e.Message.Length == 3 ) { 2; }" )]
    [DataRow( "var r = 0; try { throw new Exception( \"12\" ); } catch ( Exception e ) when ( int.TryParse( e.Message, out var n ) ) { r = n; } r;" )]
    [DataRow( "async { var r = 0; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( e.Message == \"a\" ) { r = await Task.FromResult( 5 ); } r; };" )]

    // Loops that jump
    [DataRow( "var i = 0; var t = 0; for ( i = 1; i < 5; i++ ) { t += i; } t;" )]
    [DataRow( "var i = 0; for ( ; ; ) { i++; if ( i == 5 ) break; } i;" )]
    [DataRow( "var i = 0; for ( ; i < 5; ) { i++; } i;" )]
    [DataRow( "var t = 0; for ( var i = 0; ; i++ ) { if ( i == 4 ) break; t += i; } t;" )]
    [DataRow( "var x = 0; while ( true ) { x++; if ( x == 5 ) { break; } } x;" )]
    [DataRow( "var x = 0; var t = 0; while ( x < 5 ) { x++; if ( x == 2 ) { continue; } t += x; } t;" )]
    [DataRow( "var t = 0; for ( var i = 0; i < 9; i++ ) { if ( i == 1 ) { continue; } if ( i == 5 ) { break; } t += i; } t;" )]
    [DataRow( "var t = 0; foreach ( var i in new int[] { 1, 2, 3, 4 } ) { if ( i == 1 ) { continue; } if ( i == 4 ) { break; } t += i; } t;" )]
    [DataRow( "var t = 0; for ( var i = 0; i < 3; i++ ) { var j = 0; while ( true ) { j++; if ( j == 3 ) { break; } t++; } } t;" )]

    // Text
    [DataRow( "\"a\" + \"b\";" )]
    [DataRow( "\"a\" + 1 + 2;" )]
    [DataRow( "1 + 2 + \"a\";" )]
    [DataRow( "\"a\" + ( 1 + 2 );" )]
    [DataRow( "var s = \"a\"; s += \"b\"; s += 1; s;" )]
    [DataRow( "var n = 0; var a = new string[] { null as string }; a[n++] ??= \"q\"; a[0] + n;" )]
    [DataRow( "`{ \"a\" + 1 }b`;" )]
    [DataRow( "new Guid().ToString();" )]
    [DataRow( "var a = new int[] { 1 }; for ( var i = 0; i < 3; i++ ) { a[0]++; } a[0];" )]
    [DataRow( "var a = new int[] { 0 }; while ( a[0]++ < 3 ) { } a[0];" )]
    [DataRow( "var x = 5; while ( --x > 2 ) { } x;" )]
    [DataRow( "async { var a = new int[] { 1 }; a[0]++; a[0] += await Task.FromResult( 1 ); a[0]--; a[0]; };" )]
    [DataRow( "async { var s = \"a\"; s += await Task.FromResult( 1 ); s + \"b\"; };" )]
    [DataRow( "`hello`;" )]
    [DataRow( "var x = 5; `{x} and {x}`;" )]
    [DataRow( "var x = 5; `{x + 1,4:D2} {{x}} {( x > 3 ? \"high\" : \"low\" )}\\t\\\\`;" )]
    [DataRow( "`{{x}} \\` \\\"`;" )]

    // Async and enumerable
    [DataRow( "async { 7; };" )]
    [DataRow( "async { var x = 7; x + 1; };" )]
    [DataRow( "async { var x = await Task.FromResult( 7 ); x + 1; };" )]
    [DataRow( "async { var x = 0; for ( var i = 0; i < 5; i++ ) { if ( i == 3 ) { break; } x += await Task.FromResult( i ); } x; };" )]
    [DataRow( "enumerable { yield 1; yield 2; };" )]

    // Spans
    [DataRow( "var s = new[] { 1, 2, 3 }.AsSpan(); s[0] = 5; s[^1] += 2; s[0] * 10 + s[2];" )]
    [DataRow( "var t = 0; foreach ( var x in new[] { 1, 2, 3 }.AsSpan() ) { if ( x == 2 ) { continue; } t += x; } t;" )]
    [DataRow( "ReadOnlySpan<char> s = \"abc\"; s is ['a', .. var rest] ? rest.Length : 0;" )]

    // Json and regex
    [DataRow( "json<int> \"5\";" )]
    [DataRow( "json<List<int>> \"[1,2]\";" )]
    [DataRow( "(json \"[1,2]\").GetArrayLength();" )]
    [DataRow( "json \"[1,2]\"::/$[0]/;" )]
    [DataRow( "json<JsonElement> \"{}\"::/$.a/;" )]
    [DataRow( "regex \"a1b2\"::/b/;" )]
    [DataRow( "regex \"a1b2\"::/\\\\d/;" )]
    [DataRow( "regex \"a/b\"::/a\\u002fb/;" )]
    [DataRow( "(regex \"a1b2\"::/b/).Count;" )]
    public async Task Script_ShouldGiveTheSameResult( string script )
    {
        var tree = Xs.Parse( script );
        var expected = await Run( tree );

        var xs = tree.ToXS( XsConfig );
        Assert.AreEqual( expected, await Run( ParseBack( xs ) ), $"As XS:\n{xs}" );

        var code = tree.ToExpressionString( CSharpConfig );
        Assert.AreEqual( expected, await Run( await Compile( code ) ), $"As C#:\n{code}" );
    }

    [TestMethod]
    [DataRow( "fetch( \"a\", \"/b\" );", "GET", false, false )]
    [DataRow( "fetch( \"a\", \"/b\", new HttpMethod( \"PUT\" ) );", "PUT", false, false )]
    [DataRow( "fetch( \"a\", \"/b\", new HttpMethod( \"PUT\" ), new StringContent( \"c\" ) );", "PUT", true, false )]
    [DataRow( "fetch( \"a\", \"/b\", new HttpMethod( \"PUT\" ), new StringContent( \"c\" ), new Dictionary<string, string>() );", "PUT", true, true )]
    public async Task Fetch_ShouldKeepEveryArgument( string script, string method, bool hasContent, bool hasHeaders )
    {
        var tree = Xs.Parse( script );

        Check( tree );
        Check( ParseBack( tree.ToXS( XsConfig ) ) );
        Check( await Compile( tree.ToExpressionString( CSharpConfig ) ) );

        void Check( Expression expression )
        {
            while ( expression is BlockExpression block )
                expression = block.Expressions[^1];

            var fetch = Assert.IsInstanceOfType<Hyperbee.Expressions.Lab.FetchExpression>( expression );

            Assert.AreEqual( "a", ((ConstantExpression) fetch.ClientName).Value );
            Assert.AreEqual( "/b", ((ConstantExpression) fetch.Url).Value );
            Assert.AreEqual( method, Lambda<Func<HttpMethod>>( fetch.Method ).Compile()().Method );
            Assert.AreEqual( hasContent, fetch.Content != null );
            Assert.AreEqual( hasHeaders, fetch.Headers != null );
        }
    }

    [TestMethod]
    public async Task Fetch_ShouldWriteNull_ForContentThatIsNotThere()
    {
        var headers = New( typeof( Dictionary<string, string> ) );
        var tree = Hyperbee.Expressions.Lab.ExpressionExtensions.Fetch(
            Constant( "a" ), Constant( "/b" ), Property( null, typeof( HttpMethod ), "Put" ), null, headers );

        var result = (Hyperbee.Expressions.Lab.FetchExpression) await Compile( tree.ToExpressionString( CSharpConfig ) );

        Assert.IsNull( result.Content );
        Assert.IsNotNull( result.Headers );
        StringAssert.Contains( tree.ToXS( XsConfig ), "HttpMethod.Put, null, new Dictionary" );
    }

#if !NETSTANDARD_ASSET // package support, and the writers with it, is not in that build
    [TestMethod]
    [DataRow( "source \"https://example.com/index.json\"" )]
    [DataRow( "package Some.Package:1.0" )]
    public async Task Directive_ShouldBeWritten( string directive )
    {
        var result = await Compile( XsExpressionExtensions.Directive( directive ).ToExpressionString( CSharpConfig ) );

        Assert.AreEqual( directive, ((DirectiveExpression) result).Directive );
    }
#endif

    [TestMethod]
    [DataRow( null )]
    [DataRow( "key" )]
    [DataRow( "a \"b\" \\c" )]
    public async Task Key_ShouldBeWritten( string key )
    {
        var inject = await Compile( Hyperbee.Expressions.ExpressionExtensions.Inject( typeof( string ), key ).ToExpressionString( CSharpConfig ) );
        Assert.AreEqual( key, ((InjectExpression) inject).Key );

        if ( key == null )
            return;

        var config = await Compile( Hyperbee.Expressions.ExpressionExtensions.ConfigurationValue( typeof( int ), key ).ToExpressionString( CSharpConfig ) );
        Assert.AreEqual( key, ((ConfigurationExpression) config).Key );
    }

    [TestMethod]
    public void Regex_ShouldRefuse_APatternWithNoText()
    {
        var pattern = Variable( typeof( string ), "pattern" );
        var tree = Hyperbee.Xs.Extensions.Lab.ExpressionExtensions.Regex( Constant( "a" ), pattern );

        Assert.ThrowsExactly<NotSupportedException>( () => tree.ToXS( XsConfig ) );
    }

    private static Expression ParseBack( string xs )
    {
        try
        {
            return Xs.Parse( xs );
        }
        catch ( SyntaxException exception )
        {
            throw new AssertFailedException( $"Does not parse: {exception.Message}\n{xs}" );
        }
    }

    private static async Task<Expression> Compile( string code )
    {
        // Not the libraries that other tests load into contexts of their own: their files can be gone

        var options = ScriptOptions.Default.WithReferences( AssemblyLoadContext.Default.Assemblies
            .Where( assembly => !assembly.IsDynamic && assembly.Location.Length > 0 ) );

        try
        {
            return await CSharpScript.EvaluateAsync<Expression>( $"{code}\nreturn (Expression) expression;", options );
        }
        catch ( CompilationErrorException exception )
        {
            throw new AssertFailedException( $"Does not compile: {exception.Message}\n{code}" );
        }
    }

    private static async Task<string> Run( Expression tree )
    {
        return Lambda( tree ).Compile( ServiceProvider.GetServiceProvider() ).DynamicInvoke() switch
        {
            Task<int> task => $"task {await task}",
            string text => text,
            IEnumerable items => $"[{string.Join( ",", items.Cast<object>() )}]",
            var other => other?.ToString()
        };
    }
}
