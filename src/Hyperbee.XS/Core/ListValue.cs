using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

/// <summary>
/// A value in a list, or a collection whose items go into it, as "a" does in [1, .. a].
/// </summary>
internal readonly record struct ListItem( Expression Value, bool IsSpread );

// Lists: [1, 2]. A list is a List<T> of the one type that all its values convert to, until the place
// where it goes asks for another collection.

internal static class ListValue
{
    private static readonly ConditionalWeakTable<Expression, IReadOnlyList<ListItem>> Written = new();

    public static Expression Literal( IReadOnlyList<ListItem> items )
    {
        var values = items.SelectMany( ItemsFor ).ToArray();

        if ( Array.Exists( values, value => value == null ) || ImplicitConversion.FindCommonType( values ) is not { } type )
            return new UntypedListExpression( items );

        SpanItems.ThrowIfHeld( type, "A list" );

        var list = Bind( items, typeof( List<> ).MakeGenericType( type ) );

        if ( list == null )
            return new UntypedListExpression( items );

        Written.Add( list, items );
        return TargetTypedExpression.WithChoice( list, target => Bind( items, target ) );
    }

    /// <summary>
    /// The values that a list is made of here, or null when it comes from somewhere else.
    /// </summary>
    public static IReadOnlyList<ListItem> ItemsOf( Expression list ) =>
        list is UntypedListExpression untyped ? untyped.Items : Written.TryGetValue( list, out var items ) ? items : null;

    /// <summary>
    /// Whether this is a list that is written here, or a choice with one.
    /// </summary>
    public static bool IsList( Expression value ) =>
        ItemsOf( value ) != null || value is ConditionalExpression choice && (IsList( choice.IfTrue ) || IsList( choice.IfFalse ));

    // The values that say what a list holds. A collection has one that stands in for its items, and a
    // choice such as b ? [1] : [] has those of its lists. A null says that it isn't known.

    private static IEnumerable<Expression> ItemsFor( ListItem item )
    {
        if ( !item.IsSpread )
            return [item.Value];

        if ( ItemTypeOf( item.Value.Type ) is { } type )
            return [TupleNames.Set( Parameter( type ), TupleNames.OfItem( item.Value ) )];

        return item.Value switch
        {
            UntypedListExpression list => list.Items.SelectMany( ItemsFor ),
            UntypedChoiceExpression choice => choice.Values.SelectMany( value => ItemsFor( new( value, IsSpread: true ) ) ),
            _ => [null]
        };
    }

    /// <summary>
    /// The type of what a collection holds, or null when the type is not a collection.
    /// </summary>
    public static Type ItemTypeOf( Type type )
    {
        if ( type.IsSZArray )
            return type.GetElementType();

        if ( IsSequence( type ) )
            return type.GetGenericArguments()[0];

        return type.GetInterfaces().FirstOrDefault( IsSequence )?.GetGenericArguments()[0]
            ?? (typeof( IEnumerable ).IsAssignableFrom( type ) ? typeof( object ) : null);

        static bool IsSequence( Type candidate ) => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof( IEnumerable<> );
    }

    // The type to create for a type that is asked for, what it holds, and what makes the type of an array,
    // if anything does. Null when a list can't be one.

    private static (Type Created, Type Item, Func<Expression, Expression> Finish)? FindCollection( Type type )
    {
        if ( type.ContainsGenericParameters )
            return null;

        if ( type.IsSZArray )
            return (type, type.GetElementType(), null);

        if ( FindBuilder( type ) is var (item1, finish) )
            return (item1.MakeArrayType(), item1, finish);

        if ( type.IsInterface )
        {
            return type.IsGenericType && type.GetGenericArguments() is [var only] && !only.IsByRefLike && typeof( List<> ).MakeGenericType( only ) is var list && type.IsAssignableFrom( list )
                ? (list, only, null)
                : null;
        }

        if ( type.IsAbstract || !type.IsValueType && type.GetConstructor( Type.EmptyTypes ) == null )
            return null;

        return ItemTypeOf( type ) is { } item && type.GetMethod( "Add", [item] ) is { IsStatic: false } ? (type, item, null) : null;
    }

