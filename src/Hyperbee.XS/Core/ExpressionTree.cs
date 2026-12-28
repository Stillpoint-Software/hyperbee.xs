using System.Linq.Expressions;

namespace Hyperbee.XS.Core;

// Lambdas that go to an Expression<Func<...>>, which a method such as Queryable.Where reads and does not run

internal static class ExpressionTree
{
    /// <summary>
    /// The delegate that a lambda has to be for a type: a Func for itself, and for an Expression of that Func.
    /// Null for any other type.
    /// </summary>
    public static Type DelegateOf( Type type ) =>
        typeof( Delegate ).IsAssignableFrom( type ) ? type
        : IsTree( type ) && type.GetGenericArguments()[0] is { IsGenericParameter: false } inner ? inner : null;

    public static bool IsTree( Type type ) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof( Expression<> );

    /// <summary>
    /// The lambda as a value that is a tree. The method that gets it sees only what the script wrote.
    /// </summary>
    public static Expression Quote( LambdaExpression lambda ) => Expression.Quote( (LambdaExpression) new WithoutChecks().Visit( lambda )! );

    private sealed class WithoutChecks : ExpressionVisitor
    {
        protected override Expression VisitLambda<T>( Expression<T> node )
        {
            var body = Visit( ScriptLambda.BodyOf( node ) );
            return body == node.Body ? node : Expression.Lambda( node.Type, body!, node.Parameters );
        }
    }
}
