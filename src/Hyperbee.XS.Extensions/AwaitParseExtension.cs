using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;

namespace Hyperbee.Xs.Extensions;

public class AwaitParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "await";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        return Always()
            .Then( static ( ctx, _ ) =>
            {
                ctx.ThrowIfCatchCondition( "await" );
                return true;
            } )
            .SkipAnd( binder.OperandParser )
            .Then<Expression>( static ( ctx, awaited ) => ctx.WithWait( Await( awaited ).WithTupleNames( awaited ), WaitKind.Await ) )
            .RequireTermination( require: true )
            .Named( "await" );
    }

    private static AwaitExpression Await( Expression awaited )
    {
        try
        {
            return ExpressionExtensions.Await( XsParsers.RequireType( awaited ) );
        }
        catch ( ArgumentException )
        {
            throw new SyntaxException( $"'await' needs something that can be waited for, such as a Task, but this is a '{awaited.Type}'." );
        }
    }

    public bool CanWrite( Expression node )
    {
        return node is AwaitExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not AwaitExpression awaitExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.Await", true, false );

        writer.WriteExpression( awaitExpression.Target );
        if ( awaitExpression.ConfigureAwait )
        {
            writer.Write( ",\n" );
            writer.Write( "true", indent: true );
        }
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not AwaitExpression awaitExpression )
            return;

        using var writer = context.GetWriter();

        writer.Write( "await " );
        writer.WriteOperand( awaitExpression.Target );
    }
}
