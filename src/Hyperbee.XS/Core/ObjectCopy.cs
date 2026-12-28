using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

/// <summary>
/// A copy of an anonymous object with some new values: order with { Id = 2 }.
/// </summary>
internal sealed record ObjectCopy( Expression Source, string[] Names, IReadOnlyList<Expression> Values )
{
    private static readonly ConditionalWeakTable<Expression, ObjectCopy> Written = new();

    /// <summary>
    /// The copy that a block makes, as the script has it, or null.
    /// </summary>
    public static ObjectCopy FindWritten( Expression block ) => Written.TryGetValue( block, out var written ) ? written : null;

    public static Expression Create( Expression source, string[] names, IReadOnlyList<Expression> values )
    {
        // The object and the values run once, in the order of the script

        var type = source.Type;
        var held = TupleNames.Variable( source, "source" );
        var given = values.Select( ( value, i ) => Variable( value.Type, names[i] ) ).ToArray();
        var constructor = type.GetConstructors()[0];
        var properties = AnonymousTypes.NamesOf( type )?.Select( name => type.GetProperty( name )! ).ToArray() ?? type.GetProperties();

        var arguments = properties.Select( property => Array.IndexOf( names, property.Name ) is var at and >= 0 ? (Expression) given[at] : Property( held, property ) );
        var created = properties.Length == 0 ? New( constructor ) : New( constructor, arguments, properties );

        var block = Block(
            type,
            [held, .. given],
            [Assign( held, source ), .. values.Select( ( value, i ) => Assign( given[i], value ) ), TupleNames.Set( created, TupleNames.Of( source ) )] );

        Written.Add( block, new ObjectCopy( source, names, values ) );
        return TupleNames.Set( block, TupleNames.Of( source ) );
    }
}
