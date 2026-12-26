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
                var (memberName, (namedArgs, args)) = parts;
                var typeArgs = namedArgs?.Select( arg => arg.Type ).ToArray();
                var shapes = namedArgs?.Select( arg => arg.Shape ).ToArray();

                var name = memberName.ToString()!;

                TargetTypedExpression.ThrowIfNoTarget( targetExpression );

                if ( targetExpression.Type == typeof( void ) )
                    throw new SyntaxException( $"The expression before '.{name}' has no value.", ctx.Scanner.Cursor );

                if ( args == null && ctx.StartsWith( "(" ) )
                    throw ctx.FindMistake( $"The arguments of '{name}' are not valid." );

                var (_, resolver) = ctx;

                if ( args == null && targetExpression is not ConstantExpression && TupleNames.FindField( TupleNames.Of( targetExpression ), name ) is { } field )
                    return Expression.Field( targetExpression, field );

                TupleNames.Prepare( targetExpression, args, shapes );

                var result = resolver.RewriteMemberExpression( targetExpression, name, typeArgs, args );

                switch ( result )
                {
                    case MethodCallExpression call when shapes != null:
                        TupleNames.SetTypeArguments( call, shapes );
                        return TupleNames.Set( call, TupleNames.OfCall( call, shapes ) );

                    // Box<( int x, int y )>.Empty
                    case MemberExpression { Expression: null } member:
                        return TupleNames.Set( member, TupleNames.OfMember( member.Member, TupleNames.Of( targetExpression ) ) );

                    default:
                        return result;
                }
            } );
    }
}
