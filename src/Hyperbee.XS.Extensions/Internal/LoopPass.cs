using System.Linq.Expressions;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.Xs.Extensions.Internal;

// Each pass of a loop has new variables for those that its condition and its step declare. So the test is
// in a block that the loop repeats:
//
//   while ( true ) { int item; if ( queue.TryDequeue( out item ) ) { ... step } else break; }

internal static class LoopPass
{
    /// <summary>
    /// Makes the part of a loop that each pass runs. The labels are null for a loop without a step.
    /// </summary>
    public static Expression Create( IReadOnlyList<ParameterExpression> variables, Expression test, Expression body, LabelTarget breakLabel, Expression step = null, LabelTarget continueLabel = null )
    {
        if ( step != null )
            body = Block( body, Label( continueLabel ), step );

        return Block( typeof( void ), variables, IfThenElse( test, body, Break( breakLabel ) ) );
    }

    /// <summary>
    /// Finds the parts of what <see cref="Create"/> made.
    /// </summary>
    public static bool TryRead( Expression test, Expression pass, LabelTarget breakLabel, out ConditionalExpression parts, out IReadOnlyCollection<ParameterExpression> variables )
    {
        variables = pass is BlockExpression block ? block.Variables : [];

        parts = test is ConstantExpression { Value: true } && pass is BlockExpression { Variables.Count: > 0, Expressions: [ConditionalExpression only] } &&
                only.IfFalse is GotoExpression { Kind: GotoExpressionKind.Break } exit && exit.Target == breakLabel
            ? only
            : null;

        return parts != null;
    }

    /// <summary>
    /// Finds the body and the step, when <see cref="Create"/> got a step.
    /// </summary>
    public static bool TryReadStep( Expression body, out Expression statement, out Expression step )
    {
        (statement, step) = body is BlockExpression { Variables.Count: 0, Expressions: [var first, LabelExpression { DefaultValue: null, Target.Name: "Continue" }, var last] }
            ? (first, last)
            : (null, null);

        return step != null;
    }
}
