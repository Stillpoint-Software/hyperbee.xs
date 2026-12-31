using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Hyperbee.XS.LanguageServer.Analysis;
using Hyperbee.XS.LanguageServer.Protocol;

namespace Hyperbee.XS.LanguageServer;

/// <summary>
/// Answers an editor that speaks the Language Server Protocol.
/// </summary>
internal sealed class LanguageServer( Stream input, Stream output )
{
    private const int MethodNotFound = -32601;
    private const int InternalError = -32603;
    private const int RequestCancelled = -32800;
    private const int RequestFailed = -32803;

    // The message is for the user, and nothing is wrong with the server
    private sealed class RequestRefusedException( string message ) : Exception( message );

    private sealed class OpenFile( string text, JsonNode? version )
    {
        public ScriptDocument Document { get; } = new();
        public string Text { get; set; } = text;
        public JsonNode? Version { get; set; } = version;
        public CancellationTokenSource Check { get; set; } = new();
    }

    private readonly MessageReader _reader = new( input );
    private readonly MessageWriter _writer = new( output );
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _requests = new();
    private readonly Dictionary<string, OpenFile> _files = []; // only the loop that reads uses it
    private readonly Dictionary<string, (string Json, LaunchTypes? Types)> _types = []; // what the editor said, also about files that are not open
    private bool _isShutDown;

    /// <summary>
    /// How long to wait for the next key press before a script is checked.
    /// </summary>
    public TimeSpan Delay { get; init; } = TimeSpan.FromMilliseconds( 200 );

    /// <summary>
    /// How often to look whether the application of a launch configuration was built again.
    /// </summary>
    public TimeSpan FileInterval { get; init; } = TimeSpan.FromSeconds( 2 );

    /// <summary>
    /// Runs until the editor says to stop, or is gone.
    /// </summary>
    /// <returns>The exit code: 0 when the editor asked for a shutdown first.</returns>
    public async Task<int> RunAsync()
    {
        while ( await ReadAsync().ConfigureAwait( false ) is { } message )
        {
            var method = (string?) message["method"];

            if ( method == "exit" )
                break;

            if ( method == null )
                continue; // an answer, and the server asks nothing

            if ( message["id"] is { } id )
                await AnswerAsync( id, method, message["params"] ).ConfigureAwait( false );
            else
                await ReceiveAsync( method, message["params"] ).ConfigureAwait( false );
        }

        foreach ( var file in _files.Values )
            await file.Check.CancelAsync().ConfigureAwait( false );

        return _isShutDown ? 0 : 1;
    }

    // The files are looked at between two messages, so that only one thread uses what is open

    private async Task<JsonNode?> ReadAsync()
    {
        var message = _reader.ReadAsync().AsTask();

        while ( _types.Count > 0 && !message.IsCompleted )
        {
            if ( await Task.WhenAny( message, Task.Delay( FileInterval ) ).ConfigureAwait( false ) == message )
                break;

            foreach ( var (uri, file) in _files )
            {
                if ( file.Document.ReadChangedFiles() )
                    StartCheck( uri, file );
            }
        }

        return await message.ConfigureAwait( false );
    }

    // Requests

    private async Task AnswerAsync( JsonNode id, string method, JsonNode? parameters )
    {
        try
        {
            switch ( method )
            {
                case "initialize":
                    await ReplyAsync( id, Capabilities() ).ConfigureAwait( false );
                    break;

                case "shutdown":
                    _isShutDown = true;
                    await ReplyAsync( id, null ).ConfigureAwait( false );
                    break;

                case "textDocument/completion":
                    StartCompletion( id, parameters! );
                    break;

                case "textDocument/hover":
                    StartHover( id, parameters! );
                    break;

                case "textDocument/formatting" or "textDocument/rangeFormatting":
                    StartFormatting( id, parameters! );
                    break;

                case "textDocument/definition":
                    StartDefinition( id, parameters! );
                    break;

                case "textDocument/prepareRename":
                    StartPrepareRename( id, parameters! );
                    break;

                case "textDocument/rename":
                    StartRename( id, parameters! );
                    break;

                case "xs/breakpointLines":
                    StartBreakpointLines( id, parameters! );
                    break;

                default:
                    await FailAsync( id, MethodNotFound, $"The server has no '{method}'." ).ConfigureAwait( false );
                    break;
            }
        }
        catch ( Exception exception )
        {
            await FailAsync( id, InternalError, exception ).ConfigureAwait( false );
        }
    }

