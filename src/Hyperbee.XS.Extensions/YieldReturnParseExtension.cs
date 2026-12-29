using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.Xs.Extensions.Internal;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;

namespace Hyperbee.Xs.Extensions;

public class YieldReturnParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "yield";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (expression, _) = binder;

        return Always()
            .Then( static ( ctx, _ ) =>
            {
                LoopFrame.GetEnumerable( ctx );
                return true;
            } )
            .SkipAnd( XsParsers.Value( expression ) )
            .Then<Expression>( static ( ctx, value ) =>
            {
                // The items take their type from the first one

                var frame = LoopFrame.GetEnumerable( ctx );
                frame.YieldValue ??= value;
                var type = frame.YieldType ??= XsParsers.RequireType( value ).Type;

                SpanItems.ThrowIfHeld( type, "An enumerable" );

                return XsParsers.TryConvert( value, type, out var item )
                    ? ctx.WithWait( ExpressionExtensions.YieldReturn( item ), WaitKind.Yield )
                    : throw new SyntaxException( $"The items of this enumerable are of type '{type}', but this one is a '{XsParsers.RequireType( value ).Type}'." );
            } )
            .Named( "yield" );
    }

    public bool CanWrite( Expression node )
    {
        return node is YieldExpression { IsReturn: true };
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not YieldExpression { IsReturn: true } yieldExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.YieldReturn", true, false );

        writer.WriteExpression( yieldExpression.Value );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not YieldExpression yieldExpression )
            return;

        using var writer = context.GetWriter();

        writer.Write( "yield " );
        writer.WriteExpression( yieldExpression.Value );
    }
}
