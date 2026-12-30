using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

[assembly: Parallelize( Scope = ExecutionScope.MethodLevel )]

namespace Hyperbee.XS.DebugAdapter.Tests;

/// <summary>
/// Starts the adapter as VS Code does, and speaks the protocol with it.
/// </summary>
internal sealed class DebugClient : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds( 45 );

    // XS_DEBUG_ADAPTER tests a published adapter instead
    private static readonly string Adapter = Environment.GetEnvironmentVariable( "XS_DEBUG_ADAPTER" ) ?? Path.Combine( AppContext.BaseDirectory, "Hyperbee.XS.DebugAdapter.dll" );

    private static readonly TimeSpan DeleteTime = TimeSpan.FromSeconds( 10 );

    private readonly Process _process;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonObject>> _answers = new();
    private readonly List<JsonObject> _events = [];
    private readonly SemaphoreSlim _news = new( 0 );
    private readonly string _folder = Directory.CreateTempSubdirectory( "xs-debug-" ).FullName;
    private readonly Task _reader;

    private int _next; // the first event that no Wait returned
    private int _sequence;

    public string Program { get; }
    public string Folder => _folder;

    /// <summary>
    /// What broke the protocol, or null.
    /// </summary>
    public Exception Broken { get; private set; }

    public DebugClient( string script )
    {
        Program = Path.Combine( _folder, "script.xs" );
        File.WriteAllText( Program, script );

        // The extension starts it in a folder that has nothing to do with the script
        var elsewhere = Directory.CreateDirectory( Path.Combine( _folder, "elsewhere" ) ).FullName;

        _process = Process.Start( new ProcessStartInfo( "dotnet", [Adapter] )
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = elsewhere,
            CreateNoWindow = true
        } );

        // A read of a pipe holds its thread on Windows. With one of the pool for each test, none is left for the tests.
        _ = Task.Factory.StartNew( () => _process!.StandardError.ReadToEnd(), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default );
        _reader = Task.Factory.StartNew( ReadMessages, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default );
    }

    // Starting

    /// <summary>
    /// Whether the client shows what takes long, and lets a person cancel it.
    /// </summary>
    public bool ShowsProgress { get; init; }

    public static async Task<DebugClient> Start( string script, int[] breakpoints = null, JsonObject settings = null, bool showsProgress = false )
    {
        var client = new DebugClient( script ) { ShowsProgress = showsProgress };

        await client.Launch( settings );

        if ( breakpoints != null )
            await client.SetBreakpoints( breakpoints );

        await client.Request( "configurationDone" );
        return client;
    }

    public async Task Launch( JsonObject settings = null )
    {
        await Request( "initialize", new JsonObject { ["adapterID"] = "xs", ["supportsProgressReporting"] = ShowsProgress } );

        settings = settings?.DeepClone() as JsonObject ?? [];
        settings["program"] ??= Program;

        await Request( "launch", settings );
        await Wait( "initialized" );
    }

    public Task<JsonObject> SetBreakpoints( params int[] lines ) =>
        SetBreakpoints( Program, lines.Select( line => new JsonObject { ["line"] = line } ) );

    public Task<JsonObject> SetBreakpoints( string path, IEnumerable<JsonObject> breakpoints ) => Request( "setBreakpoints", new JsonObject
    {
        ["source"] = new JsonObject { ["path"] = path },
        ["breakpoints"] = new JsonArray( [.. breakpoints] )
    } );

    // Messages

    /// <summary>
    /// Sends a request and returns the body of the answer. An error fails the test.
    /// </summary>
    public async Task<JsonObject> Request( string command, JsonObject arguments = null )
    {
        var answer = await Send( command, arguments );

        Assert.IsTrue( (bool) answer["success"], $"{command}: {answer["message"]}" );
        return answer["body"] as JsonObject;
    }

    public async Task<string> RequestError( string command, JsonObject arguments = null )
    {
        var answer = await Send( command, arguments );

        Assert.IsFalse( (bool) answer["success"], answer.ToJsonString() );

        // The editor shows the message of an expression in its place. A popup for each watch at each step is too much.
        Assert.AreEqual( command != "evaluate", (bool) answer["body"]!["error"]!["showUser"] );

        return (string) answer["message"];
    }

    private async Task<JsonObject> Send( string command, JsonObject arguments )
    {
        var sequence = Interlocked.Increment( ref _sequence );
        var answer = _answers.GetOrAdd( sequence, _ => new TaskCompletionSource<JsonObject>( TaskCreationOptions.RunContinuationsAsynchronously ) );
        var content = Encoding.UTF8.GetBytes( new JsonObject { ["seq"] = sequence, ["type"] = "request", ["command"] = command, ["arguments"] = arguments }.ToJsonString() );

        await _process.StandardInput.BaseStream.WriteAsync( Encoding.ASCII.GetBytes( $"Content-Length: {content.Length}\r\n\r\n" ) );
        await _process.StandardInput.BaseStream.WriteAsync( content );
        await _process.StandardInput.BaseStream.FlushAsync();

        return await answer.Task.WaitAsync( Patience );
    }

    /// <summary>
    /// The next event with a name. Events before it are passed over.
    /// </summary>
    public async Task<JsonObject> Wait( string name )
    {
        var clock = Stopwatch.StartNew();

        while ( true )
        {
            lock ( _events )
            {
                for ( ; _next < _events.Count; _next++ )
                {
                    var found = _events[_next];

                    if ( (string) found["event"] == name )
                    {
                        _next++;
                        return found["body"] as JsonObject;
                    }

                    if ( (string) found["event"] == "terminated" )
                        Assert.Fail( $"The script ended before '{name}': {Describe()}" );
                }
            }

            if ( clock.Elapsed > Patience || Broken != null )
                Assert.Fail( $"No '{name}' came: {Broken} {Describe()}" );

            await _news.WaitAsync( TimeSpan.FromMilliseconds( 200 ) );
        }
    }

    private string Describe() => string.Join( "\n", _events.Select( item => item.ToJsonString() ) );

    public string Output( string category )
    {
        lock ( _events )
            return string.Concat( _events.Where( item => (string) item["event"] == "output" && (string) item["body"]!["category"] == category ).Select( item => (string) item["body"]!["output"] ) ).Replace( "\r\n", "\n" );
    }

    /// <summary>
    /// Waits until the script or its application has written a text.
    /// </summary>
    public async Task WaitForOutput( string text )
    {
        for ( var clock = Stopwatch.StartNew(); !Output( "stdout" ).Contains( text ); await Task.Delay( 50 ) )
        {
            if ( clock.Elapsed > Patience )
                Assert.Fail( $"'{text}' was not written: {Output( "stdout" )}" );
        }
    }

    public IReadOnlyList<JsonObject> Events
    {
        get
        {
            lock ( _events )
                return [.. _events];
        }
    }

    private void ReadMessages()
    {
        var stream = _process.StandardOutput.BaseStream;

        try
        {
            while ( ReadLine( stream ) is { } header )
            {
                Assert.StartsWith( "Content-Length: ", header );
                Assert.AreEqual( "", ReadLine( stream ) );

                var content = new byte[int.Parse( header["Content-Length: ".Length..] )];
                stream.ReadExactly( content );

                var message = JsonNode.Parse( content )!.AsObject();

                if ( (string) message["type"] == "response" )
                {
                    _answers.GetOrAdd( (int) message["request_seq"], _ => new TaskCompletionSource<JsonObject>( TaskCreationOptions.RunContinuationsAsynchronously ) ).SetResult( message );
                    continue;
                }

                lock ( _events )
                    _events.Add( message );

                _news.Release();
            }
        }
        catch ( Exception exception )
        {
            Broken = exception;
        }

        static string ReadLine( Stream stream )
        {
            var line = new StringBuilder();

            for ( var next = stream.ReadByte(); next != '\n'; next = stream.ReadByte() )
            {
                if ( next < 0 )
                    return line.Length == 0 ? null : throw new EndOfStreamException( line.ToString() );

                if ( next != '\r' )
                    line.Append( (char) next );
            }

            return line.ToString();
        }
    }

    // What a person does in the editor

    /// <summary>
    /// Waits for a stop, and describes its calls: "twice 2 &lt; (script) 5".
    /// </summary>
    public async Task<string> WaitForStop( string reason = null )
    {
        var stop = await Wait( "stopped" );

        if ( reason != null )
            Assert.AreEqual( reason, (string) stop["reason"] );

        return await Calls( (int) stop["threadId"] );
    }

    /// <summary>
    /// The same for a step, or null when the script ends.
    /// </summary>
    public async Task<string> WaitForStopOrEnd()
    {
        var clock = Stopwatch.StartNew();

        while ( true )
        {
            lock ( _events )
            {
                if ( _events.Skip( _next ).Any( item => (string) item["event"] == "stopped" ) )
                    break;

                if ( _events.Any( item => (string) item["event"] == "terminated" ) )
                    return null;
            }

            if ( clock.Elapsed > Patience || Broken != null )
                Assert.Fail( $"No stop or end came: {Broken} {Describe()}" );

            await _news.WaitAsync( TimeSpan.FromMilliseconds( 200 ) );
        }

        return await WaitForStop( "step" );
    }

    public async Task<string> Calls( int threadId = 1 )
    {
        var trace = await Request( "stackTrace", new JsonObject { ["threadId"] = threadId } );
        return string.Join( " < ", trace["stackFrames"]!.AsArray().Select( frame => $"{frame["name"]} {frame["line"]}" ) );
    }

    public async Task<string> Step( string command, int threadId = 1 )
    {
        await Request( command, new JsonObject { ["threadId"] = threadId } );
        return await WaitForStop( "step" );
    }

    public Task<JsonObject> Continue( int threadId = 1 ) => Request( "continue", new JsonObject { ["threadId"] = threadId } );

    public async Task<int> FrameId( int threadId = 1 ) =>
        (int) (await Request( "stackTrace", new JsonObject { ["threadId"] = threadId } ))["stackFrames"]![0]!["id"];

    public async Task<int> Locals( int threadId = 1 ) =>
        (int) (await Request( "scopes", new JsonObject { ["frameId"] = await FrameId( threadId ) } ))["scopes"]![0]!["variablesReference"];

    public async Task<JsonObject[]> Variables( int reference ) =>
        [.. (await Request( "variables", new JsonObject { ["variablesReference"] = reference } ))["variables"]!.AsArray().Select( item => item!.AsObject() )];

    public async Task<string> DescribeVariables( int reference ) =>
        string.Join( ", ", (await Variables( reference )).OrderBy( item => (string) item["name"], StringComparer.Ordinal ).Select( item => $"{item["name"]}={item["value"]}" ) );

    public async Task<JsonObject> Variable( string name, int threadId = 1 ) =>
        (await Variables( await Locals( threadId ) )).Single( item => (string) item["name"] == name );

    public async Task<string> Evaluate( string expression, string context = "watch", int threadId = 1 ) =>
        (string) (await Request( "evaluate", new JsonObject { ["expression"] = expression, ["frameId"] = await FrameId( threadId ), ["context"] = context } ))["result"];

    public async Task<string> EvaluateError( string expression, string context = "watch" ) =>
        await RequestError( "evaluate", new JsonObject { ["expression"] = expression, ["frameId"] = await FrameId(), ["context"] = context } );

    /// <summary>
    /// Waits until the script ends, and returns its exit code.
    /// </summary>
    public async Task<int> WaitForEnd()
    {
        var exited = await Wait( "exited" );
        await Wait( "terminated" );
        return (int) exited["exitCode"];
    }

    public async Task<int> WaitForExit()
    {
        await _process.WaitForExitAsync().WaitAsync( Patience );
        return _process.ExitCode;
    }

    public void CloseInput() => _process.StandardInput.Close();

    public async ValueTask DisposeAsync()
    {
        try
        {
            if ( !_process.HasExited )
                _process.StandardInput.Close();

            await _process.WaitForExitAsync().WaitAsync( TimeSpan.FromSeconds( 10 ) );
        }
        catch ( TimeoutException )
        {
            _process.Kill( entireProcessTree: true );
            Assert.Fail( "The adapter did not end with its client." );
        }

        await _reader.WaitAsync( Patience );
        _process.Dispose();

        Assert.IsNull( Broken, Broken?.ToString() );
        await DeleteFolder();
    }

    // Windows can hold a library for a moment after the process that loaded it has ended

    private async Task DeleteFolder()
    {
        for ( var clock = Stopwatch.StartNew(); Directory.Exists( _folder ); await Task.Delay( 100 ) )
        {
            try
            {
                Directory.Delete( _folder, recursive: true );
            }
            catch ( Exception exception ) when ( exception is IOException or UnauthorizedAccessException && clock.Elapsed < DeleteTime )
            {
                // Once more
            }
        }
    }
}
