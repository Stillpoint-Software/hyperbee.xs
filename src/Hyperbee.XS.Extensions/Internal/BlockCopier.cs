using System.Linq.Expressions;
using Hyperbee.Expressions;

namespace Hyperbee.Xs.Extensions.Internal;

// Copies the async and enumerable blocks of a tree. The nodes between them are shared.

internal sealed class BlockCopier : ExpressionVisitor
{
    public static Expression Copy( Expression block ) => new BlockCopier().Visit( block );

    protected override Expression VisitExtension( Expression node ) => node switch
    {
        AsyncBlockExpression block => ExpressionExtensions.BlockAsync( block.Variables, Visit( block.Expressions ) ),
        EnumerableBlockExpression block => ExpressionExtensions.BlockEnumerable( block.Variables, Visit( block.Expressions ) ),
        _ => base.VisitExtension( node )
    };
}
