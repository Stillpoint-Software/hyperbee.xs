using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using NuGet.Common;
using NuGet.Packaging.Signing;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// What the client wants to run.
/// </summary>
internal sealed record LaunchSettings
{
    public string Program { get; init; }
    public string Folder { get; init; }
    public bool StopOnEntry { get; init; }
    public bool NoDebug { get; init; }
    public IReadOnlyList<string> References { get; init; } = [];
    public IReadOnlyList<string> Packages { get; init; } = [];
    public IReadOnlyList<string> Configuration { get; init; } = [];
    public ServiceSettings Services { get; init; }
}

/// <summary>
/// Where the client wants a breakpoint, with lines and columns from 1. The column can be missing.
/// </summary>
internal sealed record BreakpointRequest( int Line, int? Column )
{
    public string Condition { get; init; }
    public string HitCondition { get; init; }
    public string LogMessage { get; init; }
}

/// <summary>
/// Where a breakpoint is, or no location when the script can't stop there.
/// </summary>
internal sealed record PlacedBreakpoint( int Id, BreakpointRequest Request, DebugLocation? Location )
{
    /// <summary>
    /// When it stops, or null for always.
    /// </summary>
    public BreakpointRule Rule { get; init; }

    /// <summary>
    /// What is wrong with the request, or null.
    /// </summary>
    public string Problem { get; init; }
}

/// <summary>
/// One run of a script in this process, with its breakpoints, steps and stops.
/// </summary>
internal sealed class ScriptSession( ProtocolConnection connection, StandardStreams streams ) : IErrorListener
{
    // Room for a script that calls itself often, because the checks for the debugger take some. In a 32-bit process a call
    // takes about a third of it. With the same size there, calls without end take very long, because each garbage
    // collection reads the whole stack.
    private static readonly int StackSize = (IntPtr.Size == 8 ? 16 : 4) * 1024 * 1024;

    // An error shows this many calls, and the script that made the first one
    private const int MaxCalls = 20;

    // VS Code waits 2 seconds for the end of a session, and then ends the process
    private static readonly TimeSpan LeaveTime = TimeSpan.FromSeconds( 1.5 );

    // Why the condition stopped the script, for the handler that runs right after it
    [ThreadStatic]
    private static string _reason;

    private readonly Lock _gate = new();
    private readonly SortedDictionary<int, ScriptStop> _stops = [];
    private readonly HashSet<DebugLocation> _locations = [];
    private readonly ConditionalWeakTable<Exception, DebugFrame> _thrown = new();
    private readonly ConditionalWeakTable<Exception, ErrorPlace> _errors = new(); // the ones that came out of a statement
    private readonly ConditionalWeakTable<Exception, object> _shown = new(); // the ones that stopped the script

    private List<ScriptStep> _steps = [];
    private List<PlacedBreakpoint> _breakpoints = [];
    private string _pending; // the reason for a stop at the next statement: entry or pause
    private int _lastBreakpointId;
    private bool _hasStarted;
    private bool _hasEnded;
    private volatile bool _stopsAtAll;
    private volatile bool _stopsAtUncaught;

    private LaunchSettings _settings;
    private XsDebugger _debugger;
    private Delegate _run;
    private volatile ScriptServices _services;
    private Task _disposal;

    /// <summary>
    /// Shows the text of a log point, and the line that it is on.
    /// </summary>
    public required Action<string, int> Log { private get; init; }

    public ScriptEvaluator Evaluator { get; private set; }
    public string Program => _settings?.Program;

    // Loading

