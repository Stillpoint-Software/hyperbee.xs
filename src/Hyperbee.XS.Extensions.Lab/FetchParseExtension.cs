using System.Linq.Expressions;
using Hyperbee.Expressions.Lab;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;

using static Hyperbee.Expressions.Lab.ExpressionExtensions;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions.Lab;

public class FetchParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "fetch";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        Parser<Expression> expression = binder.ExpressionParser;
        // var response = fetch("name", "URL" );

        return If(
                ctx => ctx.StartsWith( "(" ),
                Between(
                    Terms.Char( '(' ),
                    Separated(
                        Terms.Char( ',' ),
                        expression
                    ),
                    Terms.Char( ')' )
                )
            )
            .Then<Expression>( static parts => parts.Count switch
            {
                5 => Fetch( clientName: parts[0], url: parts[1], method: parts[2], content: parts[3], headers: parts[4] ),
                4 => Fetch( clientName: parts[0], url: parts[1], method: parts[2], content: parts[3] ),
                3 => Fetch( clientName: parts[0], url: parts[1], method: parts[2] ),
                _ => Fetch( clientName: parts[0], url: parts[1] )
            } )
            .Named( "fetch" );
    }

    public bool CanWrite( Expression node )
    {
        return node is FetchExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not FetchExpression fetchExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.Lab.ExpressionExtensions.Fetch", true, false );

        var separator = string.Empty;

        foreach ( var argument in Arguments( fetchExpression ) )
        {
            writer.Write( separator );

            if ( argument != null )
                writer.WriteExpression( argument );
            else
                writer.Write( "null", indent: true );

            separator = ",\n";
        }
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not FetchExpression fetchExpression )
            return;

        using var writer = context.GetWriter();

        var separator = "fetch( ";

        foreach ( var argument in Arguments( fetchExpression ) )
        {
            writer.Write( separator );

            if ( argument != null )
                writer.WriteExpression( argument );
            else
                writer.Write( "null" );

            separator = ", ";
        }

        writer.Write( " )" );
    }

    // The arguments up to the last one that was given. GET is what fetch uses without a method.
    private static Expression[] Arguments( FetchExpression node )
    {
        if ( node.Headers != null )
            return [node.ClientName, node.Url, node.Method, node.Content, node.Headers];

        if ( node.Content != null )
            return [node.ClientName, node.Url, node.Method, node.Content];

        return node.Method is ConstantExpression { Value: HttpMethod method } && method == HttpMethod.Get
            ? [node.ClientName, node.Url]
            : [node.ClientName, node.Url, node.Method];
    }
}
