using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace Hyperbee.XS.Core;

// What the script wrote as the body of a lambda, apart from the checks around it for the interrupt
// and for the debugger. A conversion works on what the script wrote and puts the checks back.

internal sealed class ScriptLambda( Expression body, Func<Expression, Expression> addChecks, FunctionPoint point )
{
    private static readonly ConditionalWeakTable<LambdaExpression, ScriptLambda> Lambdas = new();

    public static LambdaExpression Create( LambdaExpression plain, Func<Expression, Expression> addChecks, FunctionPoint point )
    {
        var lambda = Expression.Lambda( plain.Type, addChecks( plain.Body ), plain.Parameters );

        Lambdas.Add( lambda, new ScriptLambda( plain.Body, addChecks, point ) );
        return lambda;
    }

    public static Expression BodyOf( LambdaExpression lambda ) =>
        Lambdas.TryGetValue( lambda, out var script ) ? script.Body : lambda.Body;

    /// <summary>
    /// The lambda as another delegate, with its body converted.
    /// </summary>
    public static LambdaExpression Convert( LambdaExpression lambda, Type type, Expression body )
    {
        if ( !Lambdas.TryGetValue( lambda, out var script ) )
            return Expression.Lambda( type, body, lambda.Parameters );

        var converted = Expression.Lambda( type, script.AddChecks( body ), lambda.Parameters );

        Lambdas.Add( converted, new ScriptLambda( body, script.AddChecks, script.Point ) );
        return converted;
    }

    public static void SetName( Expression value, string name )
    {
        if ( value is LambdaExpression lambda && Lambdas.TryGetValue( lambda, out var script ) && script.Point != null )
            script.Point.Name ??= name;
    }

    private Expression Body => body;
    private Func<Expression, Expression> AddChecks => addChecks;
    private FunctionPoint Point => point;
}
