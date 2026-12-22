using System.Linq.Expressions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.Xs.Extensions.Internal;

// The frames that give break and continue somewhere to go.
internal static class LoopFrame
{
    // An enumerable block's break label. The name is not an XS identifier, so
    // no script label can carry it, which is how yield-break tells the
    // enumerable's frame from a loop's.
    private const string EnumerableBreakName = "yield-break";

    // Parses a loop body inside a statement frame that owns a break and a
    // continue label, so the core break and continue parsers resolve to them.
    public static Parser<(Expression Body, LabelTarget BreakLabel, LabelTarget ContinueLabel)> Body( Parser<Expression> statement )
    {
        return XsParsers.Bounded(
            static ctx =>
            {
                ctx.EnterScope( FrameType.Statement, Label( typeof( void ), "Break" ), Label( typeof( void ), "Continue" ) );
            },
            statement.Then( static ( ctx, body ) =>
            {
                var frame = ctx.Scope().Frame;
                return (ctx.WithInterruptCheck( body ), frame.BreakLabel, frame.ContinueLabel);
            } ),
            static ctx =>
            {
                ctx.ExitScope();
            }
        );
    }

    public static void EnterEnumerable( ParseContext ctx )
    {
        // No continue label: continue outside a loop stays an error.
        ctx.EnterScope( FrameType.Statement, Label( typeof( void ), EnumerableBreakName ) );
    }

    // True when the nearest frame a break would leave is an enumerable block,
    // so break ends the enumeration instead of leaving a loop.
    public static bool BreaksEnumerable( ParseContext ctx )
    {
        if ( ctx is not XsContext )
            return false;

        for ( var frame = ctx.Scope().Frame; frame != null; frame = frame.Parent )
        {
            if ( frame.FrameType == FrameType.Statement )
                return frame.BreakLabel?.Name == EnumerableBreakName;
        }

        return false;
    }
}
