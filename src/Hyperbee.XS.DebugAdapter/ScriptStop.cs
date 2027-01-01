using System.Linq.Expressions;

namespace Hyperbee.XS.DebugAdapter;

internal enum StepKind
{
    Over,
    Into,
    Out
}

/// <summary>
/// A step that goes on until the script gets to a statement that ends it.
/// </summary>
internal sealed record ScriptStep( StepKind Kind, DebugFrame From )
{
    // A frame goes back to its caller when it ends, and in async code it can end at any time. So a
    // statement of a caller ends each step, and one of another task does not.

    public bool EndsAt( DebugFrame frame ) => Kind switch
    {
        StepKind.Out => Has( From.Caller, frame.Id ),
        StepKind.Over => Has( From, frame.Id ),
        _ => Has( From, frame.Id ) || Has( frame, From.Id ) || IsNextCall( frame )
    };

    // Another call by the same statement, such as the next one of a function that Select calls

    private bool IsNextCall( DebugFrame frame )
    {
        for ( ; frame?.Caller != null; frame = frame.Caller )
        {
            if ( ReferenceEquals( frame.Caller, From.Caller ) )
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the frame is a part of the calls that the step goes through.
    /// </summary>
    public bool Follows( DebugFrame frame ) => Has( From, frame.Id ) || Has( frame, From.Id ) || IsNextCall( frame );

    private static bool Has( DebugFrame frame, long id )
    {
        for ( ; frame != null; frame = frame.Caller )
        {
            if ( frame.Id == id )
                return true;
        }

        return false;
    }
}

/// <summary>
/// A part of the script that stands still, and what the client asked about it.
/// </summary>
internal sealed class ScriptStop : IDebugContainer, IDisposable
{
    private readonly DebugBreak? _info; // null at an exception
    private readonly ManualResetEventSlim _goesOn = new();

    public ScriptStop( int threadId, DebugBreak info )
    {
        _info = info;
        ThreadId = threadId;
        Frame = info.Frame;
        Definitions = info.VariableDefinitions;
        Values = info.Variables;
    }

    public ScriptStop( int threadId, ScriptError error )
    {
        ThreadId = threadId;
        Error = error;
        Frame = error.Place.Frame;
        Definitions = error.Place.Definitions;
        Values = error.Place.Values;
    }

    public int ThreadId { get; }
    public DebugFrame Frame { get; }
    public IReadOnlyDictionary<string, ParameterExpression> Definitions { get; }
    public IReadOnlyDictionary<string, object> Values { get; }

    /// <summary>
    /// The exception that stopped the script, or null.
    /// </summary>
    public ScriptError Error { get; }

    public void Wait() => _goesOn.Wait();
    public void GoOn() => _goesOn.Set();
    public void Dispose() => _goesOn.Dispose();

    // The variables

    public int IndexedCount => 0;

    public IEnumerable<DebugItem> Named()
    {
        var variables = Definitions.Select( item => new DebugItem( item.Key, item.Value.Type, () => Values[item.Key], Error == null ? value => SetVariable( item.Key, value ) : null ) { Expression = item.Key, Source = item.Value } );

        // The name can't be one of a variable
        return Error == null ? variables : variables.Prepend( new DebugItem( "$exception", Error.Exception.GetType(), () => Error.Exception, null ) );
    }

    public IEnumerable<DebugItem> Indexed( int start, int count ) => [];

    public void SetVariable( string name, object value )
    {
        if ( _info is not { } info )
            throw new RequestException( "The script stopped at an exception, so its variables can't be changed." );

        try
        {
            info.SetVariable( name, value );
        }
        catch ( ArgumentException exception ) when ( exception.ParamName != null )
        {
            // The name of the parameter says nothing to who debugs a script
            throw new RequestException( exception.Message.Replace( $" (Parameter '{exception.ParamName}')", "" ) );
        }
    }
}
