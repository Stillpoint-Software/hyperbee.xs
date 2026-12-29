using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

[TestClass]
public class ServicesTests
{
    private const string Orders = "SampleHost.Core.IOrders";
    private const string Host = "SampleHost.XsServices.";

    private static readonly string Framework = Path.GetFileName( AppContext.BaseDirectory.TrimEnd( Path.DirectorySeparatorChar ) );

    // The sample applications stay in their own folders, as the one of a user does

    private static string PathOf( string project, string framework = null )
    {
        var folder = AppContext.BaseDirectory.TrimEnd( Path.DirectorySeparatorChar );
        folder = Path.Combine( Path.GetDirectoryName( folder )!, framework ?? Framework ).Replace( "Hyperbee.XS.DebugAdapter.Tests", $"Hyperbee.XS.DebugAdapter.{project}" );

        return Path.Combine( folder, $"Hyperbee.XS.DebugAdapter.{project}.dll" );
    }

    private static JsonObject With( string method, string project = "SampleHost", string framework = null ) => new()
    {
        ["services"] = new JsonObject { ["assembly"] = PathOf( project, framework ), ["method"] = method }
    };

    private static async Task<DebugClient> Start( string script, string method, string configuration = null, int[] breakpoints = null )
    {
        var client = new DebugClient( script );
        var settings = With( Host + method );

        if ( configuration != null )
        {
            await File.WriteAllTextAsync( Path.Combine( client.Folder, "settings.json" ), configuration );
            settings["configuration"] = new JsonArray( "settings.json" );
        }

        await client.Launch( settings );

        if ( breakpoints != null )
            await client.SetBreakpoints( breakpoints );

        await client.Request( "configurationDone" );
        return client;
    }

    private static async Task<string> LaunchError( JsonObject settings, string script = "1;" )
    {
        await using var client = new DebugClient( script );
        settings["program"] = client.Program;

        await client.Request( "initialize" );
        return await client.RequestError( "launch", settings );
    }

    [TestMethod]
    [DataRow( "Configure", null, "plain" )]
    [DataRow( "ConfigureFromSettings", """{ "name": "file" }""", "file" )]
    [DataRow( "ConfigureFromSettings", null, "nothing" )]
    [DataRow( "Create", null, "built" )]
    [DataRow( "CreateFromSettings", """{ "name": "file" }""", "file" )]
    public async Task Inject_ShouldUseTheApplication( string method, string configuration, string expected )
    {
        await using var client = await Start( $"var orders = inject<{Orders}>;\norders.Name + orders.Count( 2 );", method, configuration );

        Assert.AreEqual( 0, await client.WaitForEnd(), client.Output( "stderr" ) );
        Assert.AreEqual( $"Result: {expected}42\n", client.Output( "console" ) );
        Assert.Contains( $"Disposed {expected}.\n", client.Output( "stdout" ) );
    }

