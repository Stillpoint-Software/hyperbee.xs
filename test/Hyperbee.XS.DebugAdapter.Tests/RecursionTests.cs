namespace Hyperbee.XS.DebugAdapter.Tests;

/// <summary>
/// Functions that call themselves often, or without end.
/// </summary>
[TestClass]
public class RecursionTests
{
    [TestMethod]
    public async Task Recursion_ShouldSayWhatIsWrong_WhenItHasNoEnd()
    {
        await using var client = await DebugClient.Start( "int f( int n )\n{\n    return f( n + 1 ) + 1;\n}\nf( 1 );" );

        Assert.AreEqual( 1, await client.WaitForEnd() );

        var lines = client.Output( "stderr" ).TrimEnd().Split( '\n' );

        Assert.MatchesRegex( @"^System\.InsufficientExecutionStackException: The function 'f' was called too deep, inside \d+ other calls\. A function that calls itself needs an end\.$", lines[0] );
        Assert.AreEqual( $"   at f in {client.Program}:3:5", lines[1] );
        Assert.MatchesRegex( @"^   \.\.\. \d+ more calls$", lines[^2] );
        Assert.AreEqual( $"   at (script) in {client.Program}:5:1", lines[^1] );
        Assert.IsLessThan( 30, lines.Length );
    }

    [TestMethod]
    public async Task Recursion_ShouldBeAnErrorThatAScriptCanCatch()
    {
        await using var client = await DebugClient.Start( "int f( int n ) { return f( n + 1 ) + 1; }\nvar r = 0;\ntry { r = f( 1 ); } catch ( InsufficientExecutionStackException e ) { r = 5; }\nr;" );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 5\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Recursion_ShouldEndAWatch_AndNotTheScript()
    {
        await using var client = await DebugClient.Start( "int f( int n ) { return f( n + 1 ) + 1; }\nvar x = 1;\nx;", [3] );
        await client.WaitForStop();

        Assert.Contains( "The function 'f' was called too deep", await client.EvaluateError( "f( 1 )" ) );
        Assert.AreEqual( "2", await client.Evaluate( "x + 1" ) );

        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
    }

    [TestMethod]
    [DataRow( "var s = \"a\";\n@;", "s", ".Trim()", "a" )]
    [DataRow( "var n = 1;\nvar f = () => @;\nf();", "n", " + n", "10001" )]
    public async Task Script_ShouldRun_WhenAnExpressionIsLong( string script, string first, string more, string result )
    {
        await using var client = await DebugClient.Start( script.Replace( "@", first + string.Concat( Enumerable.Repeat( more, 10_000 ) ) ) );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( $"Result: {result}\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Recursion_ShouldWork_WhenItIsDeepAndEnds()
    {
        await using var client = await DebugClient.Start( "int f( int n )\n{\n    if ( n == 0 ) { return 0; }\n    return f( n - 1 ) + 1;\n}\nf( 20000 );" );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 20000\n", client.Output( "console" ) );
    }
}
