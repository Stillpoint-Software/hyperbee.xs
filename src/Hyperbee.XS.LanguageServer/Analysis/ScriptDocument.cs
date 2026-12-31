using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.LanguageServer.Completion;
using Hyperbee.XS.LanguageServer.Names;

namespace Hyperbee.XS.LanguageServer.Analysis;

/// <summary>
/// A script that is open in the editor. It keeps the packages that the script loaded, so that each
/// key press only costs a parse.
/// </summary>
internal sealed class ScriptDocument
{
    // Deeply nested code takes a lot of stack, and running out of it would end the server. A 32-bit process has about 2 GB
    // for everything, and each script that is read at the same time has a stack.
    private static readonly int StackSize = (IntPtr.Size == 8 ? 256 : 64) * 1024 * 1024;

    private readonly Lock _sync = new();
    private LaunchTypes? _types;
    private LaunchAssemblies? _assemblies;
    private Workbench? _current;

    // Loading an application takes time, so it waits until something needs the types

    private Workbench Bench => _current ??= new Workbench( _types, _types == null ? null : _assemblies ??= new LaunchAssemblies( _types ) );

    /// <summary>
    /// The name of the context that has the application, for tests.
    /// </summary>
    internal string? ContextName => _assemblies?.ContextName;

    /// <summary>
    /// Takes the types of a launch configuration, or null for none.
    /// </summary>
    public void Use( LaunchTypes? types )
    {
        lock ( _sync )
        {
            _types = types;
            Forget();
        }
    }

    /// <summary>
    /// Looks for a new build of the application and the references. Asked again and again, it says yes once
    /// for each, when the files are written.
    /// </summary>
    public bool ReadChangedFiles()
    {
        // A check that runs can take a while, and this is asked again soon

        if ( !_sync.TryEnter() )
            return false;

        try
        {
            if ( _assemblies?.HaveChanged() != true )
                return false;

            Forget();
            return true;
        }
        finally
        {
            _sync.Exit();
        }
    }

    private void Forget()
    {
        _assemblies?.Unload();
        _assemblies = null;
        _current = null;
    }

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

            if ( Bench.Packages.Missing.Count > 0 )
                return Bench.Packages.Missing.ToArray();

