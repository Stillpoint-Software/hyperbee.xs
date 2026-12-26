using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions;

public class AsyncParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "async";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (_, statement) = binder;

        return XsParsers.Bounded(
            static ctx =>
            {
                // The block runs on its own, so a return ends it and not what is around it.
                ctx.EnterScope( FrameType.Method );
                ctx.Scope().Frame.IsAsync = true;
            },
            Between(
                // This is basically a block, but we need the parts
                Terms.Char( '{' ),
                ZeroOrMany( statement ),
                Terms.Char( '}' )
            ).Named( "async block" )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                ctx.ThrowIfJumpFails();
                parts = RestOfBlockExpression.Compose( ctx, parts );
                ctx.ThrowIfJumpEntersValue( [.. parts] );

                var vars = new System.Collections.ObjectModel.ReadOnlyCollection<ParameterExpression>(
                    [.. ctx.Scope().TakeVariables()]
                );
                var exprs = new System.Collections.ObjectModel.ReadOnlyCollection<Expression>(
                    AddReturnLabel( ctx, parts, ctx.Scope().Frame.ReturnLabel )
                );
                return ExpressionExtensions.BlockAsync( vars, exprs ).WithTupleNames( exprs[^1] );
            } ),
            static ctx =>
            {
                ctx.ExitScope();
            }
        )
        .Then<Expression>( static ( ctx, block ) => ctx.WithWait( block, WaitKind.AsyncBlock ) )
        .Named( "async" );
    }

    // Gives a return somewhere to go. A block that ends without one has the value of its last
    // statement.
    private static Expression[] AddReturnLabel( ParseContext context, IReadOnlyList<Expression> statements, LabelTarget returnLabel )
    {
        if ( returnLabel == null )
            return [.. statements];

        var last = statements[^1];

        if ( last.Type != returnLabel.Type && !context.AlwaysLeaves( last ) )
            throw new InvalidOperationException( $"Mismatched return types: Expected {returnLabel.Type}, found {last.Type}." );

        if ( returnLabel.Type != typeof( void ) && context.CanSkipReturn( last ) )
            throw new InvalidOperationException( $"This can end without a value, but a 'return' gives a '{returnLabel.Type}'." );

        return last is GotoExpression || last.Type == typeof( void )
            ? [.. statements, Expression.Label( returnLabel, Expression.Default( returnLabel.Type ) )]
            : [.. statements.Take( statements.Count - 1 ), Expression.Label( returnLabel, last )];
    }

    public bool CanWrite( Expression node )
    {
        return node is AsyncBlockExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not AsyncBlockExpression asyncBlock )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.BlockAsync", true, false );

        var variableCount = asyncBlock.Variables.Count;

        if ( variableCount > 0 )
        {
            writer.WriteParamExpressions( asyncBlock.Variables, true );
        }

        var expressionCount = asyncBlock.Expressions.Count;

        if ( expressionCount != 0 )
        {
            if ( variableCount > 0 )
            {
                writer.Write( ",\n" );
            }

            for ( var i = 0; i < expressionCount; i++ )
            {
                writer.WriteExpression( asyncBlock.Expressions[i] );
                if ( i < expressionCount - 1 )
                {
                    writer.Write( "," );
                }
                writer.Write( "\n" );
            }
        }
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not AsyncBlockExpression asyncBlock )
            return;

        using var writer = context.GetWriter();

        var expressionCount = asyncBlock.Expressions.Count;

        writer.Write( "async {\n" );
        writer.Indent();
        writer.WriteDeclarations( asyncBlock.Variables, asyncBlock.Expressions );

        for ( var i = 0; i < expressionCount; i++ )
        {
            writer.WriteStatement( asyncBlock.Expressions[i] );
        }

        writer.Outdent();
        writer.Write( "}\n" );
        context.SkipTerminated = true;
    }
}
