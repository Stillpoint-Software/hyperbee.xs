using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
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
                        ctx.AddDeclaration( name, parameter, paramName.Offset + name.Length );

                        return parameter;

                    } ).ToArray();
                } );
        }
    }

    // F( b: 1 ) uses the name of a parameter

    private static void AddArgumentNames( ParseContext context, Expression target, IReadOnlyList<Expression> args )
    {
        if ( context is not XsContext { Names: { } places } || args is not NamedArguments named || target is not ParameterExpression variable || !Functions.TryGetValue( variable, out var function ) )
            return;

        for ( var i = 0; i < named.Count; i++ )
        {
            var parameter = named.Names[i] == null ? -1 : Array.FindIndex( function.Parameters, known => known.Name == named.Names[i] );

            if ( parameter >= 0 )
                places.UseArgument( named.Offsets[i], named.Names[i], function.ParameterOffsets[parameter] );
        }
    }

    private static Parser<Expression> LambdaInvokeParser( Expression targetExpression, int start, Parser<Expression> expression )
    {
        return If(
                ctx => ctx.StartsWith( "(" ) && !ctx.IsAfterBody(),
                Between(
                    Terms.Char( '(' ),
                    LocatedArgsParser( expression ),
                    Terms.Char( ')' )
                )
            )
            .Named( "invoke" )
            .Then<Expression>( ( ctx, parts ) =>
            {
                AddArgumentNames( ctx, targetExpression, parts.Args );

                try
                {
                    return InvokeFunction( targetExpression, parts.Args );
                }
                catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) && FindPlace( ctx, exception, parts.Args, parts.Offsets ) is { } place )
                {
                    throw ScriptError.At( ctx, place, exception );
                }
            } );

        // The name that no parameter has, the first argument that is one too many, or else the name of the function

        int? FindPlace( ParseContext ctx, Exception exception, IReadOnlyList<Expression> args, int[] offsets )
        {
            if ( exception is SyntaxException { Place: { } named } )
                return named;

            if ( args is not NamedArguments && targetExpression.Type.GetMethod( "Invoke" )?.GetParameters().Length is { } count && count < offsets.Length )
                return offsets[count];

            var text = ctx.Scanner.Cursor.Buffer;
            var name = start;

            SourceText.SkipSpace( text, ref name );
            return targetExpression is ParameterExpression && Character.IsIdentifierStart( text[name] ) ? name : null;
        }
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

            return CallInOrder( named, (targetExpression as ParameterExpression)?.Name, [[.. names]], ordered =>
            {
                var all = own?.Complete( ordered ) ?? ordered;

                if ( !all.Any( arg => arg is MissingArgumentExpression ) )
                    return InvokeFunction( targetExpression, all );

                var missing = names.Where( ( _, i ) => i < all.Count && all[i] is MissingArgumentExpression && own?.Defaults[i] == null );
                throw new SyntaxException( $"The function needs a value for {string.Join( " and ", missing.Select( name => $"'{name}'" ) )}." );
            }, isDelegate: own == null );
        }

        args = own?.Complete( args ) ?? args;

        args = CheckModifiers( targetExpression, invoke, args );
        TupleNames.Prepare( targetExpression, args );

        return ScriptError.Build<Expression>(
            () => Invoke( targetExpression, TypeResolver.ConvertArguments( invoke, args ) ),
            () => $"This function takes {TypeResolver.Describe( invoke.GetParameters().Select( parameter => parameter.ParameterType ) )}, but was given {TypeResolver.Describe( args.Select( arg => arg.Type ) )}." );
    }
}

