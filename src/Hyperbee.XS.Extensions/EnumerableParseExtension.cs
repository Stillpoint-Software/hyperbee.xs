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

public class EnumerableParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "enumerable";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (_, statement) = binder;

        return XsParsers.WithoutKeptSpans( XsParsers.Bounded(
            LoopFrame.EnterEnumerable,
            Between(
                // This is basically a block, but we need the parts
                Terms.Char( '{' ),
                XsParsers.Statements( statement ),
                Terms.Char( '}' )
            ).Named( "enumerable block" )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                parts = RestOfBlockExpression.Compose( ctx, parts, hasResult: false );
                ctx.ThrowIfJumpEntersValue( [.. parts] );

                var vars = new System.Collections.ObjectModel.ReadOnlyCollection<ParameterExpression>(
                    [.. ctx.Scope().TakeVariables()]
                );
                var exprs = new System.Collections.ObjectModel.ReadOnlyCollection<Expression>(
                    [.. parts]
                );

                // The items take their type from the first yield

                var block = exprs.Count == 0 ? null : ExpressionExtensions.BlockEnumerable( vars, exprs );

                if ( block == null || block.EnumerableType == typeof( void ) )
                    throw new SyntaxException( "An enumerable block needs at least one yield.", ctx.Scanner.Cursor );

                if ( LoopFrame.GetEnumerable( ctx ).YieldValue is { } item )
                    block.WithTupleNames( item );

                return ctx.WithWait( block, WaitKind.EnumerableBlock );
            } ),
            static ctx =>
            {
                ctx.ExitScope();
            }
        ), "a 'yield'", BlockCopier.Copy ).Named( "enumerable" );
    }

    public bool CanWrite( Expression node )
    {
        return node is EnumerableBlockExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not EnumerableBlockExpression enumerableBlockExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.BlockEnumerable", true, false );

        var variableCount = enumerableBlockExpression.Variables.Count;

        if ( variableCount > 0 )
        {
            writer.WriteParamExpressions( enumerableBlockExpression.Variables, true );
        }

        var expressionCount = enumerableBlockExpression.Expressions.Count;

        if ( expressionCount != 0 )
        {
            if ( variableCount > 0 )
            {
                writer.Write( ",\n" );
            }

            for ( var i = 0; i < expressionCount; i++ )
            {
                writer.WriteExpression( enumerableBlockExpression.Expressions[i] );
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
        if ( node is not EnumerableBlockExpression enumerableBlockExpression )
            return;

        using var writer = context.GetWriter();

        var expressionCount = enumerableBlockExpression.Expressions.Count;

        writer.Write( "enumerable {\n" );
        writer.Indent();
        writer.WriteDeclarations( enumerableBlockExpression.Variables, enumerableBlockExpression.Expressions );

        for ( var i = 0; i < expressionCount; i++ )
        {
            writer.WriteStatement( enumerableBlockExpression.Expressions[i] );
        }

        writer.Outdent();
        writer.Write( "}\n" );
        context.SkipTerminated = true;
    }
}
