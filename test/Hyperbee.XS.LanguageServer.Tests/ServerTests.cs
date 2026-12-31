using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hyperbee.XS.LanguageServer.Protocol;

namespace Hyperbee.XS.LanguageServer.Tests;

// Talks to the server the way VS Code does.

[TestClass]
public class ServerTests
{
    private const string Uri = "file:///c%3A/a.xs";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldSayWhatItCanDo()
    {
        await using var client = new Client( TestContext.CancellationToken );

        var result = await client.Request( "initialize", new JsonObject { ["capabilities"] = new JsonObject() } );

        Assert.AreEqual( 1, (int) result["capabilities"]!["textDocumentSync"]!["change"]! );
        Assert.AreEqual( ".", (string) result["capabilities"]!["completionProvider"]!["triggerCharacters"]![0]! );
        Assert.AreEqual( "utf-16", (string) result["capabilities"]!["positionEncoding"]! );
    }

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    [DataRow( "var a = 1;\n\n// comment\nvar b = a\n    + 1;\nif ( b > 1 )\n{\n    a = 3;\n}\nvar f = ( int x ) =>\n    x + 1;\nf( a );\n// end\n", "0,3,3,3,5,5,6,7,9,9,11,11,null,null" )]
    [DataRow( "var a = 1;\r\n\r\na;", "0,2,2" )]
    [DataRow( "\nint F( int x )\n{\n    return x;\n}\nF( 1 );", "3,3,3,3,5,5" )]
    [DataRow( "async\n{\n\n    await Task.Yield();\n    1;\n};", "0,3,3,3,4,null" )]
    [DataRow( "// nothing", "null" )]
    [DataRow( "var a = 1;\nif ( a > 0 ) { a = 2; }\n- a;", null )]
    [DataRow( "var s = new[] { 1 }.AsSpan();\n\nforeach ( var x in s )\n{\n    x;\n}\ns[0]\n    = 5;", "0,2,2,3,4,6,6,null" )]
    [DataRow( "var a = 1;\n\nnope;", null )]
    [DataRow( "var a = ;\n\na;", null )]
    public async Task Server_ShouldSayWhereBreakpointsBelong( string script, string? expected )
    {
        await using var client = await Client.Start( TestContext.CancellationToken );
        await client.Open( script );

        var lines = new JsonArray( [.. Enumerable.Range( 0, script.Split( '\n' ).Length ).Select( line => (JsonNode) line )] );
        var result = await client.Request( "xs/breakpointLines", new JsonObject { ["uri"] = Uri, ["version"] = 1, ["lines"] = lines } );

        Assert.AreEqual( expected, result["lines"] is JsonArray places ? string.Join( ",", places.Select( line => line?.ToJsonString() ?? "null" ) ) : null );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldNotPlaceBreakpoints_InATextThatItDoesNotHave()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );
        await client.Open( "\n1;" );

        Assert.IsNull( (await Ask( Uri, 2 ))["lines"] );
        Assert.IsNull( (await Ask( "file:///c%3A/other.xs", 1 ))["lines"] );
        Assert.AreEqual( "[1]", (await Ask( Uri, 1 ))["lines"]!.ToJsonString() );

