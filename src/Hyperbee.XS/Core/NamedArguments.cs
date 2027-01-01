using System.Collections;
using System.Linq.Expressions;
using System.Reflection;

namespace Hyperbee.XS.Core;

// f( 1, name: 2 )

internal sealed class NamedArgumentExpression( string name, Expression value, int offset ) : Expression
{
    public string Name => name;
    public Expression Value => value;
    public int Offset => offset;

    public override ExpressionType NodeType => ExpressionType.Extension;
    public override Type Type => value.Type;
}

/// <summary>
/// The default of a parameter that a call leaves out before others that it gives.
/// </summary>
internal sealed class MissingArgumentExpression : Expression
{
    public override ExpressionType NodeType => ExpressionType.Extension;
    public override Type Type => typeof( void );
}

/// <summary>
/// The arguments of a call as the script writes them, of which some have a name.
/// </summary>
internal sealed class NamedArguments( IReadOnlyList<Expression> values, string[] names, int[] offsets ) : IReadOnlyList<Expression>
{
    public string[] Names => names;
    public int[] Offsets => offsets;

    /// <summary>
    /// Where the first name is that is unknown, or that is there twice.
    /// </summary>
    public int? FindWrongName( string unknown )
    {
        var wrong = Array.FindIndex( names, name => name != null && name == unknown );

        for ( var i = 0; wrong < 0 && i < names.Length; i++ )
        {
            if ( names[i] != null && Array.IndexOf( names, names[i] ) < i )
                wrong = i;
        }

        return wrong < 0 ? null : offsets[wrong];
    }

    public int Count => values.Count;
    public Expression this[int index] => values[index];
    public IEnumerator<Expression> GetEnumerator() => values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public static IReadOnlyList<Expression> Create( IReadOnlyList<Expression> args ) => args.Any( arg => arg is NamedArgumentExpression )
        ? new NamedArguments(
            [.. args.Select( arg => arg is NamedArgumentExpression named ? named.Value : arg )],
            [.. args.Select( arg => (arg as NamedArgumentExpression)?.Name )],
            [.. args.Select( arg => (arg as NamedArgumentExpression)?.Offset ?? -1 )] )
        : args;

    /// <summary>
    /// The parameter that each argument goes to, or null when they don't fit the names.
    /// </summary>
    public int[] FindPlaces( IReadOnlyList<string> parameters )
    {
        var places = new int[Count];

        for ( var i = 0; i < places.Length; i++ )
        {
            places[i] = names[i] == null ? i : IndexOf( parameters, names[i] );

            // After a name that isn't in its own place, only names can follow

            if ( places[i] < 0 || Array.IndexOf( places, places[i], 0, i ) >= 0 || names[i] == null && places.Take( i ).Where( ( place, at ) => place != at ).Any() )
                return null;
        }

        return places;

        static int IndexOf( IReadOnlyList<string> parameters, string name )
        {
            for ( var i = 0; i < parameters.Count; i++ )
            {
                if ( parameters[i] == name )
                    return i;
            }

            return -1;
        }
    }

    public OrderedArguments InOrder( int[] places ) => new( this, places );
}

/// <summary>
/// The same arguments in the order of the parameters, for the methods that have them in that order.
/// </summary>
internal sealed class OrderedArguments : IReadOnlyList<Expression>
{
    private readonly NamedArguments _written;
    private readonly Expression[] _values;

    public OrderedArguments( NamedArguments written, int[] places )
    {
        _written = written;
        Places = places;
        _values = new Expression[places.Max() + 1];

        for ( var i = 0; i < places.Length; i++ )
            _values[places[i]] = written[i];

        for ( var i = 0; i < _values.Length; i++ )
            _values[i] ??= new MissingArgumentExpression();
    }

    /// <summary>
    /// The parameter that each argument goes to, in the order of the script.
    /// </summary>
    public int[] Places { get; }

    public int Missing => _values.Count( value => value is MissingArgumentExpression );

    public bool Fits( IEnumerable<ParameterInfo> parameters ) =>
        _written.FindPlaces( [.. parameters.Select( parameter => parameter.Name )] ) is { } places && places.SequenceEqual( Places );

    public int Count => _values.Length;
    public Expression this[int index] => _values[index];
    public IEnumerator<Expression> GetEnumerator() => ((IEnumerable<Expression>) _values).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
