using System.Linq.Expressions;
using System.Text.Json;
using Hyperbee.Expressions;
using Hyperbee.Expressions.Lab;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.Expressions.ExpressionExtensions;
using static Hyperbee.Expressions.Lab.ExpressionExtensions;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions.Lab;

public class JsonParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "json";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var expression = binder.ExpressionParser;
        // var element = json """{ "first": 1, "second": 2 }"""
        // var person = json<Person> """{ "name": "John", "age": 30 }"""

        var jsonPathSelect = SkipWhiteSpace( new StringLiteral( '/' ) )
            .Then<Expression>( static value => Constant( value.ToString() ) );

        return
            XsParsers.OneOrDefault(
                    Between(
                        Terms.Char( '<' ),
                        XsParsers.TypeRuntime( TypeSuffix.Declared ),
                        Terms.Char( '>' )
                    )
                )
                .AndSkip( new WhiteSpaceLiteral( true ) )
                .And( expression )
                .Then<Expression>( static parts =>
                {
                    var (type, value) = parts;
                    if ( value.Type == typeof( HttpResponseMessage ) )
                        return Await( ReadJson( value, type ?? typeof( JsonElement ) ) );

                    return Expressions.Lab.ExpressionExtensions.Json( value, type );
                } )
                .And(
                    XsParsers.OneOrDefault(
                        Terms.Text( "::" ).SkipAnd( jsonPathSelect )
                    )
                ).Then( static ( ctx, parts ) =>
                    {
                        var (json, select) = parts;

                        return select == null
                            ? json
                            : JsonPath( json, select );
                    }
                )
                .RequireTermination( require: true )
                .Named( "json" );
    }

    public bool CanWrite( Expression node )
    {
        return node is JsonExpression or JsonPathExpression { JsonExpression: JsonExpression } ||
            node is JsonPathExpression path && ResponseOf( path.JsonExpression ) != null;
    }

    // json response::/$.id/ reads the text of an HTTP response

    private static Expression ResponseOf( Expression json ) =>
        json.Type == typeof( JsonElement ) && json is AwaitExpression { Target: MethodCallExpression { Method.Name: "ReadFromJsonAsync", Arguments: [MemberExpression { Member.Name: nameof( HttpResponseMessage.Content ), Expression: { } response }, ..] } } &&
        response.Type == typeof( HttpResponseMessage )
            ? response
            : null;

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is JsonPathExpression jsonPath )
        {
            using var pathWriter = context.EnterExpression( "Hyperbee.Expressions.Lab.ExpressionExtensions.JsonPath", true, false );

            pathWriter.WriteExpression( jsonPath.JsonExpression );
            pathWriter.Write( ",\n" );
            pathWriter.WriteExpression( jsonPath.Path );
            return;
        }

        if ( node is not JsonExpression jsonExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.Lab.ExpressionExtensions.Json", true, false );

        writer.WriteExpression( jsonExpression.InputExpression );
        writer.Write( ",\n" );
        writer.WriteType( jsonExpression.Type );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        using var writer = context.GetWriter();

        if ( node is JsonPathExpression jsonPath )
        {
            if ( ResponseOf( jsonPath.JsonExpression ) is { } response )
            {
                writer.Write( "json " );
                writer.WriteExpression( response );
            }
            else
            {
                writer.WriteExpression( jsonPath.JsonExpression );
            }

            writer.Write( SlashLiteral.ToText( jsonPath.Path ) );
            return;
        }

        if ( node is not JsonExpression jsonExpression )
            return;

        writer.Write( "json" );

        if ( jsonExpression.TargetType != typeof( JsonElement ) )
        {
            writer.Write( "<" );
            writer.WriteType( jsonExpression.TargetType );
            writer.Write( ">" );
        }

        writer.Write( " " );
        writer.WriteExpression( jsonExpression.InputExpression );
    }
}