            return error == null
                ? [.. warnings.Select( warning => ProblemFactory.Create( text, warning ) )]
                : [ProblemFactory.Create( text, error ), .. DescribeMissing( text )];
        } );
    }

    // What the launch configuration names and is not there can be the reason for the error

    private IEnumerable<Problem> DescribeMissing( string text )
    {
        if ( Bench.Problems.Count == 0 )
            return [];

        var end = text.AsSpan().IndexOfAny( '\r', '\n' );
        return [new Problem( 0, end < 0 ? text.Length : end, ProblemSeverity.Warning, $"The launch configuration '{_types!.Name}' could not give all its types. {string.Join( " ", Bench.Problems )}" )];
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

            return error == null && Bench.Packages.Missing.Count == 0 ? locations : null;
        } );
    }

    /// <summary>
    /// Finds what can be written at a place in a script.
    /// </summary>
    public CompletionList Complete( string text, int offset, CancellationToken cancellation = default ) =>
        Run( () => FindCompletion( text, offset, cancellation ) );

    /// <summary>
    /// Says what the word at a place in a script is, or null when there is nothing to say. Nothing of the script runs.
    /// </summary>
    public Hover? Describe( string text, int offset, CancellationToken cancellation = default ) =>
        Run( () => HoverFinder.Find( text, offset, place => FindCompletion( text, place, cancellation ) ) );

    /// <summary>
    /// Finds where the script declares the name at a place, or null when it doesn't. Below an error, no name is known.
    /// </summary>
    public ScriptName? FindDeclaration( string text, int offset, CancellationToken cancellation = default ) =>
        IsTooDeep( text ) ? null : Run( () => ReadNames( text, cancellation ).FindDeclaration( offset ) );

    /// <summary>
    /// Finds the name at a place that can get another name, or says why there is none.
    /// </summary>
    public (ScriptName? Name, string? Refusal) FindName( string text, int offset, CancellationToken cancellation = default ) =>
        IsTooDeep( text ) ? (null, TooDeep) : Run( () => CreateRenamer( cancellation ).Find( text, offset ) );

    /// <summary>
    /// Gives the name at a place another name, everywhere in the script.
    /// </summary>
    public Renaming Rename( string text, int offset, string newName, CancellationToken cancellation = default ) =>
        IsTooDeep( text ) ? new Renaming( [], TooDeep ) : Run( () => CreateRenamer( cancellation ).Rename( text, offset, newName ) );

    private static readonly string TooDeep = $"The script has more than {ScriptLexer.MaxDepth} brackets inside each other, so the editor doesn't read it.";

    private static bool IsTooDeep( string text ) => ScriptLexer.Read( text ).TooDeep != null;

    private Renamer CreateRenamer( CancellationToken cancellation ) => new( Bench.Config, text => ReadNames( text, cancellation ) );

    /// <summary>
    /// Finds the names of a script, and where each is declared.
    /// </summary>
    internal NameTable ReadNames( string text, CancellationToken cancellation = default )
    {
        NameCollector names = null!;
        var error = Parse( text, null, null, cancellation, createNames: () => names = new NameCollector() );

        return new NameTable( names.GetNames(), error );
    }

    private CompletionList FindCompletion( string text, int offset, CancellationToken cancellation )
    {
        return CompletionFinder.Find( text, offset, Probe, () => Bench.Types );

        (CaretWatch Watch, Exception? Error) Probe( string script )
        {
            CaretWatch? watch = null;

            var error = Parse( script, () =>
            {
                var scope = new ParseScope();
                scope.EnterScope( FrameType.Method );
                Bench.Resolver.Watch = watch = new CaretWatch( scope );
                return scope;
            }, null, cancellation );

            Bench.Resolver.Watch = null;
            return (watch!, error);
        }
    }

    private Exception? Parse( string text, Func<ParseScope>? createScope, List<XsWarning>? warnings, CancellationToken cancellation, Func<XsDebugger>? createDebugger = null, Func<NameCollector>? createNames = null )
    {
        while ( true )
        {
            var isNew = !Bench.IsUsed;
            var error = Bench.Parse( text, createScope?.Invoke(), warnings, cancellation, createDebugger?.Invoke(), createNames?.Invoke() );

            // Types that were looked up stay as they were found, so other packages need a new start.
            // With an error, the script may not have got to all its packages.

            if ( isNew || !Bench.Packages.IsLate && (error != null || !Bench.Packages.HasOthers) )
                return error;

            warnings?.Clear();
            _current = null;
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

        public XsConfig Config { get; }
        private TypeCatalog? _types;

        public ScriptResolver Resolver { get; }
        public InstalledPackages Packages { get; } = new();
        public bool IsUsed { get; private set; }

        public TypeCatalog Types => _types ??= new TypeCatalog( Resolver.ReferenceManager.Assemblies );

        /// <summary>
        /// Why some types of the launch configuration are not known.
        /// </summary>
        public IReadOnlyList<string> Problems { get; }

        public Workbench( LaunchTypes? types, LaunchAssemblies? assemblies )
        {
            var references = new ReferenceManager().AddReference( assemblies?.Assemblies ?? [] );

            if ( assemblies != null )
                references.ShareWithPackages( assemblies.FindForPackage );

            Resolver = new ScriptResolver( references );

            Problems =
            [
                .. assemblies?.Problems ?? [],
                .. (types?.Packages ?? []).Where( package => !Packages.TryLoad( Resolver, package ) ).Select( package => $"The package '{package}' is not on this computer. Run the script once to download it." )
            ];

            Config = new XsConfig( Resolver )
            {
                Extensions = [.. XsExtensions.Extensions().Where( extension => extension is not PackageParseExtension ), Packages]
            };

            _parser = new XsParser( Config );
        }

        public Exception? Parse( string text, ParseScope? scope, List<XsWarning>? warnings, CancellationToken cancellation, XsDebugger? debugger, NameCollector? names )
        {
            Packages.Start();

            try
            {
                _parser.Parse( text, scope, new XsCompileOptions { Warnings = warnings, ParseCancellation = cancellation, Debugger = debugger, Names = names } );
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
