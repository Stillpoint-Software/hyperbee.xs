using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.Xs.Extensions.Internal;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;
using static Parlot.Fluent.Parsers;
namespace Hyperbee.Xs.Extensions;

public class YieldBreakParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Terminated;
    public string Key => "break";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        // "break" is also a core keyword. This parser only matches where the
        // nearest break target is an enumerable block, and the keyword lookup
        // falls back to the core break everywhere else, a loop included.
        return Always()
            .When( static ( ctx, _ ) => LoopFrame.BreaksEnumerable( ctx ) )
            .SkipAnd( Terms.Char( ';' ) )
            .Then<Expression>( static ( ctx, _ ) => ctx.WithExit( ExpressionExtensions.YieldBreak() ) )
            .Named( "break" );
    }

    public bool CanWrite( Expression node )
    {
        return node is YieldExpression { IsReturn: false };
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not YieldExpression { IsReturn: false } )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.YieldBreak", false, false );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not YieldExpression )
            return;

        using var writer = context.GetWriter();
        writer.Write( "break" );
    }
}
