using System.Linq.Expressions;

namespace Hyperbee.XS.Core;

// The interpreter of .NET makes no box for the variable of a catch that a lambda uses, so storing the
// exception throws a NullReferenceException, and a condition is false. The variable of a block has a
// box, so the exception is copied to one.

internal static class CapturedExceptions
{
    public static Expression Copy( Expression expression )
    {
        // Most scripts have no such catch, and keep the tree that they have

        var finder = new Finder();
        finder.Visit( expression );

        return finder.Captured.Count == 0 ? expression : new Copier( finder.Captured ).Visit( expression );
    }

    /// <summary>
    /// Makes a catch, with its exception in a variable of a block when a lambda uses it.
    /// </summary>
    public static CatchBlock MakeCatch( Type type, ParameterExpression variable, Expression body, Expression condition )
    {
        if ( variable == null || !IsInLambda( variable, body ) && !IsInLambda( variable, condition ) )
            return Expression.MakeCatchBlock( type, variable, body, condition );

        var caught = Expression.Variable( type, variable.Name );

        return Expression.MakeCatchBlock( type, caught, Store( body ), condition == null ? null : Store( condition ) );

        Expression Store( Expression part ) => Expression.Block( part.Type, [variable], Expression.Assign( variable, caught ), part );
    }

    /// <summary>
    /// Undoes <see cref="MakeCatch"/>, to write the catch as the script had it.
    /// </summary>
    public static (ParameterExpression Variable, Expression Body, Expression Condition) Read( CatchBlock node )
    {
        return IsStored( node.Body, out var variable, out var body )
            ? (variable, body, node.Filter == null ? null : IsStored( node.Filter, out _, out var condition ) ? condition : node.Filter)
            : (node.Variable, node.Body, node.Filter);

        bool IsStored( Expression part, out ParameterExpression stored, out Expression inner )
        {
            if ( node.Variable != null &&
                 part is BlockExpression { Variables: [var first], Expressions: [BinaryExpression { NodeType: ExpressionType.Assign } assign, var last] } &&
                 assign.Left == first && assign.Right == node.Variable )
            {
                (stored, inner) = (first, last);
                return true;
            }

            (stored, inner) = (null, null);
            return false;
        }
    }

    private static bool IsInLambda( ParameterExpression variable, Expression code )
    {
        var finder = new Finder { Declared = variable };
        finder.Visit( code );
        return finder.Captured.Count > 0;
    }

    private sealed class Finder : ExpressionVisitor
    {
        private readonly Dictionary<ParameterExpression, int> _depths = [];
        private int _depth;

        // A variable from around the code, which any lambda in it captures
        public ParameterExpression Declared { init => _depths[value] = 0; }

        public HashSet<ParameterExpression> Captured { get; } = [];

        protected override Expression VisitLambda<T>( Expression<T> node )
        {
            _depth++;
            base.VisitLambda( node );
            _depth--;
            return node;
        }

        protected override CatchBlock VisitCatchBlock( CatchBlock node )
        {
            if ( node.Variable != null )
                _depths[node.Variable] = _depth;

            base.VisitCatchBlock( node );
            return node;
        }

        protected override Expression VisitParameter( ParameterExpression node )
        {
            if ( _depths.TryGetValue( node, out var depth ) && depth < _depth )
                Captured.Add( node );

            return node;
        }
    }

    private sealed class Copier( HashSet<ParameterExpression> captured ) : ExpressionVisitor
    {
        private readonly Dictionary<ParameterExpression, ParameterExpression> _copies = [];

        protected override CatchBlock VisitCatchBlock( CatchBlock node )
        {
            if ( node.Variable == null || !captured.Contains( node.Variable ) )
                return base.VisitCatchBlock( node );

            return Expression.MakeCatchBlock( node.Test, node.Variable, WithCopy( node.Variable, node.Body ), WithCopy( node.Variable, node.Filter ) );
        }

        private Expression WithCopy( ParameterExpression variable, Expression part )
        {
            if ( part == null )
                return null;

            var copy = Expression.Variable( variable.Type, variable.Name );
            _copies[variable] = copy;

            var body = Visit( part );
            _copies.Remove( variable );

            return Expression.Block( part.Type, [copy], Expression.Assign( copy, variable ), body );
        }

        protected override Expression VisitParameter( ParameterExpression node ) =>
            _copies.TryGetValue( node, out var copy ) ? copy : node;
    }
}
