using System.Diagnostics;
using System.Linq.Expressions;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Answers the requests of the client.
/// </summary>
internal sealed partial class Adapter
{
    private const int FramesPerThread = 1_000_000;

    // The names of the choices in the client
    private const string AllExceptions = "all";
    private const string UncaughtExceptions = "uncaught";

    // Code that runs for the debugger, such as a property, can wait for something that never comes
    private static readonly TimeSpan InspectTime = ScriptEvaluator.MaxTime;
    private static readonly TimeSpan ProgressTime = TimeSpan.FromSeconds( 1 );
    private static readonly TimeSpan PropertyTime = TimeSpan.FromSeconds( 0.5 );
    private static readonly TimeSpan PropertiesTime = TimeSpan.FromSeconds( 2 );

    private readonly ProtocolConnection _connection;
    private readonly ScriptSession _session;
    private readonly Lock _gate = new();
    private readonly Dictionary<int, (ScriptStop Stop, IDebugContainer Container)> _references = [];

    private readonly Dictionary<int, CancellationTokenSource> _waits = []; // by the number of the request

    private int _lastReference;
    private bool _showsProgress;
    private int _firstLine = 1;
    private int _firstColumn = 1;

    public Adapter( ProtocolConnection connection, StandardStreams streams )
    {
        _connection = connection;
        _session = new ScriptSession( connection, streams ) { Log = Log };

        streams.Forward( text => connection.SendOutput( "stdout", text ) );

        Console.SetOut( TextWriter.Synchronized( new OutputWriter( connection, "stdout" ) ) );
        Console.SetError( TextWriter.Synchronized( new OutputWriter( connection, "stderr" ) ) );
        Console.SetIn( TextReader.Null );
    }

    /// <summary>
    /// Answers requests until the client disconnects. Returns the exit code of the process.
    /// </summary>
    public int Run()
    {
        JsonObject goodbye = null;

        while ( _connection.Read() is { } message )
        {
            if ( Text( message, "type" ) != "request" )
                continue;

            var command = Text( message, "command" );

            if ( command == "disconnect" )
            {
                goodbye = message;
                break;
            }

            try
            {
                Answer( message, command, message["arguments"] as JsonObject ?? [] );
            }
            catch ( Exception exception )
            {
                _connection.SendError( message, exception.Message );
            }
        }

        // The script is a part of this process, so it ends too. An editor can end the process as soon as it has the answer.

        _session.Leave();

        if ( goodbye != null )
            _connection.SendResponse( goodbye );

        return 0;
    }

    private void Answer( JsonObject request, string command, JsonObject arguments )
    {
        switch ( command )
        {
            case "initialize":
                _firstLine = Flag( arguments, "linesStartAt1", true ) ? 1 : 0;
                _firstColumn = Flag( arguments, "columnsStartAt1", true ) ? 1 : 0;
                _showsProgress = Flag( arguments, "supportsProgressReporting", false );

                _connection.SendResponse( request, new JsonObject
                {
                    ["supportsConfigurationDoneRequest"] = true,
                    ["supportsEvaluateForHovers"] = true,
                    ["supportsSetVariable"] = true,
                    ["supportsClipboardContext"] = true,
                    ["supportsCancelRequest"] = true,
                    ["supportsConditionalBreakpoints"] = true,
                    ["supportsHitConditionalBreakpoints"] = true,
                    ["supportsLogPoints"] = true,
                    ["supportsExceptionInfoRequest"] = true,
                    ["exceptionBreakpointFilters"] = new JsonArray(
                        Filter( AllExceptions, "All Exceptions", "Stops at each exception that comes out of a statement of the script, also when the script catches it.", isDefault: false ),
                        Filter( UncaughtExceptions, "Uncaught Exceptions", "Stops at an exception that ends the script.", isDefault: true ) )
                } );
                break;

            case "launch":
                // A package can take a while, and the client can give up in that time
                Later( request, () => Launch( request, arguments ) );
                break;

            case "setBreakpoints":
                _connection.SendResponse( request, SetBreakpoints( arguments ) );
                break;

            case "setExceptionBreakpoints":
                var filters = Texts( arguments, "filters" );
                _session.StopsAtExceptions = (filters.Contains( AllExceptions ), filters.Contains( UncaughtExceptions ));
                _connection.SendResponse( request );
                break;

            case "exceptionInfo":
                _connection.SendResponse( request, ExceptionInfo( arguments ) );
                break;

            case "configurationDone":
                _connection.SendResponse( request );
                _session.Start();
                break;

            case "threads":
                _connection.SendResponse( request, new JsonObject
                {
                    ["threads"] = new JsonArray( [.. _session.StoppedThreads.Append( 1 ).Distinct().Order().Select( id => new JsonObject { ["id"] = id, ["name"] = id == 1 ? "Script" : $"Script (task {id})" } )] )
                } );
                break;

            case "continue":
                GoOn( null, new JsonObject { ["allThreadsContinued"] = false } );
                break;

            case "next":
                GoOn( StepKind.Over );
                break;

            case "stepIn":
                GoOn( StepKind.Into );
                break;

            case "stepOut":
                GoOn( StepKind.Out );
                break;

            case "pause":
                _connection.SendResponse( request );
                _session.Pause();
                break;

            case "stackTrace":
                _connection.SendResponse( request, StackTrace( arguments ) );
                break;

            case "scopes":
                _connection.SendResponse( request, Scopes( arguments ) );
                break;

            case "variables":
                Inspect( request, _ => Variables( arguments ) );
                break;

            case "setVariable":
                Inspect( request, cancellation => SetVariable( arguments, cancellation ) );
                break;

            case "evaluate":
                Inspect( request, cancellation => Evaluate( arguments, cancellation ), canWait: _showsProgress && Text( arguments, "context" ) == "repl" );
                break;

            case "cancel":
                Cancel( Number( arguments, "requestId" ) ?? (int.TryParse( Text( arguments, "progressId" ), out var id ) ? id : 0) );
                _connection.SendResponse( request );
                break;

            default:
                throw new RequestException( $"The request '{command}' is not supported." );
        }

        // The answer comes first, because the script can stop again at once

        void GoOn( StepKind? kind, JsonObject body = null )
        {
            var stop = _session.FindStop( Number( arguments, "threadId" ) ?? 1 );

            Forget( stop );
            _connection.SendResponse( request, body );
            _session.GoOn( stop, kind );
        }
    }