    /// <summary>
    /// Reads the script, so that <see cref="Start"/> can run it.
    /// </summary>
    /// <exception cref="RequestException">The script can't run.</exception>
    public void Load( LaunchSettings settings )
    {
        if ( !File.Exists( settings.Program ) )
            throw new RequestException( $"The script '{settings.Program}' does not exist." );

        if ( !Directory.Exists( settings.Folder ) )
            throw new RequestException( $"The folder '{settings.Folder}' does not exist." );

        _settings = settings;
        Environment.CurrentDirectory = settings.Folder;

        _services = new ScriptServices( settings );

        var config = CreateConfig( settings, _services );
        var warnings = new List<XsWarning>();

        if ( !settings.NoDebug )
        {
            Evaluator = new ScriptEvaluator( config, _services );

            _debugger = new XsDebugger
            {
                BreakMode = BreakMode.Statements,
                Breakpoints = [],
                TrackCalls = true,
                Locations = _locations,
                Handler = Stop,
                FunctionHandler = CheckStack
            };
        }

        try
        {
            var options = new XsCompileOptions { Debugger = _debugger, ScriptName = settings.Program, Warnings = warnings };
            var script = new XsParser( config ).Parse( File.ReadAllText( settings.Program ), null, options );

            if ( script.Type.IsByRefLike )
                throw new RequestException( "The result of the script is a span, which can't be shown. Copy its items first, as in 'ToArray()'." );

            _run = _services.Compile( _debugger == null ? script : ErrorStops.AddTo( script, this ) );
        }
        catch ( SyntaxException exception )
        {
            throw new RequestException( $"{Place( exception.Line, exception.Column )}: {TextOf( exception )}" );
        }
        catch ( Exception exception ) when ( exception is not RequestException )
        {
            throw new RequestException( $"The script can't be compiled. {ReasonOf( exception )}" );
        }

        foreach ( var warning in warnings )
            connection.SendOutput( "console", $"{Place( warning.Line, warning.Column )}: warning: {warning.Message}\n" );

        if ( settings.StopOnEntry )
            StopAtNext( "entry" );
    }

    private static XsConfig CreateConfig( LaunchSettings settings, ScriptServices services )
    {
        var references = new ReferenceManager().AddReference( services.Assemblies );

        foreach ( var reference in settings.References )
        {
            try
            {
                // A second copy of an assembly of the application would have other types

                var file = Path.GetFullPath( reference, settings.Folder );
                references.AddReference( services.Find( file ) ?? references.LoadFromAssemblyPath( file ) );
            }
            catch ( Exception exception ) when ( exception is IOException or BadImageFormatException )
            {
                throw new RequestException( $"The reference '{reference}' can't be loaded. {exception.Message}" );
            }
        }

        var resolver = TypeResolver.Create( references );

        foreach ( var package in settings.Packages )
        {
            // "Name" or "Name:1.2.3", as in the package directive

            var parts = package.Split( ':', 2, StringSplitOptions.TrimEntries );

            try
            {
                PackageParseExtension.Resolve( parts[0], parts.Length == 2 ? parts[1].Trim( '"' ) : null, resolver ).GetAwaiter().GetResult();
            }
            catch ( Exception exception )
            {
                throw new RequestException( $"The package '{package}' can't be loaded. {ReasonOf( exception )}" );
            }
        }

        return new XsConfig( resolver ) { Extensions = [.. XsExtensions.Extensions()] };
    }

    /// <summary>
    /// The message of an error. NuGet gives the reasons why it refuses the signature of a package apart, and no message.
    /// </summary>
    internal static string ReasonOf( Exception exception )
    {
        for ( var inner = exception; inner != null; inner = inner.InnerException )
        {
            if ( inner is not SignatureException { Results: { } results } )
                continue;

            var reasons = results.SelectMany( result => result.Issues ).Where( issue => issue.Level == LogLevel.Error ).Select( issue => $"{issue.Code}: {issue.Message}" ).Distinct().ToArray();

            if ( reasons.Length > 0 )
                return string.Join( " ", reasons );
        }

        return exception.Message;
    }

    // Running

    public void Start()
    {
        lock ( _gate )
        {
            if ( _run == null || _hasStarted )
                return;

            _hasStarted = true;
        }

        if ( _debugger != null )
            AppDomain.CurrentDomain.FirstChanceException += ( _, args ) => KeepPlace( args.Exception );

        // A script can end the process, and an error on a thread of its own does too

        AppDomain.CurrentDomain.ProcessExit += ( _, _ ) => End( Environment.ExitCode );
        AppDomain.CurrentDomain.UnhandledException += ( _, args ) =>
        {
            if ( args.ExceptionObject is Exception exception )
            {
                StopAtUncaught( exception );
                Report( exception );
            }

            End( 1 );
        };

        new Thread( Run, StackSize ) { IsBackground = true, Name = "Script" }.Start();
    }

