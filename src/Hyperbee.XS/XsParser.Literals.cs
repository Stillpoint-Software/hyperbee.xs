using System.Linq.Expressions;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS;

public partial class XsParser
{
    private static Parser<Expression> LiteralParser( XsConfig config, Deferred<Expression> expression )
    {
        var numberLiteral = NumberLiteral()
            .Then<Expression>( static value => Constant( value ) );

        var booleanLiteral = Terms.Text( "true" ).Or( Terms.Text( "false" ) )
            .Then<Expression>( static value => Constant( bool.Parse( value ) ) );

        var characterLiteral = Terms.CharQuoted( StringLiteralQuotes.Single )
            .Then<Expression>( static value => Constant( value ) );

        var stringLiteral = Terms.String( StringLiteralQuotes.Double )
            .Then<Expression>( static value => Constant( value.ToString() ) );

        var rawStringLiteral = new RawStringParser()
            .Then<Expression>( static value => Constant( value.ToString() ) );

        var verbatimLiteral = VerbatimString()
            .Then<Expression>( static value => Constant( value ) );

        var nullLiteral = Terms.Text( "null" )
            .Then<Expression>( static _ => Constant( null ) );

        var literal = OneOf(
            numberLiteral,
            rawStringLiteral,
            verbatimLiteral,
            InterpolatedString( expression ),
            characterLiteral,
            stringLiteral,
            booleanLiteral,
            nullLiteral
        );

        // The extension literals join the choice only when there are some. An
        // empty OneOf cannot say what it starts with, and a single alternative
        // that cannot costs the whole choice its lookup table, so adding one
        // unconditionally made every literal try all ten built-in alternatives
        // in order, in every grammar, extensions or not.

        var extensionLiterals = config.Extensions.Literals( expression );

        return (extensionLiterals.Length > 0
            ? literal.Or( OneOf( extensionLiterals ) )
            : literal).Named( "literal" );
    }
}