    private void Later( JsonObject request, Action answer ) => Task.Factory.StartNew( () =>
    {
        try
        {
            answer();
        }
        catch ( Exception exception )
        {
            _connection.SendError( request, exception.Message );
        }
    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default );

    // Works out an answer that runs code of the script or of a library

    private void Inspect( JsonObject request, Func<CancellationToken, JsonObject> answer, bool canWait = false ) => Later( request, () =>
    {
        using var cancellation = new CancellationTokenSource();

        var token = cancellation.Token;
        var work = Task.Factory.StartNew( () =>
        {
            ScriptEvaluator.IsInspecting = true;
            return answer( token );
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default );

        if ( canWait )
        {
            if ( Task.WaitAny( [work], ProgressTime ) < 0 )
                WaitForPerson( request, work, cancellation );
        }
        else if ( Task.WaitAny( [work], InspectTime ) < 0 )
        {
            cancellation.Cancel();
            throw new RequestException( $"This took more than {InspectTime.TotalSeconds} seconds." );
        }

        _connection.SendResponse( request, work.GetAwaiter().GetResult() );
    } );

    // A person who asks for something that takes long sees that it runs, and says when it is enough

    private void WaitForPerson( JsonObject request, Task work, CancellationTokenSource cancellation )
    {
        var number = Number( request, "seq" ) ?? 0;

        lock ( _gate )
            _waits[number] = cancellation;

        _connection.SendEvent( "progressStart", new JsonObject
        {
            ["progressId"] = $"{number}",
            ["requestId"] = number,
            ["title"] = "XS debug console",
            ["message"] = Text( request["arguments"] as JsonObject, "expression" ),
            ["cancellable"] = true
        } );

        try
        {
            Task.WaitAny( [work], cancellation.Token );
        }
        catch ( OperationCanceledException )
        {
        }
        finally
        {
            lock ( _gate )
                _waits.Remove( number );

            _connection.SendEvent( "progressEnd", new JsonObject { ["progressId"] = $"{number}" } );
        }

        // The code can end by the cancel before this does

        if ( cancellation.IsCancellationRequested && !work.IsCompletedSuccessfully )
            throw new RequestException( "This was cancelled." );
    }

    private void Cancel( int number )
    {
        lock ( _gate )
        {
            if ( _waits.TryGetValue( number, out var cancellation ) )
                cancellation.Cancel();
        }
    }

    // Launch

    private void Launch( JsonObject request, JsonObject arguments )
    {
        if ( Text( arguments, "program" ) is not { Length: > 0 } program )
            throw new RequestException( "The launch configuration needs a 'program', the path of the script." );

        // The folder that the adapter was started in says nothing about the script

        var folder = Text( arguments, "cwd" ) is { Length: > 0 } cwd ? cwd : null;

        if ( folder != null && !Path.IsPathFullyQualified( folder ) )
            throw new RequestException( "The 'cwd' has to be a full path." );

        if ( folder == null && !Path.IsPathFullyQualified( program ) )
            throw new RequestException( "The 'program' has to be a full path when there is no 'cwd'." );

        var path = folder == null ? Path.GetFullPath( program ) : Path.GetFullPath( program, folder );

        _session.Load( new LaunchSettings
        {
            Program = path,
            Folder = folder ?? Path.GetDirectoryName( path ),
            StopOnEntry = Flag( arguments, "stopOnEntry", false ),
            NoDebug = Flag( arguments, "noDebug", false ),
            References = Texts( arguments, "references" ),
            Packages = Texts( arguments, "packages" ),
            Configuration = arguments["configuration"] is null or JsonArray ? Texts( arguments, "configuration" ) : throw new RequestException( "The 'configuration' has to be a list of files." ),
            Services = Services( arguments["services"] )
        } );

        _connection.SendResponse( request );

        // Now the places for breakpoints are known, and the client sends them
        _connection.SendEvent( "initialized" );
    }

    private static ServiceSettings Services( JsonNode node )
    {
        if ( node == null )
            return null;

        return node is JsonObject services && Text( services, "assembly" ) is { Length: > 0 } assembly && Text( services, "method" ) is { Length: > 0 } method
            ? new ServiceSettings( assembly, method )
            : throw new RequestException( "The 'services' setting needs an 'assembly' and a 'method'." );
    }

    // Breakpoints

    private JsonObject SetBreakpoints( JsonObject arguments )
    {
        var requests = (arguments["breakpoints"] as JsonArray ?? []).OfType<JsonObject>()
            .Select( item => new BreakpointRequest( Number( item, "line" ).GetValueOrDefault() + 1 - _firstLine, Number( item, "column" ) + 1 - _firstColumn )
            {
                Condition = Text( item, "condition" ),
                HitCondition = Text( item, "hitCondition" ),
                LogMessage = Text( item, "logMessage" )
            } )
            .ToArray();

        if ( !IsProgram( Text( arguments["source"] as JsonObject, "path" ) ) )
            return Body( requests.Select( _ => Refused( "This file is not the script that runs." ) ) );

        return Body( _session.SetBreakpoints( requests ).Select( placed => placed.Location is { } location
            ? new JsonObject
            {
                ["id"] = placed.Id,
                ["verified"] = true,
                ["source"] = Source(),
                ["line"] = ToClientLine( location.Line ),
                ["column"] = ToClientColumn( location.Column )
            }
            : Refused( placed.Problem ?? "No statement starts here or below." ) ) );

        static JsonObject Refused( string message ) => new() { ["verified"] = false, ["message"] = message };
        static JsonObject Body( IEnumerable<JsonObject> items ) => new() { ["breakpoints"] = new JsonArray( [.. items] ) };
    }

    private void Log( string text, int line ) => _connection.SendEvent( "output", new JsonObject
    {
        ["category"] = "console",
        ["output"] = $"{text}\n",
        ["source"] = Source(),
        ["line"] = ToClientLine( line )
    } );

    private bool IsProgram( string path ) => !string.IsNullOrEmpty( path ) && _session.Program != null &&
        string.Equals( Path.GetFullPath( path ), _session.Program, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase );

    private JsonObject Source() => new() { ["name"] = Path.GetFileName( _session.Program ), ["path"] = _session.Program };

    private int ToClientLine( int line ) => line - 1 + _firstLine;
    private int ToClientColumn( int column ) => column - 1 + _firstColumn;

    // Exceptions

    private static JsonObject Filter( string name, string label, string description, bool isDefault ) => new()
    {
        ["filter"] = name,
        ["label"] = label,
        ["description"] = description,
        ["default"] = isDefault
    };

    private JsonObject ExceptionInfo( JsonObject arguments )
    {
        if ( _session.FindStop( Number( arguments, "threadId" ) ?? 1 ).Error is not { } error )
            throw new RequestException( "The script is not stopped at an exception." );

        var details = Details( error.Exception );
        details["stackTrace"] = _session.CallsOf( error.Place.Frame );

        return new JsonObject
        {
            ["exceptionId"] = error.Exception.GetType().FullName,
            ["description"] = error.Exception.Message,
            ["breakMode"] = error.IsUncaught ? "unhandled" : "always",
            ["details"] = details
        };
    }

    private static JsonObject Details( Exception exception )
    {
        var details = new JsonObject
        {
            ["message"] = exception.Message,
            ["typeName"] = exception.GetType().Name,
            ["fullTypeName"] = exception.GetType().FullName
        };

        if ( exception.InnerException is { } inner )
            details["innerException"] = new JsonArray( Details( inner ) );

        return details;
    }

    // Calls

    private JsonObject StackTrace( JsonObject arguments )
    {
        var threadId = Number( arguments, "threadId" ) ?? 1;
        var stop = _session.FindStop( threadId );
        var start = Number( arguments, "startFrame" ) ?? 0;
        var levels = Number( arguments, "levels" ) is > 0 and { } count ? count : int.MaxValue;
        var frames = new JsonArray();
        var place = 0;

        // A function that calls itself without end has more than 100,000 calls, and the client asks for a few of them

        for ( var frame = stop.Frame; frame != null; frame = frame.Caller, place++ )
        {
            if ( place < start || frames.Count >= levels )
                continue;

            frames.Add( new JsonObject
            {
                ["id"] = (threadId * FramesPerThread) + place,
                ["name"] = ScriptSession.NameOf( frame ),
                ["source"] = Source(),
                ["line"] = ToClientLine( frame.Line ),
                ["column"] = ToClientColumn( frame.Column )
            } );
        }

        return new JsonObject
        {
            ["stackFrames"] = frames,
            ["totalFrames"] = place
        };
    }

    // The variables are collected where the script stops, and not in the functions that called it

    private ScriptStop FindFrame( JsonObject arguments )
    {
        if ( Number( arguments, "frameId" ) is not { } id )
            return _session.FindStop( _session.StoppedThreads.FirstOrDefault( 1 ) );

        var stop = _session.FindStop( id / FramesPerThread );
        return id % FramesPerThread == 0 ? stop : null;
    }

    // Variables

    private JsonObject Scopes( JsonObject arguments )
    {
        var scopes = new JsonArray();

        if ( FindFrame( arguments ) is { } stop )
        {
            scopes.Add( new JsonObject
            {
                ["name"] = "Locals",
                ["presentationHint"] = "locals",
                ["variablesReference"] = Refer( stop, stop ),
                ["expensive"] = false
            } );
        }

        return new JsonObject { ["scopes"] = scopes };
    }

    private int Refer( ScriptStop stop, IDebugContainer container )
    {
        lock ( _gate )
        {
            _references.Add( ++_lastReference, (stop, container) );
            return _lastReference;
        }
    }

    private void Forget( ScriptStop stop )
    {
        lock ( _gate )
        {
            foreach ( var (id, item) in _references )
            {
                if ( item.Stop == stop )
                    _references.Remove( id );
            }
        }
    }

    private (ScriptStop Stop, IDebugContainer Container) FindContainer( JsonObject arguments )
    {
        lock ( _gate )
        {
            return _references.TryGetValue( Number( arguments, "variablesReference" ) ?? 0, out var found )
                ? found
                : throw new RequestException( "This value is not there any more, because the script went on." );
        }
    }

    private JsonObject Variables( JsonObject arguments )
    {
        var (stop, container) = FindContainer( arguments );

        var filter = Text( arguments, "filter" );
        var start = Number( arguments, "start" ) ?? 0;
        var count = Number( arguments, "count" ) is > 0 and { } number ? number : int.MaxValue;

        var items = filter switch
        {
            "named" => container.Named(),
            "indexed" => container.Indexed( start, count ),
            _ => container.Named().Concat( container.IndexedCount > 0 ? container.Indexed( 0, container.IndexedCount ) : [] ).Skip( start ).Take( count )
        };

        var clock = Stopwatch.StartNew();

        return new JsonObject { ["variables"] = new JsonArray( [.. items.Select( item => item.RunsCode ? ShowInTime( stop, item, clock ) : Show( stop, item ) )] ) };
    }

    // One property that waits for something must not hide the others

    private JsonObject ShowInTime( ScriptStop stop, DebugItem item, Stopwatch clock )
    {
        var left = PropertiesTime - clock.Elapsed;

        if ( left > TimeSpan.Zero )
        {
            var work = Task.Factory.StartNew( () => Show( stop, item ), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default );

            if ( work.Wait( left < PropertyTime ? left : PropertyTime ) )
                return work.Result;
        }

        return Unread( item, "(takes too long to read)" );
    }

    private static JsonObject Unread( DebugItem item, string text ) => Name( item, new JsonObject
    {
        ["value"] = text,
        ["type"] = DebugValue.TypeName( item.Type, item.Source ),
        ["variablesReference"] = 0
    } );

    private static JsonObject Name( DebugItem item, JsonObject result )
    {
        result["name"] = item.Name;

        if ( item.Expression != null )
            result["evaluateName"] = item.Expression;

        return result;
    }

    private JsonObject Show( ScriptStop stop, DebugItem item )
    {
        JsonObject result;

        try
        {
            var value = item.Read();

            result = Name( item, Show( stop, "value", value, item.Type, expression: item.Expression, source: item.Source ) );
        }
        catch ( Exception exception )
        {
            var error = exception.InnerException ?? exception;
            result = Unread( item, $"{error.GetType().Name}: {error.Message}" );
        }

        if ( item.Write == null )
            result["presentationHint"] = new JsonObject { ["attributes"] = new JsonArray( "readOnly" ) };

        return result;
    }

    private JsonObject Show( ScriptStop stop, string name, object value, Type type, bool isComplete = false, string expression = null, Expression source = null )
    {
        // A script knows the members of the declared type, which can be fewer

        if ( value != null && TaskValue.TypeOf( value.GetType() ) != type )
        {
            var isInside = Nullable.GetUnderlyingType( type ) == value.GetType();

            expression = isInside && expression != null ? $"{expression}.Value" : null;
            source = isInside ? DebugValue.ValueOf( source ) : null;
        }

        var container = DebugValue.ContainerOf( value, expression, source );

        var result = new JsonObject
        {
            [name] = DebugValue.Describe( value, isComplete ),
            ["type"] = DebugValue.TypeName( value?.GetType() ?? type, source ),
            ["variablesReference"] = container == null ? 0 : Refer( stop, container )
        };

        if ( container is { IndexedCount: > 0 } )
            result["indexedVariables"] = container.IndexedCount;

        return result;
    }

    private JsonObject SetVariable( JsonObject arguments, CancellationToken cancellation )
    {
        var (stop, container) = FindContainer( arguments );
        var name = Text( arguments, "name" );

        var item = container.Named().Concat( container.IndexedCount > 0 ? container.Indexed( 0, container.IndexedCount ) : [] ).FirstOrDefault( item => item.Name == name )
            ?? throw new RequestException( $"There is no variable '{name}' here." );

        if ( item.Write == null )
            throw new RequestException( $"'{name}' can't be changed." );

        var value = _session.Evaluator.Evaluate( stop, Text( arguments, "value" ), item.Type, cancellation );

        item.Write( value );
        return Show( stop, "value", item.Read(), item.Type, source: item.Source );
    }

    // Expressions

    private JsonObject Evaluate( JsonObject arguments, CancellationToken cancellation )
    {
        var stop = FindFrame( arguments ) ?? throw new RequestException( "The variables are only known in the function where the script stopped." );
        var text = Text( arguments, "expression" ) ?? "";
        var context = Text( arguments, "context" );

        // Pointing at code must not run it
        if ( context == "hover" && !HoverPattern().IsMatch( text ) )
            throw new RequestException( "Only variables and their members are shown here." );

        var (value, source) = _session.Evaluator.Evaluate( stop, text, cancellation );

        return Show( stop, "result", value, source.Type, source: source, isComplete: context is "repl" or "clipboard" );
    }

    [GeneratedRegex( @"^\s*[\p{L}_]\w*(\s*\??\.\s*[\p{L}_]\w*|\s*\[\s*(\w+|""[^""]*"")\s*\])*\s*$" )]
    private static partial Regex HoverPattern();

    // Arguments

    private static string Text( JsonObject from, string name ) => from?[name] is JsonValue value && value.TryGetValue( out string text ) ? text : null;
    private static bool Flag( JsonObject from, string name, bool otherwise ) => from[name] is JsonValue value && value.TryGetValue( out bool flag ) ? flag : otherwise;
    private static int? Number( JsonObject from, string name ) => from[name] is JsonValue value && value.TryGetValue( out int number ) ? number : null;
    private static IReadOnlyList<string> Texts( JsonObject from, string name ) => [.. (from[name] as JsonArray ?? []).Select( item => (string) item ).Where( item => !string.IsNullOrWhiteSpace( item ) )];
}
