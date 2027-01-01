using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Runs code with the variables of a stop.
/// </summary>
internal sealed class ScriptEvaluator( XsConfig config, ScriptServices services )
{
    private const string Target = "__value";

    /// <summary>
    /// How long code of the debugger can take when the script waits for it.
    /// </summary>
    public static readonly TimeSpan MaxTime = TimeSpan.FromSeconds( 5 );

    // The stack that code of the debugger can use. It is what .NET gives a thread on Windows, while one on Linux has more,
    // and the thread of the script has much more. Calls without end take too long there: each garbage collection reads the
    // whole stack.
    private const int MaxStack = 1536 * 1024;

    // Where the stack was when the code of the debugger began, or 0
    [ThreadStatic]
    private static nint _stackStart;

    // When the code that the script waits for has to end, or 0
    [ThreadStatic]
    private static long _deadline;

    private const string NoSpans = "The debugger can't show a span. Copy its items first, as in 'ToArray()'.";

    private static readonly AsyncLocal<bool> Inspecting = new();

    private readonly Lock _gate = new();
    private readonly XsParser _parser = new( config );

    /// <summary>
    /// Whether the code that asks runs for the debugger, and not for the script. It never stops.
    /// </summary>
    public static bool IsInspecting
    {
        get => Inspecting.Value;
        set
        {
            Inspecting.Value = value;
            _stackStart = value ? StackPlace() : 0;
        }
    }

    /// <summary>
    /// Whether there is room on the stack for another call.
    /// </summary>
    public static bool HasStack => RuntimeHelpers.TryEnsureSufficientExecutionStack() && (_stackStart == 0 || _stackStart - StackPlace() < MaxStack);

    [MethodImpl( MethodImplOptions.NoInlining )]
    private static unsafe nint StackPlace()
    {
        byte here;
        return (nint) (&here);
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

        foreach ( var (name, definition) in ToVariables( stop.Definitions ) )
            scope.Variables.Add( name, definition );

        if ( targetType != null )
            scope.Variables.Add( Target, Expression.Variable( targetType, Target ) );

        var before = stop.Values;
        var state = new Dictionary<string, object>( before );
        var options = CreateOptions( cancellation.ThrowIfCancellationRequested );
        var source = Parse( text, code => _parser.ParseWithState( code, scope, state, options ) );

        if ( source.Type.IsByRefLike )
            throw new RequestException( NoSpans );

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

    // Code that runs often

    /// <summary>
    /// Code that takes the variables of a place in the script. A change to one of them is lost.
    /// </summary>
    public delegate object CompiledCode( IReadOnlyDictionary<string, object> variables );

    /// <summary>
    /// Compiles code for a place in the script, to run it with <see cref="Run{T}"/> each time the script gets there.
    /// </summary>
    /// <param name="definitions">The variables of that place.</param>
    /// <param name="text">The code.</param>
    /// <param name="type">The type that the code has to give, or null for any.</param>
    /// <exception cref="RequestException">The code is wrong.</exception>
    public CompiledCode Compile( IReadOnlyDictionary<string, ParameterExpression> definitions, string text, Type type )
    {
        definitions = ToVariables( definitions );

        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );

        foreach ( var (name, definition) in definitions )
            scope.Variables.Add( name, definition );

        scope.Variables.Push(); // for the variables that the code declares itself

        var options = CreateOptions( () =>
        {
            if ( _deadline != 0 && Environment.TickCount64 > _deadline )
                throw new RequestException( $"This took more than {MaxTime.TotalSeconds} seconds." );
        } );

        var source = Parse( text, code => _parser.Parse( code, scope, options ) );

        if ( type != null && source.Type != type )
            throw new RequestException( $"It gives {(source.Type == typeof( void ) ? "nothing" : WithArticle( DebugValue.TypeName( source.Type, source ) ))}, and not true or false." );

        if ( source.Type.IsByRefLike )
            throw new RequestException( NoSpans );

        // The code can declare variables of its own

        var values = Expression.Parameter( typeof( IReadOnlyDictionary<string, object> ), "values" );
        var own = scope.Variables.EnumerateItems( Collections.LinkedNode.All ).Select( item => item.Value ).Except( definitions.Values );

        var body = Expression.Block(
            typeof( object ),
            definitions.Values.Concat( own ).Distinct(),
            [
                .. definitions.Select( item => Expression.Assign( item.Value, Expression.Call( ReadMethod.MakeGenericMethod( item.Value.Type ), values, Expression.Constant( item.Key ) ) ) ),
                source.Type == typeof( void ) ? Expression.Block( source, Expression.Constant( null ) ) : Expression.Convert( source, typeof( object ) )
            ] );

        return (CompiledCode) services.Compile( Expression.Lambda<CompiledCode>( body, values ) ).DynamicInvoke();
    }

    // The code works on copies of the variables, so a "ref" parameter is a variable like any other there. As a
    // parameter, only its own function could use it.

    private static Dictionary<string, ParameterExpression> ToVariables( IReadOnlyDictionary<string, ParameterExpression> definitions ) =>
        definitions.ToDictionary( item => item.Key, item => item.Value.IsByRef ? Expression.Variable( item.Value.Type, item.Value.Name ).WithTupleNames( item.Value ) : item.Value );

    private static readonly MethodInfo ReadMethod = typeof( ScriptEvaluator ).GetMethod( nameof( Read ), BindingFlags.NonPublic | BindingFlags.Static );

    // A function that does not reach a variable has no value for it

    private static T Read<T>( IReadOnlyDictionary<string, object> values, string name ) => values.TryGetValue( name, out var value ) && value is T found ? found : default;

    private static string WithArticle( string type ) => $"{("aeiou".Contains( type[0] ) ? "an" : "a")} {type}";

    /// <summary>
    /// Runs code on the thread of the script, which waits for it.
    /// </summary>
    public T Run<T>( CompiledCode code, IReadOnlyDictionary<string, object> variables, Func<object, T> read )
    {
        IsInspecting = true;
        _deadline = Environment.TickCount64 + (long) MaxTime.TotalMilliseconds;

        try
        {
            return read( code( variables ) );
        }
        finally
        {
            _deadline = 0;
            IsInspecting = false;
        }
    }

    /// <inheritdoc cref="Run{T}"/>
    public object Run( CompiledCode code, IReadOnlyDictionary<string, object> variables ) => Run( code, variables, value => value );

    // Code that nobody waits for any more ends at its next statement, such as one in a loop

    private static XsCompileOptions CreateOptions( Action check ) => new()
    {
        Debugger = new XsDebugger
        {
            BreakMode = BreakMode.Statements,
            Breakpoints = [],
            Handler = _ => { },
            StopCondition = _ =>
            {
                check();
                return false;
            }
        }
    };

    // A person writes an expression without the ';' of a statement. After some forms, such as a block,
    // there can't be one.

    private Expression Parse( string text, Func<string, Expression> parse )
    {
        text = text.Trim();

        lock ( _gate )
        {
            if ( text.EndsWith( '}' ) )
            {
                try
                {
                    return parse( text );
                }
                catch ( SyntaxException )
                {
                    // Such as "new int[] { 1, 2 }"
                }
            }

            try
            {
                return parse( text.EndsWith( ';' ) ? text : $"{text};" );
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
