using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core.Parsers;

namespace Hyperbee.XS.Core;

/// <summary>
/// A visitor that takes a tree of any depth. It goes on in another thread when the stack is nearly full.
/// </summary>
internal abstract class DeepVisitor : ExpressionVisitor
{
    public override Expression Visit( Expression node ) =>
        RuntimeHelpers.TryEnsureSufficientExecutionStack() ? base.Visit( node ) : VisitOnThread( node );

    private Expression VisitOnThread( Expression node )
    {
        Expression result = null;
        StackGuard.Run( () => result = Visit( node ) );
        return result;
    }
}
