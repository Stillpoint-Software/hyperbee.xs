using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.Xs.Extensions.Internal;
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

        return XsParsers.WithoutKeptSpans( XsParsers.Bounded(
            static ctx =>
            {
                // The block runs on its own, so a return ends it and not what is around it.
                ctx.EnterScope( FrameType.Method );
                ctx.Scope().Frame.IsAsync = true;
            },
            Between(
                // This is basically a block, but we need the parts
                Terms.Char( '{' ),
                XsParsers.Statements( statement ),
                Terms.Char( '}' )
            ).Named( "async block" )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                ctx.ThrowIfJumpFails();
                parts = RestOfBlockExpression.Compose( ctx, parts );

                if ( parts.Count == 0 )
                    parts = [Expression.Empty()]; // async { } is a task that is done

                ctx.ThrowIfJumpEntersValue( [.. parts] );

                var vars = new System.Collections.ObjectModel.ReadOnlyCollection<ParameterExpression>(
                    [.. ctx.Scope().TakeVariables()]
                );

                // Func<Task<double>> f = () => async { return 1; }

                return ctx.WithReturns(
                    parts,
                    code =>
                    {
                        SpanItems.ThrowIfHeld( code[^1].Type, "A task" );
                        return ExpressionExtensions.BlockAsync( vars, new System.Collections.ObjectModel.ReadOnlyCollection<Expression>( [.. code] ) ).WithTupleNames( code[^1] );
                    },
                    static type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof( Task<> ) ? type.GetGenericArguments()[0] : null
                );
            } ),
            static ctx =>
            {
                ctx.ExitScope();
            }
        ), "an 'await'", BlockCopier.Copy )
        .Then<Expression>( static ( ctx, block ) => ctx.WithWait( block, WaitKind.AsyncBlock ) )
        .Named( "async" );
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

        if ( !asyncBlock.Type.IsGenericType )
            writer.WriteNoValue( asyncBlock.Expressions[^1] );

        writer.Outdent();
        writer.Write( "}\n" );
        context.SkipTerminated = true;
    }
}