    private static JsonObject Capabilities() => new()
    {
        ["capabilities"] = new JsonObject
        {
            ["positionEncoding"] = "utf-16",
            ["textDocumentSync"] = new JsonObject { ["openClose"] = true, ["change"] = 1 }, // the whole text
            ["completionProvider"] = new JsonObject { ["triggerCharacters"] = new JsonArray( "." ) },
            ["hoverProvider"] = true,
            ["definitionProvider"] = true,
            ["renameProvider"] = new JsonObject { ["prepareProvider"] = true },
            ["documentFormattingProvider"] = true,
            ["documentRangeFormattingProvider"] = true
        },
        ["serverInfo"] = new JsonObject { ["name"] = "Hyperbee XS" }
    };

    // The text is taken before the next message is read, so that it is the one the editor asked about

    private void StartCompletion( JsonNode id, JsonNode parameters )
    {
        var uri = (string) parameters["textDocument"]!["uri"]!;
        var line = (int) parameters["position"]!["line"]!;
        var character = (int) parameters["position"]!["character"]!;

        var file = _files.GetValueOrDefault( uri );
        var text = file?.Text ?? "";

        Start( id, cancellation =>
        {
            var found = file == null
                ? Completion.CompletionList.Empty
                : file.Document.Complete( text, new LineMap( text ).ToOffset( line, character ), cancellation );

            return new JsonObject
            {
                ["isIncomplete"] = found.IsIncomplete,
                ["items"] = new JsonArray( [.. found.Items.Select( ToJson )] )
            };
        } );
    }

    private void StartHover( JsonNode id, JsonNode parameters )
    {
        var line = (int) parameters["position"]!["line"]!;
        var character = (int) parameters["position"]!["character"]!;

        var file = _files.GetValueOrDefault( (string) parameters["textDocument"]!["uri"]! );
        var text = file?.Text ?? "";

        Start( id, cancellation =>
        {
            var map = new LineMap( text );
            var hover = file?.Document.Describe( text, map.ToOffset( line, character ), cancellation );

            return hover == null ? null : new JsonObject
            {
                ["contents"] = new JsonObject { ["kind"] = "markdown", ["value"] = $"```xs\n{hover.Text}\n```" },
                ["range"] = map.ToRange( hover.Start, hover.End )
            };
        } );
    }

    private void StartDefinition( JsonNode id, JsonNode parameters )
    {
        var (uri, file, text, offset) = ReadPlace( parameters );

        Start( id, cancellation => file?.Document.FindDeclaration( text, offset, cancellation ) is { } name
            ? new JsonObject { ["uri"] = uri, ["range"] = ToRange( text, name ) }
            : null );
    }

    // The editor asks this before it lets the user write the new name

    private void StartPrepareRename( JsonNode id, JsonNode parameters )
    {
        var (_, file, text, offset) = ReadPlace( parameters );

        Start( id, cancellation =>
        {
            if ( file == null )
                return null;

            var (name, refusal) = file.Document.FindName( text, offset, cancellation );

            return name == null
                ? throw new RequestRefusedException( refusal! )
                : new JsonObject { ["range"] = ToRange( text, name ), ["placeholder"] = name.Name };
        } );
    }

    private void StartRename( JsonNode id, JsonNode parameters )
    {
        var (uri, file, text, offset) = ReadPlace( parameters );
        var newName = ((string) parameters["newName"]!).Trim();

        Start( id, cancellation =>
        {
            if ( file == null )
                return null;

            var renaming = file.Document.Rename( text, offset, newName, cancellation );

            if ( renaming.Refusal != null )
                throw new RequestRefusedException( renaming.Refusal );

            var map = new LineMap( text );

            return new JsonObject
            {
                ["changes"] = new JsonObject
                {
                    [uri] = new JsonArray( [.. renaming.Edits.Select( edit => new JsonObject { ["range"] = map.ToRange( edit.Start, edit.End ), ["newText"] = edit.Text } )] )
                }
            };
        } );
    }

