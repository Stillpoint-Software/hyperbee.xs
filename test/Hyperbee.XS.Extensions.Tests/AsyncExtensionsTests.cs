using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class AsyncParseExtensionTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    public async Task Compile_ShouldSucceed_WithAsyncBlock()
    {
        var expression = Xs.Parse(
            """
            async {
                await Task.FromResult( 42 );
            }
            """ );

        var lambda = Lambda<Func<Task<int>>>( expression );

        var compiled = lambda.Compile();
        var result = await compiled();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    public async Task Compile_ShouldSucceed_WithAsyncBlockAwait()
    {
        var expression = Xs.Parse(
            """
            async {
                var asyncBlock = async {
                    await Task.FromResult( 42 );
                };

                await asyncBlock;
            }
            """ );

        var lambda = Lambda<Func<Task<int>>>( expression );

        var compiled = lambda.Compile();
        var result = await compiled();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    public void Compile_ShouldSucceed_WithAsyncBlockGetAwaiter()
    {
        var expression = Xs.Parse(
            """
            var asyncBlock = async {
                await Task.FromResult( 42 );
            };

            await asyncBlock;
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var compiled = lambda.Compile();
        var result = compiled();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    public async Task Compile_ShouldSucceed_WithAsyncBlockAwaitVariable()
    {
        var expression = Xs.Parse(
            """
            async {
                var taskVar = Task.FromResult( 40 );
                var asyncBlock = async {
                    var x = 0;
                    var result = await taskVar;
                    x++;
                    result + ++x;
                };

                await asyncBlock;
            }
            """ );

        var lambda = Lambda<Func<Task<int>>>( expression );

        var compiled = lambda.Compile();
        var result = await compiled();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    public async Task Compile_ShouldSucceed_WithAsyncBlockLambda()
    {
        var expression = Xs.Parse(
            """
            async {
                var myLambda = () => {
                    async {
                        await Task.FromResult( 42 );
                    }
                };
                await myLambda();
            }
            """ );

        var lambda = Lambda<Func<Task<int>>>( expression );

        var compiled = lambda.Compile();
        var result = await compiled();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    public void Compile_ShouldSucceed_WithGetAwaiter()
    {
        var expression = Xs.Parse(
            """
            await Task.FromResult( 42 ); // GetAwaiter().GetResult();
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var compiled = lambda.Compile();
        var result = compiled();

        Assert.AreEqual( 42, result );
    }

    // Return

    [TestMethod]
    [DataRow( "if ( true ) { return 7; } 0;", 7 )]
    [DataRow( "if ( false ) { return 7; } 5;", 5 )]
    [DataRow( "await Task.Delay( 1 ); if ( true ) { return 7; } 0;", 7 )]
    [DataRow( "await Task.Delay( 1 ); if ( false ) { return 7; } 5;", 5 )]
    [DataRow( "if ( false ) { return 7; } await Task.FromResult( 5 );", 5 )]
    [DataRow( "await Task.Delay( 1 ); return 7;", 7 )]
    [DataRow( "return await Task.FromResult( 7 );", 7 )]
    [DataRow( "if ( true ) { return await Task.FromResult( 7 ); } return 0;", 7 )]
    public async Task Return_ShouldEndTheBlock( string body, int expected )
    {
        Assert.AreEqual( expected, await Run<Task<int>>( $"async {{ await Task.Delay( 1 ); {body} }}" ) );
    }

    [TestMethod]
    public async Task Return_ShouldEndTheBlock_WithoutAValue()
    {
        await Run<Task>( "async { await Task.Delay( 1 ); if ( true ) { return; } throw new InvalidOperationException( \"not skipped\" ); }" );
    }

    [TestMethod]
    public async Task Return_ShouldEndOnlyTheBlockItIsIn()
    {
        const string script =
            """
            async {
                var inner = async {
                    await Task.Delay( 1 );
                    if ( true ) { return "seven"; }
                    "none";
                };
                var text = await inner;
                if ( text == "seven" ) { return 7; }
                0;
            }
            """;

        Assert.AreEqual( 7, await Run<Task<int>>( script ) );
    }

    [TestMethod]
    public void Return_ShouldNotEndTheScriptAroundTheBlock()
    {
        const string script =
            """
            var task = async { await Task.Delay( 1 ); if ( true ) { return 7; } 0; };
            var text = "after";
            if ( (await task) == 7 ) { return text; }
            return "wrong";
            """;

        Assert.AreEqual( "after", Run<string>( script ) );
    }

    [TestMethod]
    public async Task Return_ShouldEndTheBlock_InsideALambda()
    {
        Assert.AreEqual( 8, await Run<Task<int>>( "var add = ( int x ) => async { await Task.Delay( 1 ); if ( x > 0 ) { return x + 1; } 0; }; add( 7 );" ) );
    }

    [TestMethod]
    public void Return_ShouldThrow_WhenTheTypesDiffer()
    {
        var ex = Assert.Throws<InvalidOperationException>( () => Xs.Parse( "async { await Task.Delay( 1 ); if ( true ) { return 7; } \"text\"; }" ) );

        StringAssert.Contains( ex.Message, "Mismatched return types" );
    }

    [TestMethod]
    public async Task Goto_ShouldUseTheBlocksOwnLabels()
    {
        const string script =
            """
            var task = async { await Task.Delay( 1 ); goto done; throw new InvalidOperationException( "not skipped" ); done: 7; };
            goto done;
            throw new InvalidOperationException( "not skipped" );
            done:
            task;
            """;

        Assert.AreEqual( 7, await Run<Task<int>>( script ) );
    }

    // Cleanup

    [TestMethod]
    [DataRow( "return 7;", 7 )]
    [DataRow( "goto done;", 0 )]
    [DataRow( "return await Task.FromResult( 7 );", 7 )]
    public async Task Jump_ShouldDispose_OutOfAUsing( string jump, int expected )
    {
        var log = new List<string>();
        AsyncResource.Log.Value = log;

        var result = await Run<Task<int>>(
            $$"""
            async {
                using ( var resource = new AsyncResource() ) {
                    await Task.Delay( 1 );
                    if ( true ) { {{jump}} }
                }
                AsyncResource.Write( "skipped" );
                done:
                if ( false ) { return 1; }
                0;
            }
            """ );

        Assert.AreEqual( expected, result );
        Assert.AreEqual( "disposed", string.Join( ' ', log ) );
    }

    [TestMethod]
    [DataRow( "break" )]
    [DataRow( "continue" )]
    public async Task LoopJump_ShouldDispose_OutOfAUsing( string jump )
    {
        var log = new List<string>();
        AsyncResource.Log.Value = log;

        await Run<Task<int>>(
            $$"""
            async {
                foreach ( var item in new int[] { 1, 2 } ) {
                    using ( var resource = new AsyncResource() ) {
                        await Task.Delay( 1 );
                        {{jump}};
                    }
                    AsyncResource.Write( "skipped" );
                }
                0;
            }
            """ );

        Assert.AreEqual( jump == "break" ? "disposed" : "disposed disposed", string.Join( ' ', log ) );
    }

    private static T Run<T>( string script ) => Lambda<Func<T>>( Xs.Parse( script ) ).Compile()();
}

public sealed class AsyncResource : IDisposable
{
    public static AsyncLocal<List<string>> Log { get; } = new();

    public static void Write( string text ) => Log.Value!.Add( text );

    public void Dispose() => Write( "disposed" );
}
