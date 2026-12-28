using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

// What follows "new T" between braces: members, keys or items, and initializers for what these hold

public partial class XsParser
{
    // The braces of "Name = { A = 1 }" and "Name = { 1, 2 }". Those of "Name = { F(); 5; }" are a block.

    private sealed class NestedInitializerParser( Parser<IReadOnlyList<Initializer>> initializers ) : Parser<IReadOnlyList<Initializer>>, ISeekable
    {
        public bool CanSeek => true;
        public char[] ExpectedChars => ['{'];
        public bool SkipWhitespace => true;

        public override bool Parse( ParseContext context, ref ParseResult<IReadOnlyList<Initializer>> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            context.SkipWhiteSpace();

            var parsed = IsInitializer( cursor.Span, out var first ) &&
                initializers.Parse( context, ref result ) &&
                !IsBlock( context, result.Value, start.Offset + first );

            if ( !parsed )
                cursor.ResetPosition( start );

            context.ExitParser( this );
            return parsed;
        }

        // A block has a ';' after its first statement

        private static bool IsInitializer( ReadOnlySpan<char> text, out int first )
        {
            first = 0;

            if ( text.IsEmpty || text[0] != '{' )
                return false;

            first = 1;
            SourceText.SkipSpace( text, ref first );

            var end = SourceText.SkipExpression( text, first );
            return end < text.Length && text[end] is ',' or '}';
        }

        // A statement with a body of its own needs no ';', as in { if ( a ) { 1; } else { 2; } }

        private static bool IsBlock( ParseContext context, IReadOnlyList<Initializer> items, int first ) =>
            items is [{ Member: null, Keys: null }] && context is XsContext xsContext && xsContext.Body.Start == first;
    }

    // An expression tree has nodes for members and items, also inside each other. It has none for a key, and
    // .NET's interpreter fills a copy of a struct.

    private static bool CanBind( TypeResolver resolver, Type type, IReadOnlyList<Initializer> initial ) => initial.All( item =>
    {
        if ( item.Member == null )
            return false;

        if ( item.Nested == null )
            return true;

        var (_, memberType) = FindMember( resolver, type, item );
        return !memberType.IsValueType && (HoldsItems( item.Nested ) || CanBind( resolver, memberType, item.Nested ));
    } );

    private static bool HoldsItems( IReadOnlyList<Initializer> initial ) =>
        initial.All( item => item.Member == null && item.Keys == null );

    private static List<MemberBinding> BindMembers( TypeResolver resolver, Type type, TupleShape shape, IReadOnlyList<Initializer> initial )
    {
        var bindings = new List<MemberBinding>();

        foreach ( var item in initial )
        {
            var (member, memberType) = FindMember( resolver, type, item );
            var memberShape = TupleNames.OfMember( member, shape );

            if ( item.Nested == null )
            {
                TupleNames.Expect( item.Values[0], memberType, memberShape );

                bindings.Add( ScriptError.Build(
                    () => Bind( member, ImplicitConversion.ConvertOrKeep( item.Values[0], memberType ) ),
                    () => $"'{item.Member}' is a '{memberType}', and can't be set to a '{item.Values[0].Type}'." ) );
            }
            else if ( item.Nested.Count > 0 )
            {
                bindings.Add( HoldsItems( item.Nested )
                    ? ListBind( member, AddItems( resolver, TupleNames.Set( Parameter( memberType ), memberShape ), item.Nested ) )
                    : MemberBind( member, BindMembers( resolver, memberType, memberShape, item.Nested ) ) );
            }
        }

        return bindings;
    }

    private static (MemberInfo Member, Type Type) FindMember( TypeResolver resolver, Type type, Initializer item )
    {
        var member = resolver.ResolveMember( type, item.Member ) is { } found and (PropertyInfo or FieldInfo)
            ? found
            : throw new InvalidOperationException( $"Member '{item.Member}' not found on type '{type}'." );

        var memberType = member is FieldInfo field ? field.FieldType : ((PropertyInfo) member).PropertyType;

        if ( item.Nested == null )
        {
            if ( member is PropertyInfo { CanWrite: false } or FieldInfo { IsInitOnly: true } )
                throw new InvalidOperationException( $"'{item.Member}' of '{type}' can't be written." );
        }
        else if ( member is PropertyInfo { CanRead: false } )
            throw new InvalidOperationException( $"'{item.Member}' of '{type}' can't be read, so what it holds can't be filled." );
        else if ( member is PropertyInfo && memberType.IsValueType && item.Nested.Count > 0 )
            throw new InvalidOperationException( $"'{item.Member}' gives a copy of a '{memberType}', so it can't be filled. Give it a new value: {item.Member} = new {memberType.Name} {{ ... }}." );

        return (member, memberType);
    }

    private static IEnumerable<ElementInit> AddItems( TypeResolver resolver, Expression target, IReadOnlyList<Initializer> initial ) => initial.Select( item =>
    {
        TupleNames.Prepare( target, item.Values );

        var add = resolver.ResolveMethod( target.Type, "Add", null, item.Values );

        if ( add == null || add.IsStatic )
            throw new InvalidOperationException( $"Type '{target.Type}' has no Add method that takes the values of its initializer." );

        return ElementInit( add, TypeResolver.ConvertArguments( add, item.Values ) );
    } );

    // Writes an initializer out. "target" makes what is filled, which is read again for each part, as in C#.

    private static void FillObject( TypeResolver resolver, Func<Expression> target, IReadOnlyList<Initializer> initial, List<ParameterExpression> variables, List<Expression> body )
    {
        if ( HoldsItems( initial ) )
        {
            foreach ( var item in AddItems( resolver, target(), initial ) )
                body.Add( Call( target(), item.AddMethod, item.Arguments ) );

            return;
        }

        foreach ( var item in initial )
        {
            Func<Expression> part;

            if ( item.Member is { } member )
            {
                var type = target().Type;

                if ( item.Nested != null )
                    FindMember( resolver, type, item );

                part = () => resolver.RewriteMemberExpression( target(), member, null, null );
            }
            else if ( item.Keys is { } keys )
            {
                var held = item.Nested == null ? keys : HoldKeys( keys );
                part = () => resolver.RewriteIndexerExpression( target(), held );

                if ( item.Nested is { Count: > 0 } && part() is var value && value.Type.IsValueType && value is not (BinaryExpression or IndexExpression { Indexer: null }) )
                    throw new InvalidOperationException( $"The item is a copy of a '{value.Type}', so it can't be filled. Give it a new value." );
            }
            else
                throw new InvalidOperationException( "An initializer cannot mix keys and values." );

            if ( item.Nested == null )
                body.Add( AssignValue( part(), item.Values[0] ) );
            else
                FillObject( resolver, part, item.Nested, variables, body );
        }

        Expression[] HoldKeys( IReadOnlyList<Expression> keys ) => [.. keys.Select( key =>
        {
            TargetTypedExpression.ThrowIfNoTarget( key );

            if ( key is ConstantExpression )
                return key;

            var variable = TupleNames.Variable( key );
            variables.Add( variable );
            body.Add( Assign( variable, key ) );
            return variable;
        } )];
    }
}