    private void Run()
    {
        var exitCode = 0;

        try
        {
            var hasResult = _run.Method.ReturnType != typeof( void );
            var result = StateExtensions.WaitForResultAsync( ScriptCall.Run( _run ) ).GetAwaiter().GetResult();

            if ( hasResult && result != null )
                connection.SendOutput( "console", $"Result: {StateExtensions.Describe( result )}\n" );
        }
        catch ( Exception exception ) when ( StopAtUncaught( exception ) )
        {
            Report( exception );
            exitCode = 1;
        }

        try
        {
            DisposeServices().GetAwaiter().GetResult();
        }
        catch ( Exception exception )
        {
            Report( exception );
        }

        End( exitCode );
    }

    private void End( int exitCode )
    {
        lock ( _gate )
        {
            if ( _hasEnded )
                return;

            _hasEnded = true;
        }

        streams.Drain();
        connection.SendEvent( "exited", new JsonObject { ["exitCode"] = exitCode } );
        connection.SendEvent( "terminated" );
    }

    /// <summary>
    /// The client has gone, so nobody needs to hear how the script ends. The services end before the process does,
    /// but one that takes too long is left behind.
    /// </summary>
    public void Leave()
    {
        lock ( _gate )
            _hasEnded = true;

        if ( _services == null )
            return;

        try
        {
            DisposeServices().Wait( LeaveTime );
        }
        catch ( AggregateException exception )
        {
            Report( exception.InnerException );
        }
    }

    // The script can end while the client stops it

    private Task DisposeServices()
    {
        lock ( _gate )
            return _disposal ??= Task.Factory.StartNew( _services.Dispose, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default );
    }

    // .NET ends the process when the stack is full, and nobody can say why any more

    private static void CheckStack( FunctionCall call )
    {
        if ( call.Kind == FunctionCallKind.Enter && !ScriptEvaluator.HasStack )
            throw new InsufficientExecutionStackException( $"{(call.Name == null ? "A function" : $"The function '{call.Name}'")} was called too deep, inside {call.Depth - 1} other calls. A function that calls itself needs an end." );
    }

    // The place of an error is known only when it is thrown, before the calls end

    private void KeepPlace( Exception exception )
    {
        if ( !ScriptEvaluator.IsInspecting && _debugger.CurrentFrame is { } frame )
            _thrown.TryAdd( exception, frame );
    }

    private void Report( Exception exception )
    {
        var text = new StringBuilder( $"{exception.GetType().FullName}: {exception.Message}\n" );

        for ( var inner = exception.InnerException; inner != null; inner = inner.InnerException )
            text.Append( $" ---> {inner.GetType().FullName}: {inner.Message}\n" );

        if ( _thrown.TryGetValue( exception, out var frame ) )
            text.Append( CallsOf( frame ) );

        connection.SendOutput( "stderr", text.ToString() );
    }

    /// <summary>
    /// The calls that led to a place, one on each line.
    /// </summary>
    public string CallsOf( DebugFrame frame )
    {
        var text = new StringBuilder();

        for ( var count = 0; frame != null; frame = frame.Caller, count++ )
        {
            if ( count == MaxCalls && frame.Depth > 1 )
            {
                text.Append( $"   ... {frame.Depth} more calls\n" );

                while ( frame.Depth > 0 )
                    frame = frame.Caller;
            }

            text.Append( $"   at {NameOf( frame )} in {Place( frame.Line, frame.Column )}\n" );
        }

        return text.ToString();
    }

    // Exceptions

    /// <summary>
    /// Whether the script stops at each exception that comes out of one of its statements, and at the ones that nothing catches.
    /// </summary>
    public (bool All, bool Uncaught) StopsAtExceptions
    {
        get => (_stopsAtAll, _stopsAtUncaught);
        set => (_stopsAtAll, _stopsAtUncaught) = value;
    }

    // The innermost statement comes first. The ones around it have less to tell about the same exception.

    bool IErrorListener.Wants( Exception exception ) =>
        (_stopsAtAll || _stopsAtUncaught) && !ScriptEvaluator.IsInspecting && _debugger.CurrentFrame != null && !_errors.TryGetValue( exception, out _ );

