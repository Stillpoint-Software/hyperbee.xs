using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS;

public partial class XsParser
{
    private static Parser<Expression> LambdaParser( Parser<Expression> typeConstant, Deferred<Expression> expression )
    {
        return If(
                ctx => ctx.StartsWith( "(" ),
                Located( Between(
                    OpenParen,
                    Parameters( typeConstant ),
                    CloseParen
                ) )
            )
            // The condition above already means this only runs on "(", but Parlot
            // cannot read a condition, and the Between cannot declare a start char
            // of its own: OpenParen is Terms.Char( '(' ).ElseError(...), and
            // ElseError throws rather than failing, so as far as Parlot can tell it
            // matches anywhere. Lookup states what the condition enforces, which is
            // what lets the 'primary' choice skip the lambda on any other char.
            .Lookup( skipWhiteSpace: true, '(' )
            .AndSkip( Terms.Text( "=>" ) )
            .And( expression )
            .Named( "lambda" )
            .Then<Expression>( static ( ctx, parts ) =>
            {
                var (parameters, body) = parts;

                try
                {
                    return CreateLambda( ctx, body, parameters.Value, parameters.Offset );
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
                    Always().Then( static ( ctx, _ ) => ReadModifier( ctx ) ).And( typeConstant ).And( Terms.Identifier().ElseInvalidIdentifier() ),
                    0,
                    int.MaxValue
                )
                .Named( "parameters" )
                .Then( static ( ctx, parts ) =>
                {
                    var (scope, _) = ctx;
                    scope.EnterScope( FrameType.Method );

                    if ( parts == null )
                        return [];

                    return parts.Select( p =>
                    {
                        var (modifier, typeName, paramName) = p;

                        var type = (Type) ((ConstantExpression) typeName).Value;

                        var name = paramName.ToString()!;
                        var parameter = TupleNames.Set( CreateParameter( scope, type, name, modifier ), TupleNames.Of( typeName ) );

                        ctx.ThrowIfDeclared( name, paramName.Offset + name.Length );
                        scope.Variables.Add( name, parameter );

                        return parameter;

                    } ).ToArray();
                } );
        }
    }

    private static Parser<Expression> LambdaInvokeParser( Expression targetExpression, Parser<Expression> expression )
    {
        return If(
                ctx => ctx.StartsWith( "(" ) && !ctx.IsAfterBody(),
                Between(
                    Terms.Char( '(' ),
                    ArgsParser( expression ),
                    Terms.Char( ')' )
                )
            )
            .Named( "invoke" )
            .Then<Expression>( args => InvokeFunction( targetExpression, args ) );
    }

    private static Expression InvokeFunction( Expression targetExpression, IReadOnlyList<Expression> args )
    {
        TargetTypedExpression.ThrowIfNoTarget( targetExpression );

        if ( !typeof( Delegate ).IsAssignableFrom( targetExpression.Type ) || targetExpression.Type.GetMethod( "Invoke" ) is not { } invoke )
            throw new SyntaxException( $"Only a function can be called, but this is a '{targetExpression.Type}'." );

        var own = targetExpression is ParameterExpression variable && Functions.TryGetValue( variable, out var function ) ? function : null;

        if ( args is NamedArguments named )
        {
            var names = own == null ? invoke.GetParameters().Select( parameter => parameter.Name ) : own.Parameters.Select( parameter => parameter.Name );

            return CallInOrder( named, own?.Name ?? "The function", [[.. names]], ordered =>
            {
                var all = own?.Complete( ordered ) ?? ordered;

                if ( !all.Any( arg => arg is MissingArgumentExpression ) )
                    return InvokeFunction( targetExpression, all );

                var missing = names.Where( ( _, i ) => i < all.Count && all[i] is MissingArgumentExpression && own?.Defaults[i] == null );
                throw new SyntaxException( $"The function needs a value for {string.Join( " and ", missing.Select( name => $"'{name}'" ) )}." );
            } );
        }

        args = own?.Complete( args ) ?? args;

        args = CheckModifiers( targetExpression, invoke, args );
        TupleNames.Prepare( targetExpression, args );

        return ScriptError.Build<Expression>(
            () => Invoke( targetExpression, TypeResolver.ConvertArguments( invoke, args ) ),
            () => $"This function takes {TypeResolver.Describe( invoke.GetParameters().Select( parameter => parameter.ParameterType ) )}, but was given {TypeResolver.Describe( args.Select( arg => arg.Type ) )}." );
    }
}