    /// <summary>
    /// Compares two types that a list can be, for a method that takes both. Negative when the first is better.
    /// </summary>
    public static int Compare( Expression list, Type one, Type other )
    {
        // Something that holds the values, sooner than an object that is the list

        if ( ItemTypeOf( one ) == null != (ItemTypeOf( other ) == null) )
            return ItemTypeOf( one ) == null ? 1 : -1;

        // The type of the values as they are: [Task.FromResult( 1 )] holds tasks that have a result

        if ( ItemTypeOf( list.Type ) is { } item && ItemTypeOf( one ) == item != (ItemTypeOf( other ) == item) )
            return ItemTypeOf( one ) == item ? -1 : 1;

        // An array sooner than a span, which can't be kept, and a span sooner than what is made from one

        return RankOf( one ).CompareTo( RankOf( other ) );
    }

    private static int RankOf( Type type ) =>
        !type.IsGenericType ? 0
        : type.GetGenericTypeDefinition() == typeof( ReadOnlySpan<> ) ? 1
        : type.GetGenericTypeDefinition() == typeof( Span<> ) ? 2
        : FindBuilder( type ) != null ? 3 : 0;

    // A span, and a type that says which method makes it from its values, as ImmutableArray does

    private static (Type Item, Func<Expression, Expression> Finish)? FindBuilder( Type type )
    {
        if ( !type.IsGenericType || type.GetGenericArguments() is not [var item] || item.IsByRefLike )
            return null;

        if ( type.GetGenericTypeDefinition() is var definition && (definition == typeof( Span<> ) || definition == typeof( ReadOnlySpan<> )) )
            return (item, array => New( type.GetConstructor( [array.Type] )!, array ));

        // .NET Standard doesn't have the attribute

        var builder = type.GetCustomAttributesData().FirstOrDefault( data => data.AttributeType.FullName == "System.Runtime.CompilerServices.CollectionBuilderAttribute" );

        if ( builder?.ConstructorArguments is not [{ Value: Type owner }, { Value: string name }] )
            return null;

        // One that takes an array works everywhere. .NET's interpreter can't hold a span.

        var methods = owner.GetMethods( BindingFlags.Public | BindingFlags.Static )
            .Where( method => method.Name == name && method.IsGenericMethodDefinition && method.GetGenericArguments().Length == 1 && method.GetParameters().Length == 1 )
            .Select( method => method.MakeGenericMethod( item ) )
            .Where( method => type.IsAssignableFrom( method.ReturnType ) )
            .ToArray();

        if ( Array.Find( methods, method => method.GetParameters()[0].ParameterType == item.MakeArrayType() ) is { } takesArray )
            return (item, array => ToType( Call( takesArray, array ) ));

        var span = typeof( ReadOnlySpan<> ).MakeGenericType( item );

        return Array.Find( methods, method => method.GetParameters()[0].ParameterType == span ) is { } takesSpan
            ? (item, array => ToType( Call( takesSpan, New( span.GetConstructor( [array.Type] )!, array ) ) ))
            : null;

        Expression ToType( Expression value ) => value.Type == type ? value : Expression.Convert( value, type );
    }

    public static Expression Bind( IReadOnlyList<ListItem> items, Type type )
    {
        if ( FindCollection( type ) is not var (created, itemType, finish) )
            return null;

        var values = new Expression[items.Count];

        for ( var i = 0; i < values.Length; i++ )
        {
            values[i] = Convert( items[i], itemType );

            if ( values[i] == null )
                return null;
        }

        var shape = created.IsArray || created.IsGenericType && created.GetGenericArguments().Length == 1
            ? TupleNames.OfItems( itemType, [.. items.SelectMany( ItemsFor ).OfType<Expression>()] )
            : null;

        var isFilled = items.Any( item => item.IsSpread );

        var result = isFilled
            ? Fill( created, itemType, items, values, shape )
            : Create( created, itemType, values, shape );

        if ( isFilled && (created.IsArray || created.IsGenericType && created.GetGenericTypeDefinition() == typeof( List<> )) && items.All( HasItemType ) )
            Filled.Add( result, items );

        return TupleNames.Set( finish == null ? result : finish( result ), shape );

        bool HasItemType( ListItem item ) =>
            item.Value is not (TargetTypedExpression or LambdaExpression or ConstantExpression { Value: null }) && !IsList( item.Value ) &&
            (item.IsSpread ? ItemTypeOf( item.Value.Type ) : item.Value.Type) == itemType;
    }

    private static readonly ConditionalWeakTable<Expression, IReadOnlyList<ListItem>> Filled = new();

