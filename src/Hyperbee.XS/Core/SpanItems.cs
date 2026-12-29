using System.Linq.Expressions;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

/// <summary>
/// Reads and writes the items of a span. A span gives a reference to an item, which an expression tree
/// can't hold, so <c>s[0]</c> is <c>Instance[s, 0]</c>.
/// </summary>
public sealed class SpanItems<T>
{
    public static readonly SpanItems<T> Instance = new();

    private SpanItems()
    {
    }

    public T this[Span<T> span, int index]
    {
        get => span[index];
        set => span[index] = value;
    }
}

/// <summary>
/// Reads the items of a span that can't be changed.
/// </summary>
public sealed class ReadOnlySpanItems<T>
{
    public static readonly ReadOnlySpanItems<T> Instance = new();

    private ReadOnlySpanItems()
    {
    }

    public T this[ReadOnlySpan<T> span, int index] => span[index];
}

/// <summary>
/// The items of a span in an expression tree.
/// </summary>
public static class SpanItems
{
    /// <summary>
    /// The type of the items, or null for a type that is not a span.
    /// </summary>
    public static Type TypeOf( Type type ) => type.IsGenericType && IsSpan( type.GetGenericTypeDefinition() ) ? type.GetGenericArguments()[0] : null;

    /// <summary>
    /// An item of a span, which can be read, and assigned to unless the span is read-only.
    /// </summary>
    public static IndexExpression Item( Expression span, Expression index )
    {
        var definition = span.Type.GetGenericTypeDefinition() == typeof( Span<> ) ? typeof( SpanItems<> ) : typeof( ReadOnlySpanItems<> );
        var items = definition.MakeGenericType( TypeOf( span.Type ) );

        return Property( Field( null, items, "Instance" ), items.GetProperty( "Item" )!, span, index );
    }

    /// <summary>
    /// The span that an expression reads an item of, or null when it reads something else.
    /// </summary>
    internal static Expression SpanOf( Expression item ) =>
        item is IndexExpression { Indexer.DeclaringType: { IsGenericType: true } type } index &&
        type.GetGenericTypeDefinition() is var definition && (definition == typeof( SpanItems<> ) || definition == typeof( ReadOnlySpanItems<> ))
            ? index.Arguments[0] : null;

    /// <summary>
    /// The value to join to text. .NET makes text of an object, and a span can't be one.
    /// </summary>
    public static Expression ToText( Expression value ) =>
        TypeOf( value.Type ) == typeof( char ) ? Call( value, value.Type.GetMethod( "ToString", Type.EmptyTypes )! )
        : value.Type.IsByRefLike ? throw new SyntaxException( $"Text can't hold a '{value.Type}'. Copy its items first, as in 'ToArray()'." )
        : value;

    /// <summary>
    /// Refuses a span where .NET has to keep it, as in an array or the result of a task.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <param name="holder">What would hold it, as an error calls it: <c>An array</c>.</param>
    public static void ThrowIfHeld( Type type, string holder )
    {
        if ( type.IsByRefLike )
            throw new SyntaxException( $"{holder} can't hold a '{type}'. Copy its items first, as in 'ToArray()'." );
    }

    private static bool IsSpan( Type definition ) => definition == typeof( Span<> ) || definition == typeof( ReadOnlySpan<> );
}