    // The text is taken before the next message is read, so that it is the one the editor asked about

    private (string Uri, OpenFile? File, string Text, int Offset) ReadPlace( JsonNode parameters )
    {
        var uri = (string) parameters["textDocument"]!["uri"]!;
        var file = _files.GetValueOrDefault( uri );
        var text = file?.Text ?? "";

        return (uri, file, text, new LineMap( text ).ToOffset( (int) parameters["position"]!["line"]!, (int) parameters["position"]!["character"]! ));
    }

    private static JsonNode ToRange( string text, Core.ScriptName name ) => new LineMap( text ).ToRange( name.Offset, name.Offset + name.Name.Length );

    // For a part of the script, the lines above it say how far it goes in

    private void StartFormatting( JsonNode id, JsonNode parameters )
    {
        var text = _files.GetValueOrDefault( (string) parameters["textDocument"]!["uri"]! )?.Text ?? "";
        var size = (int?) parameters["options"]?["tabSize"] ?? 4;
        var usesSpaces = (bool?) parameters["options"]?["insertSpaces"] ?? true;
        var range = parameters["range"];

        Start( id, _ =>
        {
            var map = new LineMap( text );
            var (start, end) = range == null ? (0, text.Length) : (Offset( "start" ), Offset( "end" ));

            return new JsonArray( [.. Formatting.ScriptFormatter.Format( text, size, usesSpaces )
                .Where( edit => edit.End >= start && edit.Start <= end )
                .Select( edit => new JsonObject { ["range"] = map.ToRange( edit.Start, edit.End ), ["newText"] = edit.Text } )] );

            int Offset( string name ) => map.ToOffset( (int) range![name]!["line"]!, (int) range[name]!["character"]! );
        } );
    }

    // Says for each line where a breakpoint on it belongs. The answer has no lines when that can't be told:
    // the script has an error, or is not the text that the editor asks about.

    private void StartBreakpointLines( JsonNode id, JsonNode parameters )
    {
        var lines = parameters["lines"]!.AsArray().Select( line => (int) line! ).ToArray();
        var file = _files.GetValueOrDefault( (string) parameters["uri"]! );
        var text = file != null && (int?) file.Version == (int?) parameters["version"] ? file.Text : null;

        Start( id, cancellation =>
        {
            var stops = text == null ? null : file!.Document.FindStops( text, cancellation );

            return new JsonObject
            {
                ["lines"] = stops == null ? null : new JsonArray( [.. lines.Select( line => (JsonNode?) (DebugAdapter.BreakpointPlace.Find( stops, line + 1 )?.Line - 1) )] )
            };
        } );
    }

    // Works on an answer while the next messages are read

    private void Start( JsonNode id, Func<CancellationToken, JsonNode?> work )
    {
        var key = id.ToJsonString();
        var cancellation = _requests[key] = new CancellationTokenSource();

        _ = Task.Run( async () =>
        {
            try
            {
                await ReplyAsync( id, work( cancellation.Token ) ).ConfigureAwait( false );
            }
            catch ( OperationCanceledException )
            {
                await FailAsync( id, RequestCancelled, "The request was cancelled." ).ConfigureAwait( false );
            }
            catch ( RequestRefusedException refused )
            {
                await FailAsync( id, RequestFailed, refused.Message ).ConfigureAwait( false );
            }
            catch ( Exception exception )
            {
                await FailAsync( id, InternalError, exception ).ConfigureAwait( false );
            }
            finally
            {
                _requests.TryRemove( key, out _ );
            }
        } );
    }

    private static JsonObject ToJson( Completion.CompletionItem item )
    {
        var json = new JsonObject
        {
            ["label"] = item.Text.TrimEnd(),
            ["kind"] = (int) item.Kind,
            ["detail"] = item.Detail,
            ["sortText"] = $"{item.Rank}{item.Name}"
        };

        if ( item.Text != item.Name )
        {
            json["filterText"] = item.Name;
            json["insertText"] = item.Text;
        }

        return json;
    }

    // Notifications