    /// <summary>
    /// The items of the list that a block fills, when they say what type it has, or null.
    /// </summary>
    public static IReadOnlyList<ListItem> FindFilled( Expression block ) => Filled.TryGetValue( block, out var items ) ? items : null;

    /// <summary>
    /// Why a list can't be a type.
    /// </summary>
    public static string WhyNot( IReadOnlyList<ListItem> items, Type type )
    {
        if ( FindCollection( type ) is not var (_, itemType, _) )
            return $"A list can't be a '{type}'. It can be an array, a List, a span, an immutable collection, or a type with an empty constructor and an 'Add' method for one value.";

        var wrong = items.First( item => Convert( item, itemType ) == null );

        TargetTypedExpression.ThrowIfNoTarget( wrong.Value );
        return $"A '{type}' can't hold {(wrong.IsSpread ? "the items of " : "")}a '{wrong.Value.Type}'.";
    }

    private static Expression Convert( ListItem item, Type type )
    {
        var value = item.Value;

        if ( !item.IsSpread )
            return ImplicitConversion.TryConvertExactly( value, type, out var converted ) ? converted : null;

        var sequence = typeof( IEnumerable<> ).MakeGenericType( type );

        if ( ImplicitConversion.TryConvertExactly( value, sequence, out var source ) )
            return source;

        if ( value is TargetTypedExpression || ItemTypeOf( value.Type ) is not { } from )
            return null;

        // An old collection says nothing about its items

        if ( !typeof( IEnumerable<> ).MakeGenericType( from ).IsAssignableFrom( value.Type ) )
            value = Call( typeof( Enumerable ), nameof( Enumerable.Cast ), [from], value );

        var each = Parameter( from, "item" );

        return ImplicitConversion.TryConvertExactly( each, type, out var body )
            ? from == type ? value : Call( typeof( Enumerable ), nameof( Enumerable.Select ), [from, type], value, Lambda( body, each ) )
            : null;
    }

    private static Expression Create( Type type, Type itemType, Expression[] values, TupleShape shape )
    {
        if ( type.IsArray )
            return NewArrayInit( itemType, values );

        var add = type.GetMethod( "Add", [itemType] )!;
        var empty = TupleNames.Set( New( type ), shape );
        return values.Length == 0 ? empty : ListInit( empty, values.Select( value => ElementInit( add, value ) ) );
    }

    // [1, .. a] is written out as the calls that fill it

    private static Expression Fill( Type type, Type itemType, IReadOnlyList<ListItem> items, Expression[] values, TupleShape shape )
    {
        var listType = typeof( List<> ).MakeGenericType( itemType );
        var filled = type.IsArray ? listType : type;
        var add = filled.GetMethod( "Add", [itemType] )!;
        var list = TupleNames.Set( Variable( filled, "list" ), shape );
        var body = new List<Expression> { Assign( list, TupleNames.Set( New( filled ), shape ) ) };

        for ( var i = 0; i < values.Length; i++ )
        {
            if ( !items[i].IsSpread )
            {
                body.Add( Call( list, add, values[i] ) );
            }
            else if ( filled == listType )
            {
                body.Add( Call( list, listType.GetMethod( "AddRange" )!, values[i] ) );
            }
            else
            {
                var each = Parameter( itemType, "item" );
                var copy = New( listType.GetConstructor( [typeof( IEnumerable<> ).MakeGenericType( itemType )] )!, values[i] );
                body.Add( Call( copy, listType.GetMethod( "ForEach" )!, Lambda( typeof( Action<> ).MakeGenericType( itemType ), Call( list, add, each ), each ) ) );
            }
        }

        body.Add( type.IsArray ? Call( list, listType.GetMethod( "ToArray" )! ) : list );
        return Block( type, [list], body );
    }
}

/// <summary>
/// A list that has no type of its own, because it is empty or its values have no common type.
/// </summary>
internal sealed class UntypedListExpression( IReadOnlyList<ListItem> items ) : TargetTypedExpression
{
    public IReadOnlyList<ListItem> Items => items;

    public override Exception NoTarget() => new SyntaxException( items.Count == 0
        ? "An empty list needs a type, as in 'List<int> x = [];'."
        : "The values of this list have no common type. Give it one, as in 'object[] x = [1, \"a\"];'." );

    public override Exception CannotBe( Type type ) => new SyntaxException( ListValue.WhyNot( items, type ) );
    public override Expression Bind( Type type ) => ListValue.Bind( items, type );
}
