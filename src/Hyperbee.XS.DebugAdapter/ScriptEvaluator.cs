using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Runs code with the variables of a stop.
/// </summary>
internal sealed class ScriptEvaluator( XsConfig config, ScriptServices services )
{
    private const string Target = "__value";

    private static readonly AsyncLocal<bool> Inspecting = new();

    private readonly Lock _gate = new();
    private readonly XsParser _parser = new( config );

    /// <summary>
    /// Whether the code that asks runs for the debugger, and not for the script. It never stops.
    /// </summary>
    public static bool IsInspecting
    {
        get => Inspecting.Value;
        set => Inspecting.Value = value;
    }

    /// <summary>
    /// Works out an expression. When it changes variables, the script goes on with the new values.
    /// </summary>
    /// <returns>The value, and the code that gives it, which knows the names of a tuple.</returns>
    public (object Value, Expression Source) Evaluate( ScriptStop stop, string text, CancellationToken cancellation ) => Run( stop, text, null, cancellation, out _ );

    /// <summary>
    /// Works out a value for a target of a type, with the conversions that an assignment in a script has.
    /// </summary>
    public object Evaluate( ScriptStop stop, string text, Type type, CancellationToken cancellation )
    {
        Run( stop, $"{Target} = {text}", type, cancellation, out var value );
        return value;
    }

    private (object Value, Expression Source) Run( ScriptStop stop, string text, Type targetType, CancellationToken cancellation, out object target )
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );

        foreach ( var (name, definition) in stop.Definitions )
            scope.Variables.Add( name, definition );

        if ( targetType != null )
            scope.Variables.Add( Target, Expression.Variable( targetType, Target ) );

        var before = stop.Info.Variables;
        var state = new Dictionary<string, object>( before );
        var source = Parse( text, scope, state, CreateOptions( cancellation ) );

        if ( source.Type.IsByRefLike )
            throw new RequestException( "The debugger can't show a span. Copy its items first, as in 'ToArray()'." );

        var run = services.Compile( source );

        var result = Invoke( run );

        // Nobody waits for it any more, so it changes nothing
        cancellation.ThrowIfCancellationRequested();

        foreach ( var name in stop.Definitions.Keys )
        {
            if ( !IsSame( before[name], state[name] ) )
                stop.SetVariable( name, state[name] );
        }

        target = targetType == null ? null : state[Target];
        return (result, source);
    }

    // Code that nobody waits for any more ends at its next statement, such as one in a loop

    private static XsCompileOptions CreateOptions( CancellationToken cancellation ) => new()
    {
        Debugger = new XsDebugger
        {
            BreakMode = BreakMode.Statements,
            Breakpoints = [],
            Handler = _ => { },
            StopCondition = _ =>
            {
                cancellation.ThrowIfCancellationRequested();
                return false;
            }
        }
    };

    // A person writes an expression without the ';' of a statement. After some forms, such as a block,
    // there can't be one.

    private Expression Parse( string text, ParseScope scope, Dictionary<string, object> state, XsCompileOptions options )
    {
        text = text.Trim();

        lock ( _gate )
        {
            if ( text.EndsWith( '}' ) )
            {
                try
                {
                    return _parser.ParseWithState( text, scope, state, options );
                }
                catch ( SyntaxException )
                {
                    // Such as "new int[] { 1, 2 }"
                }
            }

            try
            {
                return _parser.ParseWithState( text.EndsWith( ';' ) ? text : $"{text};", scope, state, options );
            }
            catch ( SyntaxException exception )
            {
                throw new RequestException( ScriptSession.TextOf( exception ) );
            }
        }
    }

    private static object Invoke( Delegate run )
    {
        try
        {
            return run.DynamicInvoke();
        }
        catch ( TargetInvocationException exception ) when ( exception.InnerException != null )
        {
            ExceptionDispatchInfo.Throw( exception.InnerException );
            throw;
        }
    }

    private static bool IsSame( object first, object second ) =>
        ReferenceEquals( first, second ) || (first is ValueType && second is ValueType && first.Equals( second ));
}