    private async Task ReceiveAsync( string method, JsonNode? parameters )
    {
        try
        {
            switch ( method )
            {
                case "textDocument/didOpen":
                    var opened = parameters!["textDocument"]!;
                    var file = _files[(string) opened["uri"]!] = new OpenFile( (string) opened["text"]!, opened["version"] );

                    if ( _types.TryGetValue( (string) opened["uri"]!, out var known ) )
                        file.Document.Use( known.Types );

                    StartCheck( (string) opened["uri"]!, file );
                    break;

                case "textDocument/didChange":
                    var uri = (string) parameters!["textDocument"]!["uri"]!;

                    if ( _files.TryGetValue( uri, out var changed ) )
                    {
                        changed.Text = (string) parameters["contentChanges"]!.AsArray()[^1]!["text"]!;
                        changed.Version = parameters["textDocument"]!["version"];
                        StartCheck( uri, changed );
                    }

                    break;

                case "textDocument/didClose":
                    var closed = (string) parameters!["textDocument"]!["uri"]!;

                    if ( _files.Remove( closed, out var last ) )
                    {
                        _types.Remove( closed );
                        await last.Check.CancelAsync().ConfigureAwait( false );
                        await PublishAsync( closed, null, [] ).ConfigureAwait( false );
                    }

                    break;

                case "xs/launchTypes":
                    var place = (string) parameters!["uri"]!;
                    var json = parameters["types"]?.ToJsonString() ?? "";

                    if ( json == _types.GetValueOrDefault( place ).Json || json.Length == 0 && !_types.ContainsKey( place ) )
                        break;

                    var types = LaunchTypes.Read( parameters["types"] );

                    if ( types == null )
                        _types.Remove( place );
                    else
                        _types[place] = (json, types);

                    if ( _files.TryGetValue( place, out var open ) )
                    {
                        // It waits for a check that runs, and the messages don't
                        open.Check.Cancel();
                        open.Document.Use( types );
                        StartCheck( place, open );
                    }

                    break;

                case "$/cancelRequest":
                    if ( _requests.TryGetValue( parameters!["id"]!.ToJsonString(), out var request ) )
                        await request.CancelAsync().ConfigureAwait( false );

                    break;
            }
        }
        catch ( Exception exception )
        {
            await Console.Error.WriteLineAsync( $"{method}: {exception}" ).ConfigureAwait( false );
        }
    }

    private void StartCheck( string uri, OpenFile file )
    {
        file.Check.Cancel();
        file.Check = new CancellationTokenSource();

        var cancellation = file.Check.Token;
        var (text, version) = (file.Text, file.Version);

        _ = Task.Run( async () =>
        {
            try
            {
                await Task.Delay( Delay, cancellation ).ConfigureAwait( false );

                var problems = file.Document.Analyze( text, cancellation );
                var map = new LineMap( text );

                cancellation.ThrowIfCancellationRequested();

                await PublishAsync( uri, version, [.. problems.Select( problem => (JsonNode) new JsonObject
                {
                    ["range"] = map.ToRange( problem.Start, problem.End ),
                    ["severity"] = (int) problem.Severity,
                    ["source"] = "xs",
                    ["message"] = problem.Message
                } )] ).ConfigureAwait( false );
            }
            catch ( OperationCanceledException )
            {
                // The text has changed
            }
            catch ( Exception exception )
            {
                await Console.Error.WriteLineAsync( exception.ToString() ).ConfigureAwait( false );
            }
        } );
    }

    private Task PublishAsync( string uri, JsonNode? version, JsonNode[] problems )
    {
        var parameters = new JsonObject { ["uri"] = uri, ["diagnostics"] = new JsonArray( problems ) };

        if ( version != null )
            parameters["version"] = version.DeepClone();

        return _writer.WriteAsync( new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "textDocument/publishDiagnostics", ["params"] = parameters } );
    }

    private Task ReplyAsync( JsonNode id, JsonNode? result ) =>
        _writer.WriteAsync( new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = result } );

    private Task FailAsync( JsonNode id, int code, string message ) =>
        _writer.WriteAsync( new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["error"] = new JsonObject { ["code"] = code, ["message"] = message } } );

    private async Task FailAsync( JsonNode id, int code, Exception exception )
    {
        await Console.Error.WriteLineAsync( exception.ToString() ).ConfigureAwait( false );
        await FailAsync( id, code, exception.Message ).ConfigureAwait( false );
    }
}
