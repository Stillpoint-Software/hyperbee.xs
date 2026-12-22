using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS;

public partial class XsParser
{
    private static Parser<Expression> LambdaParser( Parser<Expression> typeConstant, Deferred<Expression> expression )
    {
        return If(
                ctx => ctx.StartsWith( "(" ),
                Between(
                    OpenParen,
                    Parameters( typeConstant ),
                    CloseParen
                )
            )
            // The condition above already means this only runs on "(", but Parlot
            // cannot read a condition, and the Between cannot declare a start char
            // of its own: OpenParen is Terms.Char( '(' ).ElseError(...), and
            // ElseError throws rather than failing, so as far as Parlot can tell it
            // matches anywhere. Lookup states what the condition enforces, which is
            // what lets the 'primary' choice skip the lambda on any other char.
            .Lookup( skipWhiteSpace: true, '(' )
            .AndSkip( Terms.Text( "=>" ) )
            .And(
                expression
                .Then( static ( ctx, body ) =>
                {
                    var (_, _, frame) = ctx;
                    var returnLabel = frame.ReturnLabel;

                    if ( returnLabel == null )
                        return body;

                    if ( returnLabel.Type == typeof( void ) || !HasFinalValue( body ) )
                    {
                        return Block(
                            body,
                            Label( returnLabel, Default( returnLabel.Type ) )
                        );
                    }

                    if ( returnLabel.Type != body.Type )
                        throw new InvalidOperationException( $"Mismatched return types: Expected {returnLabel.Type}, found {body.Type}." );

                    return Block( Label( returnLabel, body ) );
                } )
            )
            .Named( "lambda" )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (parameters, body) = parts;

                try
                {
                    return Lambda( ctx.WithInterruptCheck( body ), parameters );
                }
                finally
                {
                    ctx.ExitScope();
                }
            } );

        static Parser<ParameterExpression[]> Parameters( Parser<Expression> typeConstant )
        {
            return Separated(
                    Terms.Char( ',' ),
                    typeConstant.And( Terms.Identifier().ElseInvalidIdentifier() ),
                    0,
                    int.MaxValue
                )
                .Named( "parameters" )
                .Then( static ( ctx, parts ) =>
                {
                    var (scope, resolver) = ctx;
                    scope.EnterScope( FrameType.Method );

                    if ( parts == null )
                        return [];

                    return parts.Select( p =>
                    {
                        var (typeName, paramName) = p;

                        var type = resolver.ResolveType( typeName.ToString() )
                                   ?? throw new InvalidOperationException( $"Unknown type: {typeName}." );

                        var name = paramName.ToString()!;
                        var parameter = Parameter( type, name );

                        scope.Variables.Add( name, parameter );

                        return parameter;

                    } ).ToArray();
                } );
        }
    }

    private static Parser<Expression> LambdaInvokeParser( Expression targetExpression, Parser<Expression> expression )
    {
        return Between(
                Terms.Char( '(' ),
                ArgsParser( expression ),
                Terms.Char( ')' )
            )
            .Named( "invoke" )
            .Then<Expression>( args => Invoke( targetExpression, args )
        );
    }
}