    [TestMethod]
    [DataRow( "( inject<" + Orders + ">::other ).Name;", "keyed" )]
    [DataRow( "var f = () => ( inject<" + Orders + "> ).Name; f();", "plain" )]
    [DataRow( "async { await Task.Delay( 1 ); ( inject<" + Orders + "> ).Name; };", "plain" )]
    [DataRow( "enumerable { yield ( inject<" + Orders + "> ).Name; };", "[\"plain\"]" )]
    [DataRow( "inject<" + Orders + "> == inject<" + Orders + ">;", "True" )] // one scope for the script
    [DataRow( "( inject<Microsoft.Extensions.Logging.ILoggerFactory> ).GetType().Name;", "LoggerFactory" )]
    public async Task Inject_ShouldWork( string script, string expected )
    {
        await using var client = await Start( script, "Configure" );

        Assert.AreEqual( 0, await client.WaitForEnd(), client.Output( "stderr" ) );
        Assert.AreEqual( $"Result: {expected}\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Output_ShouldReachTheClient_AndNotTheProtocol()
    {
        await using var client = await Start( "1;", "Configure" );

        await client.WaitForEnd();
        Assert.Contains( "Setting up.\n", client.Output( "stdout" ) );
    }

    [TestMethod]
    public async Task Stop_ShouldShowAndUseTheServices()
    {
        await using var client = await Start( $"var orders = inject<{Orders}>;\norders.Name;", "Configure", """{ "Api": { "Url": "http://a" } }""", [2] );
        await client.WaitForStop( "breakpoint" );

        Assert.AreEqual( "\"plain\"", await client.Evaluate( "orders.Name" ) );
        Assert.AreEqual( "true", await client.Evaluate( $"orders == inject<{Orders}>" ) );
        Assert.AreEqual( "\"http://a\"", await client.Evaluate( "config::Api.Url" ) );
    }

    [TestMethod]
    [DataRow( "Create", null, "host" )] // the configuration of the application
    [DataRow( "Create", """{ "name": "file" }""", "host" )] // which goes before the files
    [DataRow( "Configure", """{ "name": "file" }""", "file" )]
    [DataRow( "CreateFromSettings", """{ "name": "file" }""", "file" )] // its services have none
    public async Task Config_ShouldComeFromTheApplicationFirst( string method, string configuration, string expected )
    {
        await using var client = await Start( "config::name;", method, configuration );

        Assert.AreEqual( 0, await client.WaitForEnd(), client.Output( "stderr" ) );
        Assert.AreEqual( $"Result: {expected}\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Launch_ShouldNameTheSetting_WhenTheServicesHaveNoConfiguration()
    {
        var error = await LaunchError( With( Host + "Configure" ), "config::name;" );
        Assert.Contains( "\"configuration\"", error );
    }

    [TestMethod]
    public async Task Inject_ShouldSayWhichServiceIsMissing()
    {
        await using var client = await Start( "inject<IDisposable>;", "Configure" );

        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.Contains( "System.IDisposable", client.Output( "stderr" ) );
    }

    [TestMethod]
    public async Task Services_ShouldBeDisposed_WhenTheScriptFails()
    {
        await using var client = await Start( $"var orders = inject<{Orders}>;\nthrow new Exception( orders.Name );", "Configure" );

        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.Contains( "Disposed plain.\n", client.Output( "stdout" ) );
    }

    [TestMethod]
    [DataRow( "debug();", true )]
    [DataRow( "loop { }", true )]
    [DataRow( "debug();", false )]
    public async Task Services_ShouldBeDisposed_WhenTheClientStopsTheScript( string end, bool asks )
    {
        await using var client = await Start( $"var orders = inject<{Orders}>;\nConsole.WriteLine( \"ready\" );\n{end}", "Configure" );
        await client.WaitForOutput( "ready\n" );

        // An editor asks for the end, or is gone

        if ( asks )
            await client.Request( "disconnect" );
        else
            client.CloseInput();

        // VS Code ends the process after the answer, so the services come first

        if ( asks )
            Assert.Contains( "Disposed plain.\n", client.Output( "stdout" ) );

        await client.WaitForOutput( "Disposed plain.\n" );
        Assert.AreEqual( 0, await client.WaitForExit() );
    }

    [TestMethod]
    public async Task Stop_ShouldNotWaitForAServiceThatHangs()
    {
        await using var client = await Start( $"var orders = inject<{Orders}>;\ndebug();", "ConfigureHanging" );
        await client.WaitForStop();

        await client.Request( "disconnect" );
        Assert.Contains( "Hanging.\n", client.Output( "stdout" ) );
        Assert.AreEqual( 0, await client.WaitForExit() );
    }

    // The version of the application counts when it is not older than the one that the script asks for

    [TestMethod]
    [DataRow( "Humanizer.Core:3.0.1" )]
    [DataRow( "Humanizer.Core:2.14.1" )]
    public async Task Package_ShouldBeSharedWithTheApplication( string package )
    {
        var settings = With( Host + "Configure" );
        settings["packages"] = new JsonArray( package );

        await using var client = await DebugClient.Start( $"using Humanizer;\nvar orders = (SampleHost.Orders) inject<{Orders}>;\n\"some text\".Humanize( orders.Casing ) + AppDomain.CurrentDomain.GetAssemblies().Count( assembly => assembly.GetName().Name == \"Humanizer\" );", settings: settings );

        Assert.AreEqual( 0, await client.WaitForEnd(), client.Output( "stderr" ) );
        Assert.AreEqual( "Result: Some Text1\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task AspNetCore_ShouldBeFound()
    {
        await using var client = await DebugClient.Start( "( inject<SampleWebHost.Greeter> ).Greet( \"you\" );", settings: With( "SampleWebHost.XsServices.Configure", "SampleWebHost" ) );

        Assert.AreEqual( 0, await client.WaitForEnd(), client.Output( "stderr" ) );
        Assert.AreEqual( "Result: Hello you\n", client.Output( "console" ) );
    }

    // A reference that the application uses too is the same assembly, or its types would differ

    [TestMethod]
    public async Task Reference_ShouldBeSharedWithTheApplication()
    {
        var settings = With( Host + "Configure" );
        settings["references"] = new JsonArray( PathOf( "SampleHost" ), Path.Combine( Path.GetDirectoryName( PathOf( "SampleHost" ) )!, "Hyperbee.XS.DebugAdapter.SampleHost.Core.dll" ) );

        await using var client = await DebugClient.Start( $"{Orders} orders = inject<{Orders}>;\n( (SampleHost.Orders) orders ).Name;", settings: settings );

        Assert.AreEqual( 0, await client.WaitForEnd(), client.Output( "stderr" ) );
        Assert.AreEqual( "Result: plain\n", client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( "Fail", "No database." )]
    [DataRow( "Missing", "no public static method 'Missing'" )]
    [DataRow( "NotStatic", "no public static method 'NotStatic'" )]
    [DataRow( "Wrong", "IServiceCollection" )]
    [DataRow( "CreateNothing", "gave no services" )]
    public async Task Launch_ShouldRefuse_WhenTheMethodIsWrong( string method, string expected ) =>
        Assert.Contains( expected, await LaunchError( With( Host + method ) ) );

    [TestMethod]
    [DataRow( """{ "assembly": "missing.dll", "method": "A.B" }""", "missing.dll' does not exist. Build the application first." )]
    [DataRow( """{ "assembly": "script.xs", "method": "A.B" }""", "'script.xs' can't be loaded." )]
    [DataRow( """{ "assembly": "script.xs" }""", "needs an 'assembly' and a 'method'" )]
    [DataRow( """{ "method": "A.B" }""", "needs an 'assembly' and a 'method'" )]
    [DataRow( "\"MyApp.dll\"", "needs an 'assembly' and a 'method'" )]
    [DataRow( """{ "assembly": "script.xs", "method": "Configure" }""", "with its type" )]
    public async Task Launch_ShouldRefuse_WhenTheSettingIsWrong( string services, string expected ) =>
        Assert.Contains( expected, await LaunchError( new JsonObject { ["services"] = JsonNode.Parse( services ) } ) );

    [TestMethod]
    public async Task Launch_ShouldRefuse_WhenTheTypeIsMissing() =>
        Assert.Contains( "no type 'SampleHost.Nothing'", await LaunchError( With( "SampleHost.Nothing.Configure" ) ) );

    [TestMethod]
    public async Task Application_ShouldWork_WhenItIsForAnOlderNet_AndSaySo_WhenForANewer()
    {
        var other = Framework == "net10.0" ? "net11.0" : "net10.0";

        if ( !File.Exists( PathOf( "SampleHost", other ) ) )
            Assert.Inconclusive( $"The sample application is not built for {other}." );

        var settings = With( Host + "Configure", framework: other );

        if ( other == "net11.0" )
        {
            Assert.Contains( "is built for .NET 11, and the debugger runs on .NET 10.", await LaunchError( settings ) );
            return;
        }

        await using var client = await DebugClient.Start( $"( inject<{Orders}> ).Name;", settings: settings );

        Assert.AreEqual( 0, await client.WaitForEnd(), client.Output( "stderr" ) );
        Assert.AreEqual( "Result: plain\n", client.Output( "console" ) );
    }
}