        Task<JsonNode> Ask( string uri, int version ) =>
            client.Request( "xs/breakpointLines", new JsonObject { ["uri"] = uri, ["version"] = version, ["lines"] = new JsonArray( 0 ) } );
    }

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task Server_ShouldAnswerAHover()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );
        await client.Open( "var x = 1;\n  x;" );

        var answer = await client.Request( "textDocument/hover", At( 1, 2 ) );

        Assert.AreEqual( """{"contents":{"kind":"markdown","value":"```xs\nint x\n```"},"range":{"start":{"line":1,"character":2},"end":{"line":1,"character":3}}}""", answer.ToJsonString().Replace( "\\u0060", "`" ) );
        Assert.IsNull( (await client.Send( "textDocument/hover", At( 1, 0 ) ))["result"] );

        static JsonObject At( int line, int character ) => new() { ["textDocument"] = new JsonObject { ["uri"] = Uri }, ["position"] = new JsonObject { ["line"] = line, ["character"] = character } };
    }

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task Server_ShouldFormatAScript_OrAPartOfIt()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );
        await client.Open( "{\n1;\n2;  \n}" );

        Assert.AreEqual( "1,0-1,0:'  ' 2,0-2,0:'  ' 2,2-2,4:''", await Ask( "textDocument/formatting", null ) );
        Assert.AreEqual( "2,0-2,0:'  ' 2,2-2,4:''", await Ask( "textDocument/rangeFormatting", new JsonObject { ["start"] = At( 2 ), ["end"] = At( 3 ) } ) );

        static JsonObject At( int line ) => new() { ["line"] = line, ["character"] = 0 };

        async Task<string> Ask( string method, JsonObject? range )
        {
            var parameters = new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = Uri }, ["options"] = new JsonObject { ["tabSize"] = 2, ["insertSpaces"] = true } };

            if ( range != null )
                parameters["range"] = range;

            var edits = (await client.Request( method, parameters )).AsArray();
            return string.Join( " ", edits.Select( edit => $"{Place( edit!["range"]!["start"]! )}-{Place( edit["range"]!["end"]! )}:'{edit["newText"]}'" ) );
        }

        static string Place( JsonNode position ) => $"{position["line"]},{position["character"]}";
    }

    private static JsonObject Position( int line, int character ) => new()
    {
        ["textDocument"] = new JsonObject { ["uri"] = Uri },
        ["position"] = new JsonObject { ["line"] = line, ["character"] = character }
    };

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task Server_ShouldFindADefinition()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );
        await client.Open( "var x = 1;\nx + Math.PI;" );

        var found = await client.Request( "textDocument/definition", Position( 1, 0 ) );

        Assert.AreEqual( Uri, (string?) found["uri"] );
        Assert.AreEqual( """{"start":{"line":0,"character":4},"end":{"line":0,"character":5}}""", found["range"]!.ToJsonString() );
        Assert.IsNull( (await client.Send( "textDocument/definition", Position( 1, 6 ) ))["result"] );
    }

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task Server_ShouldRename_OrSayWhyNot()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );
        await client.Open( "var x = 1;\nx + Math.PI;" );

        Assert.AreEqual( "x", (string?) (await client.Request( "textDocument/prepareRename", Position( 1, 1 ) ))["placeholder"] );

        var edits = (await client.Request( "textDocument/rename", Rename( " total " ) ))["changes"]![Uri]!.AsArray();
        Assert.AreEqual( "0,4 total 1,0 total", string.Join( " ", edits.Select( edit => $"{edit!["range"]!["start"]!["line"]},{edit["range"]!["start"]!["character"]} {edit["newText"]}" ) ) );

        var error = (await client.Send( "textDocument/rename", Rename( "if" ) ))["error"]!;
        Assert.AreEqual( -32803, (int) error["code"]! );
        Assert.AreEqual( "'if' can't be a name.", (string?) error["message"] );

        error = (await client.Send( "textDocument/prepareRename", Position( 1, 6 ) ))["error"]!;
        Assert.AreEqual( "Only a variable, a function, a parameter or a label of the script can get another name.", (string?) error["message"] );

        static JsonObject Rename( string name )
        {
            var parameters = Position( 1, 0 );
            parameters["newName"] = name;
            return parameters;
        }
    }

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task Server_ShouldUseTheTypesOfALaunchConfiguration()
    {
        const string Code = "Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsTrue( true );";

        await using var client = await Client.Start( TestContext.CancellationToken );

        // Before the file is open, and after

        await Use( "MSTest.TestFramework" );
        await client.Open( Code );
        Assert.IsEmpty( (await client.Notification( "textDocument/publishDiagnostics" ))["diagnostics"]!.AsArray() );

        await Use( null );
        Assert.HasCount( 1, (await client.Notification( "textDocument/publishDiagnostics" ))["diagnostics"]!.AsArray() );

        await Use( "MSTest.TestFramework" );
        Assert.IsEmpty( (await client.Notification( "textDocument/publishDiagnostics" ))["diagnostics"]!.AsArray() );

        Task Use( string? package ) => client.Notify( "xs/launchTypes", new JsonObject
        {
            ["uri"] = Uri,
            ["types"] = package == null ? null : new JsonObject { ["name"] = "mine", ["folder"] = Path.GetTempPath(), ["packages"] = new JsonArray( package ) }
        } );
    }

    [TestMethod]
    [Timeout( 60_000, CooperativeCancellation = true )]
    public async Task Server_ShouldCheckAgain_WhenAReferenceAppears()
    {
        var folder = Directory.CreateTempSubdirectory( "xs-server-" ).FullName;

        try
        {
            await using var client = await Client.Start( TestContext.CancellationToken );

            await client.Notify( "xs/launchTypes", new JsonObject { ["uri"] = Uri, ["types"] = new JsonObject { ["name"] = "mine", ["folder"] = folder, ["references"] = new JsonArray( "a.dll" ) } } );
            await client.Open( "Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsTrue( true );" );
            Assert.HasCount( 2, (await client.Notification( "textDocument/publishDiagnostics" ))["diagnostics"]!.AsArray() );

            File.Copy( typeof( Assert ).Assembly.Location, Path.Combine( folder, "a.dll" ) );
            Assert.IsEmpty( (await client.Notification( "textDocument/publishDiagnostics" ))["diagnostics"]!.AsArray() );
        }
        finally
        {
            Directory.Delete( folder, recursive: true );
        }
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldReportProblems()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        await client.Open( "var x = 1;\r\nvar é = 1; // 😀\r\n" );
        var first = await client.Notification( "textDocument/publishDiagnostics" );

        Assert.AreEqual( Uri, (string) first["uri"]! );
        Assert.HasCount( 1, first["diagnostics"]!.AsArray() );

        await client.Change( 2, "var x = 1;\r\n/* 😀 */ var y = nope;" );
        var second = await client.Notification( "textDocument/publishDiagnostics" );
        var problem = second["diagnostics"]![0]!;

        Assert.AreEqual( 2, (int) second["version"]! );
        Assert.AreEqual( """{"start":{"line":1,"character":17},"end":{"line":1,"character":21}}""", problem["range"]!.ToJsonString() );
        Assert.AreEqual( 1, (int) problem["severity"]! );
        Assert.AreEqual( "xs", (string) problem["source"]! );
        Assert.AreEqual( "The name 'nope' does not exist.", (string) problem["message"]! );

        await client.Change( 3, "1;" );
        Assert.IsEmpty( (await client.Notification( "textDocument/publishDiagnostics" ))["diagnostics"]!.AsArray() );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldOnlyReportTheLastText_WhenTypingIsFast()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        await client.Open( "nope;" );

        for ( var version = 2; version <= 30; version++ )
            await client.Change( version, version == 30 ? "1;" : $"nope{version};" );

        JsonNode last;
        var count = 0;

        do
        {
            last = await client.Notification( "textDocument/publishDiagnostics" );
            count++;
        } while ( (int) last["version"]! != 30 );

        Assert.IsEmpty( last["diagnostics"]!.AsArray() );
        Assert.IsLessThan( 10, count );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldClearProblems_WhenTheFileIsClosed()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        await client.Open( "nope;" );
        await client.Notification( "textDocument/publishDiagnostics" );
        await client.Notify( "textDocument/didClose", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = Uri } } );

        Assert.IsEmpty( (await client.Notification( "textDocument/publishDiagnostics" ))["diagnostics"]!.AsArray() );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldComplete()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        await client.Open( "var text = \"a\";\ntext." );
        var result = await client.Request( "textDocument/completion", At( 1, 5 ) );

        var item = result["items"]!.AsArray().Single( item => (string) item!["label"]! == "Length" )!;
        Assert.AreEqual( 10, (int) item["kind"]! );
        Assert.AreEqual( "int string.Length", (string) item["detail"]! );
        Assert.IsFalse( (bool) result["isIncomplete"]! );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldWriteMoreThanTheName_ForAnArgument()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        await client.Open( "\"a\".Substring( len" );
        var result = await client.Request( "textDocument/completion", At( 0, 18 ) );

        var item = result["items"]!.AsArray().Single( item => (string) item!["label"]! == "length:" )!;
        Assert.AreEqual( "length: ", (string) item["insertText"]! );
        Assert.AreEqual( "length", (string) item["filterText"]! );
        Assert.AreEqual( "int length", (string) item["detail"]! );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldCompleteTheTextThatWasJustTyped()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        await client.Open( "var text = \"a\";\ntext" );
        await client.Change( 2, "var text = \"a\";\ntext." );
        var result = await client.Request( "textDocument/completion", At( 1, 5 ) );

        Assert.IsTrue( result["items"]!.AsArray().Any( item => (string) item!["label"]! == "Length" ) );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldAnswer_WhenItCanNot()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        Assert.AreEqual( -32601, (int) (await client.Send( "textDocument/nope", new JsonObject() ))["error"]!["code"]! );

        // A file that is not open, and a place that is not in the file
        Assert.IsEmpty( (await client.Request( "textDocument/completion", At( 0, 0 ) ))["items"]!.AsArray() );
        await client.Open( "1;" );
        Assert.IsNotNull( await client.Request( "textDocument/completion", At( 50, 50 ) ) );

        // Parameters that are missing
        Assert.IsNotNull( (await client.Send( "textDocument/completion", new JsonObject() ))["error"] );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldEnd()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        Assert.IsTrue( (await client.Send( "shutdown", null )).AsObject().ContainsKey( "result" ) );
        await client.Notify( "exit", null );

        Assert.AreEqual( 0, await client.Server );
    }

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public async Task Server_ShouldEnd_WhenTheEditorIsGone()
    {
        await using var client = await Client.Start( TestContext.CancellationToken );

        client.Close();

        Assert.AreEqual( 1, await client.Server );
    }

    private static JsonObject At( int line, int character ) => new()
    {
        ["textDocument"] = new JsonObject { ["uri"] = Uri },
        ["position"] = new JsonObject { ["line"] = line, ["character"] = character }
    };

    private sealed class Client : IAsyncDisposable
    {
        private readonly Pipe _input = new();
        private readonly Pipe _output = new();
        private readonly MessageReader _reader;
        private readonly MessageWriter _writer;
        private readonly List<JsonNode> _unread = [];
        private readonly CancellationToken _cancellation;
        private int _id;

        public Task<int> Server { get; }

        public Client( CancellationToken cancellation )
        {
            _cancellation = cancellation;
            _reader = new MessageReader( _output.Reader.AsStream() );
            _writer = new MessageWriter( _input.Writer.AsStream() );
            Server = new LanguageServer( _input.Reader.AsStream(), _output.Writer.AsStream() ) { Delay = TimeSpan.FromMilliseconds( 50 ), FileInterval = TimeSpan.FromMilliseconds( 100 ) }.RunAsync();
        }

        public static async Task<Client> Start( CancellationToken cancellation )
        {
            var client = new Client( cancellation );
            await client.Request( "initialize", new JsonObject { ["capabilities"] = new JsonObject() } );
            await client.Notify( "initialized", new JsonObject() );
            return client;
        }

        public Task Open( string text ) => Notify( "textDocument/didOpen", new JsonObject
        {
            ["textDocument"] = new JsonObject { ["uri"] = Uri, ["languageId"] = "xs", ["version"] = 1, ["text"] = text }
        } );

        public Task Change( int version, string text ) => Notify( "textDocument/didChange", new JsonObject
        {
            ["textDocument"] = new JsonObject { ["uri"] = Uri, ["version"] = version },
            ["contentChanges"] = new JsonArray( new JsonObject { ["text"] = text } )
        } );

        public Task Notify( string method, JsonNode? parameters ) =>
            _writer.WriteAsync( new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method, ["params"] = parameters }, _cancellation );

        public async Task<JsonNode> Send( string method, JsonNode? parameters )
        {
            var id = ++_id;
            await _writer.WriteAsync( new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters }, _cancellation );
            return await Find( message => message["id"] is { } found && (int) found == id );
        }

        public async Task<JsonNode> Request( string method, JsonNode? parameters )
        {
            var answer = await Send( method, parameters );
            Assert.IsNull( answer["error"], answer.ToJsonString() );
            return answer["result"]!;
        }

        public async Task<JsonNode> Notification( string method ) => (await Find( message => (string?) message["method"] == method ))["params"]!;

        private async Task<JsonNode> Find( Func<JsonNode, bool> isWanted )
        {
            while ( true )
            {
                if ( _unread.Find( message => isWanted( message ) ) is { } found )
                {
                    _unread.Remove( found );
                    return found;
                }

                _unread.Add( await _reader.ReadAsync( _cancellation ) ?? throw new EndOfStreamException() );
            }
        }

        public void Close() => _input.Writer.Complete();

        public async ValueTask DisposeAsync()
        {
            Close();
            await Server;
        }
    }
}