    bool IErrorListener.Stop( Exception exception, IReadOnlyDictionary<string, ParameterExpression> definitions, Dictionary<string, object> values )
    {
        var place = new ErrorPlace( _debugger.CurrentFrame, definitions, values );

        // Whether something catches it shows only later, so the place is kept

        _errors.TryAdd( exception, place );

        if ( _stopsAtAll )
            Stop( new ScriptError( exception, place, IsUncaught: false ) );

        return false;
    }

    // Runs before a finally does. Always true, so that the caller goes on with the exception.

    private bool StopAtUncaught( Exception exception )
    {
        if ( (_stopsAtAll || _stopsAtUncaught) && _debugger != null )
        {
            if ( _errors.TryGetValue( exception, out var place ) || (_thrown.TryGetValue( exception, out var frame ) && (place = ErrorPlace.Of( frame )) != null) )
                Stop( new ScriptError( exception, place, IsUncaught: true ) );
        }

        return true;
    }

    private void Stop( ScriptError error )
    {
        if ( !_shown.TryAdd( error.Exception, error ) )
            return;

        ScriptStop stop;

        lock ( _gate )
        {
            if ( _hasEnded )
                return;

            // A step that comes through here ends here

            _steps = [.. _steps.Where( step => !step.Follows( error.Place.Frame ) )];
            _pending = null;
            UpdateCondition();

            stop = new ScriptStop( NextThreadId(), error );
            _stops.Add( stop.ThreadId, stop );
        }

        Wait( stop, new JsonObject
        {
            ["reason"] = "exception",
            ["description"] = error.IsUncaught ? "Paused on an exception that nothing catches" : "Paused on an exception",
            ["text"] = $"{error.Exception.GetType().FullName}: {error.Exception.Message}"
        } );
    }

    public static string NameOf( DebugFrame frame ) => frame.Depth == 0 ? "(script)" : frame.Name ?? "(function)";

    private string Place( int line, int column ) => $"{_settings.Program}:{line}:{column}";

    // The message of a syntax error ends with the place and the line of the script

    public static string TextOf( SyntaxException exception )
    {
        var end = exception.Message.LastIndexOf( $"\n({exception.Line} {exception.Column})\n", StringComparison.Ordinal );
        return end < 0 ? exception.Message : exception.Message[..end];
    }

    // Breakpoints

    /// <summary>
    /// Replaces the breakpoints. One where no statement starts moves to the next statement.
    /// </summary>
    public IReadOnlyList<PlacedBreakpoint> SetBreakpoints( IEnumerable<BreakpointRequest> requests )
    {
        lock ( _gate )
        {
            // The client sends all of them for each change, and one that stays goes on counting

            var before = _breakpoints.ToList();

            _breakpoints = [.. requests.Select( request =>
            {
                var same = before.FirstOrDefault( breakpoint => breakpoint.Request == request );

                if ( same == null )
                    return Place( request );

                before.Remove( same );
                return same;
            } )];

            if ( _debugger != null )
                _debugger.Breakpoints = [.. _breakpoints.Select( breakpoint => breakpoint.Location ).OfType<DebugLocation>().Distinct().Select( location => new XsDebugger.Breakpoint( location.Line, new( location.Column, location.Column ) ) )];

            return _breakpoints;
        }
    }

    private PlacedBreakpoint Place( BreakpointRequest request )
    {
        var id = ++_lastBreakpointId;

        try
        {
            return new PlacedBreakpoint( id, request, BreakpointPlace.Find( _locations, request.Line, request.Column ) ) { Rule = BreakpointRule.Create( request ) };
        }
        catch ( RequestException exception )
        {
            return new PlacedBreakpoint( id, request, null ) { Problem = exception.Message };
        }
    }

