using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

[TestClass]
public class ConfigurationTests
{
    private const string First = """
        {
            // As in many appsettings.json files
            "name": "first",
            "Api": { "Url": "http://first", "Retries": 3 },
            "Hosts": [ "a", "b" ],
        }
        """;

    private const string Second = """{ "Api": { "Url": "http://second" } }""";

    private static JsonObject With( params string[] files ) => new() { ["configuration"] = new JsonArray( [.. files.Select( file => (JsonNode) file )] ) };

    // The files are next to the script, which is the folder to run in

    private static async Task<DebugClient> Start( string script, int[] breakpoints = null, JsonObject settings = null )
    {
        var client = new DebugClient( script );

        await File.WriteAllTextAsync( Path.Combine( client.Folder, "first.json" ), First );
        await File.WriteAllTextAsync( Path.Combine( client.Folder, "second.json" ), Second );

        await client.Launch( settings ?? With( "first.json", "second.json" ) );

        if ( breakpoints != null )
            await client.SetBreakpoints( breakpoints );

        await client.Request( "configurationDone" );
        return client;
    }

    [TestMethod]
    [DataRow( "config::name;", "first" )]
    [DataRow( "config::Api.Url;", "http://second" )] // the later file wins
    [DataRow( "config<int>::Api.Retries + 1;", "4" )] // and leaves the rest
    [DataRow( "var f = () => config::name; f();", "first" )]
    [DataRow( "async { await Task.Delay( 1 ); config::name; };", "first" )]
    [DataRow( "inject<Microsoft.Extensions.Configuration.IConfiguration>[\"Hosts:1\"];", "b" )]
    public async Task Config_ShouldComeFromTheFiles( string script, string expected )
    {
        await using var client = await Start( script );

        Assert.AreEqual( 0, await client.WaitForEnd(), client.Output( "stderr" ) );
        Assert.AreEqual( $"Result: {expected}\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Config_ShouldWork_WithoutDebugging()
    {
        var settings = With( "first.json" );
        settings["noDebug"] = true;

        await using var client = await Start( "config::Api.Url;", settings: settings );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: http://first\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Config_ShouldComeFromAFullPath()
    {
        await using var other = new DebugClient( "" );
        var file = Path.Combine( other.Folder, "other.json" );
        await File.WriteAllTextAsync( file, """{ "name": "other" }""" );

        await using var client = await Start( "config::name;", settings: With( file ) );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: other\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Watch_ShouldReadTheConfig()
    {
        await using var client = await Start( "var x = 1;\nx;", [2] );
        await client.WaitForStop( "breakpoint" );

        Assert.AreEqual( "\"http://second\"", await client.Evaluate( "config::Api.Url" ) );
        Assert.AreEqual( "4", await client.Evaluate( "x + config<int>::Api.Retries" ) );
    }

    [TestMethod]
    public async Task Watch_ShouldNameTheSetting()
    {
        await using var client = await DebugClient.Start( "var x = 1;\nx;", [2] );
        await client.WaitForStop( "breakpoint" );

        Assert.Contains( "\"configuration\"", await client.EvaluateError( "config::name" ) );
        Assert.Contains( "\"services\"", await client.EvaluateError( "inject<IDisposable>" ) );
    }

    [TestMethod]
    [DataRow( """[ "missing.json" ]""", "The configuration 'missing.json' can't be read." )]
    [DataRow( """[ "script.xs" ]""", "The configuration 'script.xs' can't be read." )]
    [DataRow( "\"first.json\"", "The 'configuration' has to be a list of files." )]
    public async Task Launch_ShouldRefuse_WhenAFileIsWrong( string files, string expected )
    {
        await using var client = new DebugClient( "config::name;" );
        await client.Request( "initialize" );

        var error = await client.RequestError( "launch", new JsonObject { ["program"] = client.Program, ["configuration"] = JsonNode.Parse( files ) } );
        Assert.Contains( expected, error );
    }
}
