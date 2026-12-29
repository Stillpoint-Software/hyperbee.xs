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
internal sealed class ScriptStop( int threadId, DebugBreak info ) : IDebugContainer, IDisposable
{
    private readonly ManualResetEventSlim _goesOn = new();

    public int ThreadId => threadId;
    public DebugBreak Info => info;
    public DebugFrame Frame => info.Frame;

    public void Wait() => _goesOn.Wait();
    public void GoOn() => _goesOn.Set();
    public void Dispose() => _goesOn.Dispose();

    // The variables

    public int IndexedCount => 0;

    public IEnumerable<DebugItem> Named() => info.VariableDefinitions.Select( item => new DebugItem( item.Key, item.Value.Type, () => info.Variables[item.Key], value => SetVariable( item.Key, value ) ) { Expression = item.Key, Source = item.Value } );

    public IEnumerable<DebugItem> Indexed( int start, int count ) => [];

    public void SetVariable( string name, object value )
    {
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

    public IReadOnlyDictionary<string, ParameterExpression> Definitions => info.VariableDefinitions;
}

/// <summary>
/// A request that can't be done, with a message for the person who debugs.
/// </summary>
internal sealed class RequestException( string message ) : Exception( message );
