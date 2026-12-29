using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.LanguageServer.Completion;

namespace Hyperbee.XS.LanguageServer.Analysis;

/// <summary>
/// A script that is open in the editor. It keeps the packages that the script loaded, so that each
/// key press only costs a parse.
/// </summary>
internal sealed class ScriptDocument
{
    // Deeply nested code takes a lot of stack, and running out of it would end the server
    private const int StackSize = 256 * 1024 * 1024;

    private readonly Lock _sync = new();
    private Workbench _bench = new();

    /// <summary>
    /// Finds the mistakes in a script. The parser stops at the first error, and gives warnings only
    /// when there is none.
    /// </summary>
    public IReadOnlyList<Problem> Analyze( string text, CancellationToken cancellation = default )
    {
        if ( ScriptLexer.Read( text ).TooDeep is { } bracket )
            return [new Problem( bracket.Start, bracket.End, ProblemSeverity.Warning, $"This is inside more than {ScriptLexer.MaxDepth} brackets, so the editor doesn't check the script." )];

        return Run( () =>
        {
            var warnings = new List<XsWarning>();
            var error = Parse( text, null, warnings, cancellation );

            // What a missing package has can't be told from a mistake

            if ( _bench.Packages.Missing.Count > 0 )
                return _bench.Packages.Missing.ToArray();

            return error == null
                ? [.. warnings.Select( warning => ProblemFactory.Create( text, warning ) )]
                : [ProblemFactory.Create( text, error )];
        } );
    }

    /// <summary>
    /// Finds the places where the debugger can stop, or null when the script has an error.
    /// </summary>
    public IReadOnlyCollection<DebugLocation>? FindStops( string text, CancellationToken cancellation = default )
    {
        if ( ScriptLexer.Read( text ).TooDeep != null )
            return null;

        return Run( () =>
        {
            var locations = new HashSet<DebugLocation>();
            var error = Parse( text, null, null, cancellation, () =>
            {
                locations.Clear();
                return new XsDebugger { BreakMode = BreakMode.Statements, Locations = locations };
            } );

            return error == null && _bench.Packages.Missing.Count == 0 ? locations : null;
        } );
    }

    /// <summary>
    /// Finds what can be written at a place in a script.
    /// </summary>
    public CompletionList Complete( string text, int offset, CancellationToken cancellation = default )
    {
        return Run( () => CompletionFinder.Find( text, offset, Probe, () => _bench.Types ) );

        (CaretWatch Watch, Exception? Error) Probe( string script )
        {
            CaretWatch? watch = null;

            var error = Parse( script, () =>
            {
                var scope = new ParseScope();
                scope.EnterScope( FrameType.Method );
                _bench.Resolver.Watch = watch = new CaretWatch( scope );
                return scope;
            }, null, cancellation );

            _bench.Resolver.Watch = null;
            return (watch!, error);
        }
    }

    private Exception? Parse( string text, Func<ParseScope>? createScope, List<XsWarning>? warnings, CancellationToken cancellation, Func<XsDebugger>? createDebugger = null )
    {
        while ( true )
        {
            var isNew = !_bench.IsUsed;
            var error = _bench.Parse( text, createScope?.Invoke(), warnings, cancellation, createDebugger?.Invoke() );

            // Types that were looked up stay as they were found, so other packages need a new start.
            // With an error, the script may not have got to all its packages.

            if ( isNew || !_bench.Packages.IsLate && (error != null || !_bench.Packages.HasOthers) )
                return error;

            warnings?.Clear();
            _bench = new Workbench();
        }
    }

    private T Run<T>( Func<T> work )
    {
        lock ( _sync )
        {
            T result = default!;
            System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure = null;

            var thread = new Thread( () =>
            {
                try
                {
                    result = work();
                }
                catch ( Exception exception )
                {
                    failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture( exception );
                }
            }, StackSize );

            thread.Start();
            thread.Join();
            failure?.Throw();

            return result;
        }
    }

    /// <summary>
    /// A parser with the types that it knows.
    /// </summary>
    private sealed class Workbench
    {
        private readonly XsParser _parser;
        private TypeCatalog? _types;

        public ScriptResolver Resolver { get; } = new( new ReferenceManager() );
        public InstalledPackages Packages { get; } = new();
        public bool IsUsed { get; private set; }

        public TypeCatalog Types => _types ??= new TypeCatalog( Resolver.ReferenceManager.Assemblies );

        public Workbench()
        {
            _parser = new XsParser( new XsConfig( Resolver )
            {
                Extensions = [.. XsExtensions.Extensions().Where( extension => extension is not PackageParseExtension ), Packages]
            } );
        }

        public Exception? Parse( string text, ParseScope? scope, List<XsWarning>? warnings, CancellationToken cancellation, XsDebugger? debugger )
        {
            Packages.Start();

            try
            {
                _parser.Parse( text, scope, new XsCompileOptions { Warnings = warnings, ParseCancellation = cancellation, Debugger = debugger } );
                return null;
            }
            catch ( Exception exception ) when ( exception is not OperationCanceledException )
            {
                return exception;
            }
            finally
            {
                Packages.Finish();
                IsUsed = true;
            }
        }
    }
}
