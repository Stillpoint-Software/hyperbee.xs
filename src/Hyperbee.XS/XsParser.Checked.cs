using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS;

// checked( a + b ), checked { ... }, and the same with "unchecked"

public partial class XsParser
{
    private static KeywordParserPair<Expression> CheckedParser( string keyword, bool isChecked, Parser<Expression> expression, Parser<Expression> block )
    {
        var value = Between( Terms.Char( '(' ), Value( expression ), Terms.Char( ')' ).ElseError( $"Expected ')' after the value of '{keyword}'." ) );

        return new( keyword, new CheckedPartParser( isChecked, value ).RequireTermination( require: true ).Or( new CheckedPartParser( isChecked, block ) ).Named( keyword ) );
    }

    private sealed class CheckedPartParser( bool isChecked, Parser<Expression> part ) : Parser<Expression>
    {
        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            using var _ = CheckedMath.Set( isChecked );
            return part.Parse( context, ref result );
        }
    }
}