[TestClass]
public class MessageTests
{
    [TestMethod]
    public async Task Read_ShouldTakeMessagesThatArriveInPieces()
    {
        var bytes = Encoding.UTF8.GetBytes( "Content-Length: 11\r\nContent-Type: a\r\n\r\n{\"a\":\"é\"}\u0020content-length: 7\r\n\r\n{\"b\":2}" );
        var reader = new MessageReader( new SlowStream( bytes ) );

        Assert.AreEqual( "é", (string) (await reader.ReadAsync())!["a"]! );
        Assert.AreEqual( 2, (int) (await reader.ReadAsync())!["b"]! );
        Assert.IsNull( await reader.ReadAsync() );
    }

    [TestMethod]
    public async Task Write_ShouldCountBytes()
    {
        var stream = new MemoryStream();
        await new MessageWriter( stream ).WriteAsync( new JsonObject { ["a"] = "é" } );
        stream.Position = 0;

        Assert.AreEqual( "é", (string) (await new MessageReader( stream ).ReadAsync())!["a"]! );
    }

    private sealed class SlowStream( byte[] bytes ) : MemoryStream( bytes )
    {
        public override ValueTask<int> ReadAsync( Memory<byte> buffer, CancellationToken cancellationToken = default ) =>
            base.ReadAsync( buffer[..Math.Min( 1, buffer.Length )], cancellationToken );
    }
}
