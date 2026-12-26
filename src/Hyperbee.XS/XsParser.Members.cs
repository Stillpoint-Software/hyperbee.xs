using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS;

public partial class XsParser
{
    private static Parser<Expression> IndexerAccessParser( Expression targetExpression, Parser<Expression> expression )
    {
        return If(
                ctx => ctx.StartsWith( "[" ) && !ctx.IsAfterBody(),
                Between(
                    OpenBracket,
                    Separated( Terms.Char( ',' ), Value( expression ) ),
                    CloseBracket
                )
            )
            .Then( ( ctx, indexes ) =>
            {
                var (_, resolver) = ctx;

                TargetTypedExpression.ThrowIfNoTarget( targetExpression );
                return resolver.RewriteIndexerExpression( targetExpression, indexes );
            }
        );
    }

    private static Parser<Expression> MemberAccessParser( Expression targetExpression, Parser<Expression> expression )
    {
        return Terms.Char( '.' )
            .SkipAnd(
                Terms.Identifier().ElseInvalidIdentifier()
                .And(
                    OneOrDefault(
                        OneOrDefault(
                            Between(
                                Terms.Char( '<' ),
                                TypeArgsParser(),
                                Terms.Char( '>' )
                            )
                        )
                        .And(
                            OneOrDefault(
                                Between(
                                    Terms.Char( '(' ),
                                    ArgsParser( expression ),
                                    Terms.Char( ')' )
                                )
                            )
                        )
                    )
                )
            )
            .Then( ( ctx, parts ) =>
            {
                var (memberName, (typeArgs, args)) = parts;

                var name = memberName.ToString()!;

                TargetTypedExpression.ThrowIfNoTarget( targetExpression );

                if ( targetExpression.Type == typeof( void ) )
                    throw new SyntaxException( $"The expression before '.{name}' has no value.", ctx.Scanner.Cursor );

                if ( args == null && ctx.StartsWith( "(" ) )
                    throw ctx.FindMistake( $"The arguments of '{name}' are not valid." );

                var (_, resolver) = ctx;

                return resolver.RewriteMemberExpression( targetExpression, name, typeArgs, args );
            } );
    }
}
