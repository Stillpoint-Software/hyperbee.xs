using System.ComponentModel;
using System.Linq.Expressions;

namespace Hyperbee.XS.Core;

/// <summary>
/// A place where a script can stop for the debugger. Parsed scripts call this.
/// </summary>
[EditorBrowsable( EditorBrowsableState.Never )]
public sealed class StopPoint
{
    private readonly XsDebugger _debugger;
    private readonly BreakMode _mode;
    private readonly IReadOnlyDictionary<string, ParameterExpression> _variables;

    internal string ScriptName { get; }
    internal int Line { get; }
    internal int Column { get; }
    internal string SourceLine { get; }

    internal StopPoint( XsDebugger debugger, BreakMode mode, string scriptName, int line, int column, string sourceLine, IReadOnlyDictionary<string, ParameterExpression> variables )
    {
        _debugger = debugger;
        _mode = mode;
        _variables = variables;
        ScriptName = scriptName;
        Line = line;
        Column = column;
        SourceLine = sourceLine;
    }

    /// <summary>
    /// Whether the debugger stops here. This runs for every statement, so it allocates nothing, unless the
    /// host tracks the calls or has a condition.
    /// </summary>
    public bool Stops() => _mode == BreakMode.Call ? _debugger.StopsAtCall( this ) : _debugger.StopsAtStatement( this );

    /// <summary>
    /// Stops here. Returns the names of the variables that the debugger changed, or null for none.
    /// </summary>
    public HashSet<string> Stop( Dictionary<string, object> values )
    {
        // A function that does not reach a variable has no value for it

        var variables = values.Count == _variables.Count
            ? _variables
            : _variables.Where( item => values.ContainsKey( item.Key ) ).ToDictionary( item => item.Key, item => item.Value );

        var stop = new DebugStop( variables, values );

        try
        {
            _debugger.Break( this, values, stop );
        }
        finally
        {
            stop.End();
        }

        return stop.Changed;
    }
}

// The time that a script stands still at a stop point

internal sealed class DebugStop( IReadOnlyDictionary<string, ParameterExpression> variables, Dictionary<string, object> values )
{
    private bool _hasEnded;

    public IReadOnlyDictionary<string, ParameterExpression> Variables => variables;
    public HashSet<string> Changed { get; private set; }

    public void End() => _hasEnded = true;

    public void SetVariable( string name, object value )
    {
        if ( _hasEnded )
            throw new InvalidOperationException( "A variable can only be changed while the script is stopped." );

        if ( name == null || !variables.TryGetValue( name, out var variable ) )
            throw new ArgumentException( $"There is no variable '{name}' where the script stopped.", nameof( name ) );

        if ( XsParser.IsConstantVariable( variable ) || ParseScope.IsReadOnly( variable ) )
            throw new ArgumentException( $"The variable '{name}' can't be changed.", nameof( name ) );

        var type = variable.Type;

        if ( value == null ? type.IsValueType && Nullable.GetUnderlyingType( type ) == null : !type.IsInstanceOfType( value ) )
            throw new ArgumentException( TypeText.Describe( $"The variable '{name}' is a '{type}' and can't be set to {(value == null ? "null" : $"a '{value.GetType()}'")}." ), nameof( value ) );

        values[name] = value;
        (Changed ??= []).Add( name );
    }
}

/// <summary>
/// The start of a function in a script, for the debugger. Parsed scripts call this.
/// </summary>
[EditorBrowsable( EditorBrowsableState.Never )]
public sealed class FunctionPoint
{
    private readonly XsDebugger _debugger;

    internal string ScriptName { get; }
    internal int Line { get; }
    internal int Column { get; }

    // A function gets its name after it is read, from the variable that it is assigned to
    internal string Name { get; set; }

    internal FunctionPoint( XsDebugger debugger, string scriptName, int line, int column )
    {
        _debugger = debugger;
        ScriptName = scriptName;
        Line = line;
        Column = column;
    }

    /// <summary>
    /// Reports the start of a call. Returns its depth, or 0 when nothing is told about it.
    /// </summary>
    public int Enter() => _debugger.EnterFunction( this );

    /// <summary>
    /// Reports the end of a call that <see cref="Enter"/> reported, also when it throws.
    /// </summary>
    public void Exit( int depth )
    {
        if ( depth > 0 )
            _debugger.ExitFunction( this, depth );
    }

    internal FunctionCall CreateCall( FunctionCallKind kind, int depth ) => new()
    {
        Debugger = _debugger,
        Kind = kind,
        Name = Name,
        ScriptName = ScriptName,
        Line = Line,
        Column = Column,
        Depth = depth
    };
}
