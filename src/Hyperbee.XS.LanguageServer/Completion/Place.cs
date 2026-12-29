using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.LanguageServer.Completion;

/// <summary>
/// What is known of a value: its type, and the names that the values of its tuples have.
/// </summary>
internal sealed record Place( Type Type, TupleShape? Shape = null )
{
    public Place( Expression value ) : this( value.Type, TupleNames.Of( value ) )
    {
    }

    /// <summary>
    /// The same value when it is not null.
    /// </summary>
    public Place WithoutNull() => Nullable.GetUnderlyingType( Type ) is { } type ? new Place( type, Shape?.Parts[0] ) : this;

    /// <summary>
    /// A value of a tuple.
    /// </summary>
    public Place? ItemAt( int index ) =>
        TupleValue.IsTuple( Type ) && TupleValue.TypesOf( Type ) is var types && index < types.Length ? new Place( types[index], Shape?.Parts[index] ) : null;

    public Place? MemberOf( string name )
    {
        if ( TupleValue.IsTuple( Type ) )
        {
            var index = Shape?.Names == null ? -1 : Array.IndexOf( Shape.Names, name );
            return ItemAt( index >= 0 ? index : name.StartsWith( "Item", StringComparison.Ordinal ) && int.TryParse( name[4..], out var number ) && number > 0 ? number - 1 : int.MaxValue );
        }

        return TypeCatalog.ValuesOf( Type ).FirstOrDefault( member => member.Name == name ) switch
        {
            PropertyInfo property => new Place( property.PropertyType, TupleNames.OfMember( property, Shape ) ),
            FieldInfo field => new Place( field.FieldType, TupleNames.OfMember( field, Shape ) ),
            _ => null
        };
    }
}