    /// <summary>
    /// The breakpoints at a place that stop the script now, or null when there is none at all, as at debug().
    /// </summary>
    private List<PlacedBreakpoint> FindHits( DebugBreak info )
    {
        PlacedBreakpoint[] placed;

        lock ( _gate )
            placed = [.. _breakpoints.Where( breakpoint => breakpoint.Location is { } location && location.Line == info.Line && location.Column == info.Column )];

        if ( placed.Length == 0 )
            return null;

        // Each of them counts its hits, so all of them are asked

        var hits = new List<PlacedBreakpoint>();

        foreach ( var breakpoint in placed )
        {
            try
            {
                if ( breakpoint.Rule == null || breakpoint.Rule.Stops( info, Evaluator, out var log ) )
                    hits.Add( breakpoint );
                else if ( log != null )
                    Log( log, info.Line );
            }
            catch ( RequestException exception )
            {
                connection.SendOutput( "stderr", $"{Place( info.Line, info.Column )}: {exception.Message}\n" );
                hits.Add( breakpoint );
            }
        }

        return hits;
    }

    // Stopping and going on

    private void StopAtNext( string reason )
    {
        lock ( _gate )
        {
            _pending = reason;
            UpdateCondition();
        }
    }

    public void Pause() => StopAtNext( "pause" );

    // Without a step there is no condition, so that the script runs at full speed

    private void UpdateCondition()
    {
        if ( _debugger != null )
            _debugger.StopCondition = _pending != null || _steps.Count > 0 ? EndsStep : null;
    }

    private bool EndsStep( DebugFrame frame )
    {
        if ( ScriptEvaluator.IsInspecting )
            return false;

        lock ( _gate )
        {
            if ( _steps.Any( step => step.EndsAt( frame ) ) )
            {
                _reason = "step";
                return true;
            }

            if ( _pending == null )
                return false;

            _reason = _pending;
            return true;
        }
    }

    private void Stop( DebugBreak info )
    {
        var reason = _reason;
        _reason = null;

        if ( ScriptEvaluator.IsInspecting )
            return;

        var hits = reason == null ? FindHits( info ) : [];

        if ( reason == null && hits is { Count: 0 } )
        {
            // A step or a pause can end here all the same

            if ( !EndsStep( info.Frame ) )
                return;

            (reason, _reason) = (_reason, null);
        }

        ScriptStop stop;

        lock ( _gate )
        {
            // Two threads can get to the end of one step, or to one pause, at the same time

            if ( _hasEnded || (reason == "step" && !_steps.Any( step => step.EndsAt( info.Frame ) )) || (reason is "pause" or "entry" && _pending != reason) )
                return;

            _steps = [.. _steps.Where( step => !step.Follows( info.Frame ) )];
            _pending = null;
            UpdateCondition();

            stop = new ScriptStop( NextThreadId(), info );
            _stops.Add( stop.ThreadId, stop );
        }

        var body = new JsonObject { ["reason"] = reason ?? "breakpoint" };

        if ( hits is { Count: > 0 } )
            body["hitBreakpointIds"] = new JsonArray( [.. hits.Select( hit => (JsonNode) hit.Id )] );
        else if ( reason == null )
            body["description"] = "Paused on debug()";

        Wait( stop, body );
    }

    // A client sees one thread, unless more of them stand still

    private int NextThreadId()
    {
        var threadId = 1;

        while ( _stops.ContainsKey( threadId ) )
            threadId++;

        return threadId;
    }

    private void Wait( ScriptStop stop, JsonObject body )
    {
        body["threadId"] = stop.ThreadId;
        body["allThreadsStopped"] = false;

        connection.SendEvent( "stopped", body );

        stop.Wait();
        stop.Dispose();
    }

    public ScriptStop FindStop( int threadId )
    {
        lock ( _gate )
            return _stops.TryGetValue( threadId, out var stop ) ? stop : throw new RequestException( "The script is not stopped." );
    }

    public IReadOnlyList<int> StoppedThreads
    {
        get
        {
            lock ( _gate )
                return [.. _stops.Keys];
        }
    }

    /// <summary>
    /// Lets the script go on, up to the end of a step when there is one.
    /// </summary>
    public void GoOn( ScriptStop stop, StepKind? kind )
    {
        lock ( _gate )
        {
            if ( !_stops.Remove( stop.ThreadId ) )
                return;

            if ( kind != null )
                _steps = [.. _steps, new ScriptStep( kind.Value, stop.Frame )];

            UpdateCondition();
        }

        stop.GoOn();
    }
}
