using System.Linq.Expressions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions;

public class DebugParseExtension : IParseExtension
{
    public ExtensionType Type => ExtensionType.Terminated;
    public string Key => "debug";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (expression, _) = binder;

        // Read before the condition, which can hold statements of its own.
        return Always()
            .Then( static ( context, _ ) => context is XsContext xsContext ? xsContext.StatementPosition : default )
            .And(
                Between(
                    Terms.Char( '(' ),
                    OneOrDefault( XsParsers.Condition( expression ) ),
                    Terms.Char( ')' )
                )
            )
            .AndSkip( Terms.Char( ';' ) )
            .Then<Expression>( ( context, parts ) =>
            {
                var (position, condition) = parts;

                if ( context is not XsContext xsContext )
                    throw new InvalidOperationException( $"Context must be of type {nameof( XsContext )}." );

                if ( xsContext.Debugger == null || xsContext.Debugger.BreakMode != BreakMode.Call )
                    return Empty();

                var debugExpression = XsParsersHelper.DebugBreak( xsContext, position );

                return (condition != null)
                    ? IfThen( condition, debugExpression )
                    : debugExpression;
            } );
    }
}
