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
    private static Parser<Expression> IndexerAccessParser( Expression targetExpression, Parser<Expression> expression )
    {
        return If(
                ctx => ctx.StartsWith( "[" ) && !ctx.IsAfterBody(),
                Between(
                    OpenBracket,
                    Separated( Terms.Char( ',' ), Located( Value( expression ) ) ),
                    CloseBracket
                )
            )
            .Then( ( ctx, located ) =>
            {
                var (_, resolver) = ctx;
                Expression[] indexes = [.. located.Select( index => index.Value )];

                TargetTypedExpression.ThrowIfNoTarget( targetExpression );

                try
                {
                    return GetFromEnd( ctx, targetExpression, indexes ) ?? resolver.RewriteIndexerExpression( targetExpression, indexes );
                }
                catch ( WrongIndexException exception ) when ( located.Count == 1 )
                {
                    throw ScriptError.At( ctx, located[0].Offset, exception );
                }
            }
        );
    }

    // Names what is missing, or else shows the argument that can't be read, if it is known

    private static SyntaxException FindInvalidArgument( ParseContext context, string message )
    {
        var mistake = context.FindMistake( message );

        return context is XsContext { InvalidArgument: var place } && place > context.Scanner.Cursor.Offset && mistake.Text == message
            ? new SyntaxException( message, context.Scanner.Cursor, place )
            : mistake;
    }

    private static Parser<Expression> MemberAccessParser( Expression targetExpression, Parser<Expression> expression )
    {
        return If( static ctx => !ctx.StartsWith( ".." ), Terms.Char( '.' ) ) // ".." is a range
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
                    throw new SyntaxException( $"The expression before '.{name}' has no value.", ctx.Scanner.Cursor, memberName.Offset );

                if ( args == null && ctx.StartsWith( "(" ) )
                    throw FindInvalidArgument( ctx, $"The arguments of '{name}' are not valid." );

                var (_, resolver) = ctx;

                if ( args == null && targetExpression is not ConstantExpression && TupleNames.FindField( targetExpression, name ) is { } field )
                    return field;

                // t.Item1( 2 ), where the member holds a function

                if ( args != null && typeArgs == null && targetExpression is not ConstantExpression { Value: Type } && FindFunction( resolver, targetExpression, name ) is { } function )
                    return InvokeFunction( function, args );

                return args is NamedArguments named
                    ? CallInOrder( named, name, resolver.GetParameterNames( TypeResolver.TypeOf( targetExpression ), name ), Rewrite )
                    : Rewrite( args );

                Expression Rewrite( IReadOnlyList<Expression> args )
                {
                    TupleNames.Prepare( targetExpression, args, shapes );

                    var result = resolver.RewriteMemberExpression( targetExpression, name, typeArgs, args );

                    if ( result is MethodCallExpression { Method: var called } && InterpretedScript.FindMistake( called ) is { } mistake )
                        throw new SyntaxException( mistake, ctx.Scanner.Cursor, memberName.Offset );

                    if ( args is OrderedArguments && result is MethodCallExpression { Object: null } made && targetExpression is not ConstantExpression { Value: Type } )
                        ExtensionCalls.AddOrUpdate( made, null );

                    if ( result is MethodCallExpression onStruct && CallWhereKept( onStruct, targetExpression ) is { } kept )
                        return TupleNames.Set( kept, TupleNames.OfCall( onStruct, shapes ) );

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
                }
            } );
    }

    // span[0].Move() and Load()[^1].Move() change the struct where it is kept, as array[0].Move() does. The item of a
    // span is a copy in a tree, so this puts it back. Null when the call is right as it is.

    private static Expression CallWhereKept( MethodCallExpression call, Expression target )
    {
        if ( call.Object != target || !target.Type.IsValueType || call.Method.DeclaringType != target.Type || IsReadOnly( target.Type ) || IsReadOnly( call.Method ) )
            return null;

        var root = target;

        while ( root is MemberExpression { Member: System.Reflection.FieldInfo, Expression: { Type.IsValueType: true } owner } )
            root = owner;

        var place = ElementPlace.Find( root );
        var item = (place?.Element ?? root) as IndexExpression;
        var isInSpan = item != null && SpanItems.SpanOf( item ) != null;

        if ( isInSpan ? !item.Indexer.CanWrite : place == null || item is not { Indexer: null } )
            return null;

        var variables = new List<ParameterExpression>();
        var body = new List<Expression>();
        var held = HoldTarget( target, variables, body );

        if ( !isInSpan )
            return Block( variables, [.. body, call.Update( held, call.Arguments )] );

        var copy = Variable( target.Type, "item" );
        var changed = call.Update( copy, call.Arguments );

        if ( call.Type == typeof( void ) )
            return Block( [.. variables, copy], [.. body, Assign( copy, held ), changed, AssignValue( held, copy ), Empty()] );

        var result = Variable( call.Type, "result" );
        return Block( [.. variables, copy, result], [.. body, Assign( copy, held ), Assign( result, changed ), AssignValue( held, copy ), result] );

        static bool IsReadOnly( System.Reflection.MemberInfo member ) =>
            member is Type { IsPrimitive: true } or Type { IsEnum: true } ||
            member.GetCustomAttributesData().Any( data => data.AttributeType.FullName == "System.Runtime.CompilerServices.IsReadOnlyAttribute" );
    }

    private static Expression FindFunction( TypeResolver resolver, Expression target, string name )
    {
        if ( TupleNames.FindField( target, name ) is { } field )
            return field;

        var type = resolver.ResolveMember( target.Type, name ) switch
        {
            System.Reflection.PropertyInfo { GetMethod: not null } property when property.GetIndexParameters().Length == 0 => property.PropertyType,
            System.Reflection.FieldInfo { } member => member.FieldType,
            _ => null
        };

        return typeof( Delegate ).IsAssignableFrom( type ) ? resolver.RewriteMemberExpression( target, name, null, null ) : null;
    }
}
