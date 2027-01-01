using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// A visitor that takes a tree of any depth, as the parser does. It goes on in another thread when the stack is nearly full.
/// </summary>
internal abstract class DeepVisitor : ExpressionVisitor
{
    private const int StackSize = 16 * 1024 * 1024;

    public override Expression Visit( Expression node ) =>
        RuntimeHelpers.TryEnsureSufficientExecutionStack() ? base.Visit( node ) : VisitOnThread( node );

    private Expression VisitOnThread( Expression node )
    {
        Expression result = null;
        ExceptionDispatchInfo error = null;

        var thread = new Thread( () =>
        {
            try
            {
                result = Visit( node );
            }
            catch ( Exception exception )
            {
                error = ExceptionDispatchInfo.Capture( exception );
            }
        }, StackSize );

        thread.Start();
        thread.Join();
        error?.Throw();

        return result;
    }
}
