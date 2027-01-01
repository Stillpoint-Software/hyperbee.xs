using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.Expressions.CompilerServices;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// What the debugger shows of a task: its status, and its result or its exception. It never waits, and never starts the task.
/// </summary>
/// <param name="Status">The status when it was read.</param>
/// <param name="Task">The task, or null for a <see cref="ValueTask"/> without one.</param>
/// <param name="ReadResult">Reads the result, or null when there is none to read.</param>
internal sealed record TaskValue( TaskStatus Status, Task Task, Func<object> ReadResult )
{
    /// <returns>The task, or null for any other value, and for a task type that is not one of .NET.</returns>
    public static TaskValue Of( object value )
    {
        if ( value is Task task )
        {
            var type = TypeOf( task.GetType() );

            if ( type.Assembly != typeof( Task ).Assembly )
                return null;

            var status = task.Status;

            return new TaskValue( status, task, status == TaskStatus.RanToCompletion && type.IsGenericType ? () => ResultOf( task ) : null );
        }

        if ( value is not ValueTask && !(value is ValueType && IsValueTask( value.GetType() )) )
            return null;

        // It has a task, or a source that gives the result once. Only the script may read that one.

        var source = value.GetType().GetField( "_obj", BindingFlags.NonPublic | BindingFlags.Instance );
        var origin = source?.GetValue( value );

        if ( origin is Task inner )
            return Of( inner ) ?? new TaskValue( inner.Status, inner, null );

        return new TaskValue(
            Is( "IsCompletedSuccessfully" ) ? TaskStatus.RanToCompletion : Is( "IsFaulted" ) ? TaskStatus.Faulted : Is( "IsCanceled" ) ? TaskStatus.Canceled : TaskStatus.WaitingForActivation,
            null,
            source != null && origin == null && value is not ValueTask ? () => ResultOf( value ) : null );

        bool Is( string name ) => (bool) value.GetType().GetProperty( name )!.GetValue( value )!;
    }

    private static object ResultOf( object value ) => value.GetType().GetProperty( "Result" )!.GetValue( value );

    private static bool IsValueTask( Type type ) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof( ValueTask<> );

    /// <summary>
    /// The type that a script knows a task by. .NET has types of its own for the tasks of async methods and blocks.
    /// </summary>
    public static Type TypeOf( Type type )
    {
        if ( !typeof( Task ).IsAssignableFrom( type ) )
            return type;

        while ( type.Assembly == typeof( Task ).Assembly && !(type.IsGenericType ? type.GetGenericTypeDefinition() : type).IsVisible )
            type = type.BaseType!;

        // A task without a result has a type for nothing

        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof( Task<> ) && type.GetGenericArguments()[0] is var result && (result == typeof( IVoidResult ) || result.FullName == "System.Threading.Tasks.VoidTaskResult")
            ? typeof( Task )
            : type;
    }

    /// <summary>
    /// The type of the items of an enumerable block, or null for any other type.
    /// </summary>
    public static Type ItemOfBlock( Type type )
    {
        for ( ; type != null; type = type.BaseType )
        {
            if ( type.IsGenericType && type.GetGenericTypeDefinition() == typeof( YieldStateMachineBase<> ) )
                return type.GetGenericArguments()[0];
        }

        return null;
    }
}

/// <summary>
/// The status of a task, and its result or its exception.
/// </summary>
/// <param name="value">The task.</param>
/// <param name="hasStatus">Whether a script can read the status, which a <see cref="ValueTask"/> doesn't have.</param>
/// <param name="expression">What a script writes to read the task, or null when it can't.</param>
/// <param name="source">Code that reads the task as the type that it has, or null.</param>
internal sealed class TaskContainer( TaskValue value, bool hasStatus, string expression, Expression source ) : IDebugContainer
{
    public int IndexedCount => 0;

    public IEnumerable<DebugItem> Named()
    {
        yield return new DebugItem( "Status", typeof( TaskStatus ), () => value.Status ) { Expression = hasStatus ? Member( "Status" ) : null };

        if ( value.ReadResult != null )
        {
            var result = source?.Type.GetProperty( "Result" );

            yield return new DebugItem( "Result", result?.PropertyType ?? typeof( object ), value.ReadResult ) { RunsCode = true, Expression = Member( "Result" ), Source = result == null ? null : Expression.Property( source, result ) };
        }

        if ( value.Status != TaskStatus.Faulted || value.Task?.Exception is not { } exception )
            yield break;

        // The script threw the exception that is inside

        yield return exception.InnerExceptions.Count == 1
            ? new DebugItem( "Exception", typeof( Exception ), () => exception.InnerException ) { Expression = hasStatus ? Member( "Exception.InnerException" ) : null }
            : new DebugItem( "Exception", typeof( AggregateException ), () => exception ) { Expression = hasStatus ? Member( "Exception" ) : null };
    }

    public IEnumerable<DebugItem> Indexed( int start, int count ) => [];

    private string Member( string name ) => expression == null ? null : $"{expression}.{name}";
}
