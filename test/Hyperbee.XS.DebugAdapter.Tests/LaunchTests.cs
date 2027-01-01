using System.Text.Json.Nodes;
using NuGet.Common;
using NuGet.Packaging.Core;
using NuGet.Packaging.Signing;
using NuGet.Versioning;

namespace Hyperbee.XS.DebugAdapter.Tests;

[TestClass]
public class LaunchTests
{
    private static JsonObject WithLibrary => new() { ["references"] = new JsonArray( typeof( TestLibrary ).Assembly.Location ) };

    [TestMethod]
    [DataRow( false )]
    [DataRow( true )]
    public async Task Script_ShouldRun( bool noDebug )
    {
        await using var client = await DebugClient.Start( "var x = 40;\nConsole.WriteLine( \"hello\" );\ndebug( false );\nx + 2;", settings: new JsonObject { ["noDebug"] = noDebug } );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "hello\n", client.Output( "stdout" ) );
        Assert.AreEqual( "Result: 42\n", client.Output( "console" ) );
        Assert.AreEqual( "", client.Output( "stderr" ) );
    }

    [TestMethod]
    public async Task Script_ShouldNotStop_WithoutDebugging()
    {
        await using var client = await DebugClient.Start( "debug();\n1;", [1], new JsonObject { ["noDebug"] = true, ["stopOnEntry"] = true } );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.IsEmpty( client.Events.Where( item => (string) item["event"] == "stopped" ) );
    }

    [TestMethod]
    [DataRow( "Console.Write( 1 );", "" )] // no result
    [DataRow( "\"a\";", "Result: a\n" )]
    [DataRow( "new int[] { 1, 2 };", "Result: [1, 2]\n" )]
    [DataRow( "async { await Task.Delay( 5 ); 7; };", "Result: 7\n" )]
    public async Task Result_ShouldBeShown( string script, string expected )
    {
        await using var client = await DebugClient.Start( script );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( expected, client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( "var x = ;", ":1:8: " )]
    [DataRow( "var x = 1;\nx + y;", ":2:5: The name 'y' does not exist." )]
    [DataRow( "{", ":1:" )]
    public async Task Launch_ShouldSayWhereTheScriptIsWrong( string script, string expected )
    {
        await using var client = new DebugClient( script );

        await client.Request( "initialize" );
        var error = await client.RequestError( "launch", new JsonObject { ["program"] = client.Program } );

        Assert.StartsWith( client.Program + ":", error );
        Assert.Contains( expected, error );
        Assert.DoesNotContain( "\n", error );
    }

    [TestMethod]
    [DataRow( false )]
    [DataRow( true )]
    public async Task Launch_ShouldSayWhatToDo_WhenTheResultIsASpan( bool noDebug )
    {
        await using var client = new DebugClient( "Span<int> s = [1, 2];\ns;" );

        await client.Request( "initialize" );
        var error = await client.RequestError( "launch", new JsonObject { ["program"] = client.Program, ["noDebug"] = noDebug } );

        Assert.AreEqual( "The result of the script is a span, which can't be shown. Copy its items first, as in 'ToArray()'.", error );
    }

    [TestMethod]
    [DataRow( "async { await Task.Delay( 1 ); TestLibrary.Twice( 21 ); };" )]
    [DataRow( "async { var tuple = TestLibrary.Tuple( 42, \"a\" ); await Task.Delay( 1 ); tuple[0]; };" )]
    [DataRow( "async { var library = new TestLibrary(); await Task.Delay( 1 ); library.Number + 37; };" )]
    [DataRow( "enumerable { yield TestLibrary.Twice( 21 ); }.First();" )]
    public async Task References_ShouldWork_InABlock( string script )
    {
        await using var client = await DebugClient.Start( $"using Hyperbee.XS.DebugAdapter.Tests;\n{script}", settings: WithLibrary );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 42\n", client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( """{}""", "The launch configuration needs a 'program'" )]
    [DataRow( """{ "program": "#/missing.xs" }""", "missing.xs' does not exist." )]
    [DataRow( """{ "program": "$", "cwd": "#/missing" }""", "missing' does not exist." )]
    [DataRow( """{ "program": "script.xs" }""", "The 'program' has to be a full path when there is no 'cwd'." )]
    [DataRow( """{ "program": "../script.xs" }""", "The 'program' has to be a full path when there is no 'cwd'." )] // it is there, seen from where the adapter starts
    [DataRow( """{ "program": "$", "cwd": ".." }""", "The 'cwd' has to be a full path." )]
    [DataRow( """{ "program": "$", "references": [ "missing.dll" ] }""", "The reference 'missing.dll' can't be loaded." )]
    [DataRow( """{ "program": "$", "references": [ "script.xs" ] }""", "The reference 'script.xs' can't be loaded." )]
    public async Task Launch_ShouldRefuse( string settings, string expected )
    {
        await using var client = new DebugClient( "1;" );
        var arguments = JsonNode.Parse( settings.Replace( "$", client.Program.Replace( "\\", "/" ) ).Replace( "#", client.Folder.Replace( "\\", "/" ) ) )!.AsObject();

        await client.Request( "initialize" );
        Assert.Contains( expected, await client.RequestError( "launch", arguments ) );
    }

    [TestMethod]
    [DataRow( "config::name;", "\"configuration\"" )]
    [DataRow( "var x = string.Concat( config::name, \"a\" );\nx;", "\"configuration\"" )]
    [DataRow( "async { await Task.Delay( 1 ); config::name; };", "\"configuration\"" )]
    [DataRow( "inject<IDisposable>;", "\"services\"" )]
    [DataRow( "var f = () => inject<IDisposable>::key;\nf();", "\"services\"" )]
    [DataRow( "async { await Task.Delay( 1 ); inject<IDisposable>; };", "\"services\"" )]
    public async Task Launch_ShouldNameTheSetting_WhenTheScriptNeedsAService( string script, string expected )
    {
        await using var client = new DebugClient( script );
        await client.Request( "initialize" );

        Assert.Contains( expected, await client.RequestError( "launch", new JsonObject { ["program"] = client.Program } ) );
    }

    [TestMethod]
    public async Task Launch_ShouldShowTheWarnings()
    {
        await using var client = await DebugClient.Start( "var x = 1;\nx;\n2;" );
        await client.WaitForEnd();

        Assert.Contains( $"{client.Program}:2:1: warning: ", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Launch_ShouldUseTheFolder()
    {
        await using var other = new DebugClient( "" );
        await using var client = await DebugClient.Start( "System.IO.Directory.GetCurrentDirectory();" );
        await using var moved = await DebugClient.Start( "System.IO.Directory.GetCurrentDirectory();", settings: new JsonObject { ["cwd"] = other.Folder } );

        await client.WaitForEnd();
        await moved.WaitForEnd();

        Assert.Contains( Path.GetFileName( client.Folder ), client.Output( "console" ) );
        Assert.Contains( Path.GetFileName( other.Folder ), moved.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( true )]
    [DataRow( false )]
    public async Task RelativePaths_ShouldStartAtTheFolderOfTheScript( bool hasFolder )
    {
        // The folder that the adapter starts in has other files with the same names

        await using var client = new DebugClient( "Hyperbee.XS.DebugAdapter.Tests.TestLibrary.Twice( 21 );" );
        var elsewhere = Path.Combine( client.Folder, "elsewhere" );

        File.WriteAllText( Path.Combine( elsewhere, "script.xs" ), "\"wrong script\";" );
        File.WriteAllText( Path.Combine( elsewhere, "library.dll" ), "wrong library" );
        File.Copy( typeof( TestLibrary ).Assembly.Location, Path.Combine( client.Folder, "library.dll" ) );

        await client.Launch( new JsonObject
        {
            ["program"] = hasFolder ? "script.xs" : client.Program,
            ["cwd"] = hasFolder ? client.Folder : null,
            ["references"] = new JsonArray( "library.dll" )
        } );

        await client.Request( "configurationDone" );
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 42\n", client.Output( "console" ) );
    }

    // The client of these tests, which deletes its folder at the end

    [TestMethod]
    public async Task Client_ShouldDeleteItsFolder_WhenAFileIsHeldForAMoment()
    {
        var client = new DebugClient( "1;" );
        var held = File.Open( client.Program, FileMode.Open, FileAccess.Read, FileShare.None );
        var end = client.DisposeAsync().AsTask();

        await Task.Delay( 1500 );
        held.Dispose();
        await end;

        Assert.IsFalse( Directory.Exists( client.Folder ) );
    }

    [TestMethod]
    public async Task Launch_ShouldLoadReferences()
    {
        await using var client = await DebugClient.Start( "Hyperbee.XS.DebugAdapter.Tests.TestLibrary.Twice( 21 );", settings: WithLibrary );

        await client.WaitForEnd();
        Assert.AreEqual( "Result: 42\n", client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( "Humanizer.Core" )]
    [DataRow( "Humanizer.Core:3.0.1" )]
    public async Task Launch_ShouldLoadPackages( string package )
    {
        await using var client = await DebugClient.Start( "using Humanizer;\n\"some_text\".Humanize();", settings: new JsonObject { ["packages"] = new JsonArray( package ) } );

        await client.WaitForEnd();
        Assert.AreEqual( "Result: some text\n", client.Output( "console" ) );
    }

    // NuGet gives the reasons apart, and an empty message

    [TestMethod]
    public void Reason_ShouldBeGiven_WhenASignatureIsRefused()
    {
        var result = new UnsignedPackageVerificationResult( SignatureVerificationStatus.Disallowed, [SignatureLog.Error( NuGetLogCode.NU3008, "The package was changed." ), SignatureLog.InformationLog( "Only for information." )] );
        var exception = new SignatureException( [result], new PackageIdentity( "Some.Package", new NuGetVersion( "1.0.0" ) ) );

        Assert.AreEqual( "", exception.Message );
        Assert.AreEqual( "NU3008: The package was changed.", ScriptSession.ReasonOf( exception ) );
        Assert.AreEqual( "NU3008: The package was changed.", ScriptSession.ReasonOf( new InvalidOperationException( "outer", exception ) ) );
        Assert.AreEqual( "plain", ScriptSession.ReasonOf( new InvalidOperationException( "plain" ) ) );
    }

    // Errors

    [TestMethod]
    public async Task Error_ShouldShowWhereItWasThrown()
    {
        await using var client = await DebugClient.Start( "var f = ( int x ) => {\n    throw new ArgumentException( \"bad\" );\n};\nvar g = () => {\n    f( 1 );\n};\ng();\n1;" );

        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.AreEqual( $"System.ArgumentException: bad\n   at f in {client.Program}:2:5\n   at g in {client.Program}:5:5\n   at (script) in {client.Program}:7:1\n", client.Output( "stderr" ) );
    }

    [TestMethod]
    public async Task Error_ShouldShowWhereItWasThrown_AfterAnAwait()
    {
        await using var client = await DebugClient.Start( "var f = () => async {\n    await Task.Delay( 5 );\n    throw new ArgumentException( \"bad\" );\n};\nasync {\n    await f();\n};" );

        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.AreEqual( $"System.ArgumentException: bad\n   at f in {client.Program}:3:5\n   at (script) in {client.Program}:6:5\n", client.Output( "stderr" ) );
    }

    [TestMethod]
    public async Task Error_ShouldBeShown_OnAThreadOfItsOwn()
    {
        await using var client = await DebugClient.Start( "Hyperbee.XS.DebugAdapter.Tests.TestLibrary.FailOnAThread();", settings: WithLibrary );

        Assert.AreEqual( 1, await client.WaitForEnd() );
        Assert.Contains( "System.InvalidOperationException: On a thread.", client.Output( "stderr" ) );

        // The process crashes. Linux can write a dump of all its memory first, which takes long on a busy machine.

        Assert.AreNotEqual( 0, await client.WaitForExit() );
    }

    // Output

    [TestMethod]
    public async Task Output_ShouldNeverReachTheProtocol()
    {
        const string script = """
            Console.Write( "Content-Length: 5\r\n\r\n" );
            Console.Error.WriteLine( "error" );
            Hyperbee.XS.DebugAdapter.Tests.TestLibrary.WriteRaw( "raw\n" );
            Hyperbee.XS.DebugAdapter.Tests.TestLibrary.RunProgram();
            Console.ReadLine() == null;
            """;

        await using var client = await DebugClient.Start( script, settings: WithLibrary );

        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.IsNull( client.Broken );
        Assert.Contains( "Content-Length: 5\n\n", client.Output( "stdout" ) );
        Assert.Contains( "raw\n", client.Output( "stdout" ) );
        Assert.MatchesRegex( @"(?m)^\d+\.\d+\.\d+", client.Output( "stdout" ) ); // what the program wrote
        Assert.AreEqual( "error\n", client.Output( "stderr" ) );
        Assert.AreEqual( "Result: True\n", client.Output( "console" ) ); // nothing to read, and no request of the client
    }

    [TestMethod]
    public async Task Output_ShouldComeBeforeTheStop()
    {
        await using var client = await DebugClient.Start( "Console.Write( 'a' );\nConsole.Write( \"é😀\" );\ndebug();" );

        await client.WaitForStop();
        Assert.AreEqual( "aé😀", client.Output( "stdout" ) );
    }

    [TestMethod]
    public async Task Output_ShouldBeComplete_WhenThereIsMuch()
    {
        await using var client = await DebugClient.Start( "for ( var i = 0; i < 20000; i++ ) {\n    Console.WriteLine( i );\n}" );

        await client.WaitForEnd();
        Assert.AreEqual( string.Concat( Enumerable.Range( 0, 20000 ).Select( i => $"{i}\n" ) ), client.Output( "stdout" ) );
    }

    // The end

    [TestMethod]
    public async Task Exit_ShouldBeReported_WhenTheScriptEndsTheProcess()
    {
        await using var client = await DebugClient.Start( "Console.Write( \"bye\" );\nEnvironment.Exit( 3 );" );

        Assert.AreEqual( 3, await client.WaitForEnd() );
        Assert.AreEqual( "bye", client.Output( "stdout" ) );
        Assert.AreEqual( 3, await client.WaitForExit() );
    }

    [TestMethod]
    [DataRow( "debug();\n1;", true )]
    [DataRow( "loop { }", false )]
    public async Task Disconnect_ShouldEndTheProcess( string script, bool stops )
    {
        await using var client = await DebugClient.Start( script );

        if ( stops )
            await client.WaitForStop();

        await client.Request( "disconnect" );
        Assert.AreEqual( 0, await client.WaitForExit() );
    }

    [TestMethod]
    public async Task Adapter_ShouldEnd_WhenTheClientIsGone()
    {
        await using var client = await DebugClient.Start( "debug();\n1;" );

        await client.WaitForStop();
        client.CloseInput();
        Assert.AreEqual( 0, await client.WaitForExit() );
    }

    [TestMethod]
    public async Task Request_ShouldBeRefused_WhenItIsUnknown()
    {
        await using var client = new DebugClient( "" );

        Assert.AreEqual( "The request 'fly' is not supported.", await client.RequestError( "fly" ) );
        Assert.AreEqual( "The script is not stopped.", await client.RequestError( "next", new JsonObject { ["threadId"] = 1 } ) );
    }
}
