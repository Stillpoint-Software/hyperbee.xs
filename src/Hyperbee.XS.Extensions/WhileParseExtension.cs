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

public class WhileParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "while";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (expression, statement) = binder;

        return
            XsParsers.Bounded(
                static ctx => ctx.EnterScope( FrameType.Block ), // for the variables of the condition
                Between(
                    Terms.Char( '(' ),
                    XsParsers.Condition( expression ),
                    Terms.Char( ')' )
                )
                .And( LoopFrame.Body( statement ) )
                .Then<Expression>( static ( ctx, parts ) =>
                {
                    var (test, (body, breakLabel, continueLabel)) = parts;
                    var variables = ctx.Scope().TakeVariables();

                    var loop = variables.Count == 0
                        ? ExpressionExtensions.While( test, body, breakLabel, continueLabel )
                        : ExpressionExtensions.While( Expression.Constant( true ), LoopPass.Create( variables, test, body, breakLabel ), breakLabel, continueLabel );

                    return ctx.WithExit( loop, test, body, breakLabel );
                } ),
                static ctx => ctx.ExitScope()
            )
            .Named( "while" );
    }

    public bool CanWrite( Expression node )
    {
        return node is WhileExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not WhileExpression whileExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.While", true, false );

        writer.WriteExpression( whileExpression.Test );
        writer.Write( ",\n" );
        writer.WriteExpression( whileExpression.Body );
        writer.WriteLoopLabels( whileExpression.BreakLabel, whileExpression.ContinueLabel );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not WhileExpression whileExpression )
            return;

        using var writer = context.GetWriter();

        var (test, body) = (whileExpression.Test, whileExpression.Body);

        if ( LoopPass.TryRead( test, body, whileExpression.BreakLabel, out var pass, out var variables ) )
            (test, body) = (pass.Test, pass.IfTrue);
        else
            variables = [];

        writer.Write( "while (" );
        writer.WriteCondition( variables, test );
        writer.Write( ")\n" );
        writer.WriteBody( body );
    }
}
