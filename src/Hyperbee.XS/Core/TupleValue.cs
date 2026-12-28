using System.Linq.Expressions;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

// ( 1, "a" ) is a ValueTuple. .NET keeps the values after the seventh in another one, which is the field
// "Rest" of the first. A script sees one list of values, so everything here counts them that way.

internal static class TupleValue
{
    private const int RestIndex = 7;

    private static readonly Type[] Definitions =
    [
        typeof( ValueTuple<> ), typeof( ValueTuple<,> ), typeof( ValueTuple<,,> ), typeof( ValueTuple<,,,> ), typeof( ValueTuple<,,,,> ), typeof( ValueTuple<,,,,,> ), typeof( ValueTuple<,,,,,,> ), typeof( ValueTuple<,,,,,,,> )
    ];

    public static bool IsTuple( Type type ) => CountOf( type ) > 1;

    // One value is only a tuple inside a longer one: ValueTuple<int> holds the eighth of eight

    public static int CountOf( Type type )
    {
        var count = type.IsValueType && type.IsGenericType ? Array.IndexOf( Definitions, type.GetGenericTypeDefinition() ) + 1 : 0;

        return count <= RestIndex ? count
            : CountOf( type.GetGenericArguments()[RestIndex] ) is > 0 and var rest ? RestIndex + rest
            : 0;
    }

    /// <summary>
    /// The types of the values, for a tuple, and the type arguments of any other type.
    /// </summary>
    public static Type[] TypesOf( Type type )
    {
        var types = type.GetGenericArguments();
        return IsLong( type ) ? [.. types[..RestIndex], .. TypesOf( types[RestIndex] )] : types;
    }

    /// <summary>
    /// Whether some of the values are in "Rest".
    /// </summary>
    public static bool IsLong( Type type ) =>
        type.IsGenericType && type.GetGenericArguments().Length > RestIndex && (IsTuple( type ) || IsReferenceTuple( type ));

    /// <summary>
    /// Something for each value, from something for each type argument.
    /// </summary>
    public static T[] Flatten<T>( Type type, T[] arguments, Func<T, T[]> rest ) =>
        !IsLong( type ) ? arguments : [.. arguments[..RestIndex], .. rest( arguments[RestIndex] ) ?? new T[TypesOf( type ).Length - RestIndex]];

    /// <summary>
    /// The same the other way around.
    /// </summary>
    public static T[] Nest<T>( Type type, T[] values, Func<T[], T> rest ) =>
        !IsLong( type ) ? values : [.. values[..RestIndex], rest( values[RestIndex..] )];

    public static Type MakeType( IReadOnlyList<Type> types )
    {
        if ( types.FirstOrDefault( type => type.IsByRefLike || type == typeof( void ) ) is { } wrong )
            throw new SyntaxException( $"A tuple can't hold a '{wrong}'." );

        // From the end, because each part is a type argument of the one before it

        var start = (types.Count - 1) / RestIndex * RestIndex;
        var result = Definitions[types.Count - start - 1].MakeGenericType( [.. types.Skip( start )] );

        while ( (start -= RestIndex) >= 0 )
            result = Definitions[RestIndex].MakeGenericType( [.. types.Skip( start ).Take( RestIndex ), result] );

        return result;
    }

    /// <summary>
    /// The values between the parentheses of a tuple that a script writes. Each one can take its type
    /// from where the tuple is used, as in ( long, string ) t = ( 1, null ).
    /// </summary>
    public static Expression Literal( IReadOnlyList<Expression> values )
    {
        return values.Any( value => TargetTypedExpression.Find( value ) != null )
            ? new UntypedTupleExpression( values )
            : TargetTypedExpression.WithChoice( Create( values ), type => ConvertValues( values, type, ImplicitConversion.TryConvertExactly ) );
    }

    /// <summary>
    /// The same, with names. Only some of the values need to have one.
    /// </summary>
    public static Expression Literal( IReadOnlyList<Expression> values, string[] names, TupleLiteral written )
    {
        var tuple = Literal( values );

        TupleNames.AddLiteral( tuple, written );

        if ( tuple is UntypedTupleExpression untyped )
        {
            untyped.Names = names;
            return tuple;
        }

        return TupleNames.Set( tuple, TupleShape.Create( names, [.. values.Select( TupleNames.Of )] ) );
    }

    public static Expression Create( IReadOnlyList<Expression> values )
    {
        return Build( MakeType( [.. values.Select( value => value.Type )] ), values );

        static Expression Build( Type type, IEnumerable<Expression> values )
        {
            var types = type.GetGenericArguments();

            Expression[] arguments = types.Length > RestIndex
                ? [.. values.Take( RestIndex ), Build( types[RestIndex], values.Skip( RestIndex ) )]
                : [.. values];

            return New( type.GetConstructor( types )!, arguments );
        }
    }

    /// <summary>
    /// The values that a tuple is made of here, or null when it comes from somewhere else.
    /// </summary>
    public static IReadOnlyList<Expression> ValuesOf( Expression tuple ) => tuple switch
    {
        UntypedTupleExpression untyped => untyped.Values,
        NewExpression { Arguments.Count: > 0 } created when IsTuple( created.Type ) => ArgumentsOf( created ),
        _ => null
    };

    private static IReadOnlyList<Expression> ArgumentsOf( NewExpression created )
    {
        if ( created.Arguments.Count <= RestIndex )
            return created.Arguments;

        return created.Arguments[RestIndex] is NewExpression { Arguments.Count: > 0 } rest
            ? [.. created.Arguments.Take( RestIndex ), .. ArgumentsOf( rest )]
            : null;
    }

    public static Expression[] Fields( Expression tuple ) => [.. TypesOf( tuple.Type ).Select( ( _, i ) => Field( tuple, i ) )];

    private static MemberExpression Field( Expression tuple, int index )
    {
        for ( ; index >= RestIndex; index -= RestIndex )
            tuple = PropertyOrField( tuple, "Rest" );

        return PropertyOrField( tuple, $"Item{index + 1}" );
    }

    /// <summary>
    /// The field for a name such as Item9, or null when the tuple has none.
    /// </summary>
    public static MemberExpression FindField( Expression tuple, string name ) =>
        name.StartsWith( "Item" ) && int.TryParse( name[4..], out var place ) && name == $"Item{place}" && place > 0 && place <= CountOf( tuple.Type )
            ? Field( tuple, place - 1 )
            : null;

    /// <summary>
    /// The tuple that a field belongs to, and the place of the value in it. "t.Rest.Item2" is the ninth of t.
    /// </summary>
    public static (Expression Tuple, int Place) FindPlace( MemberExpression field )
    {
        var tuple = field.Expression;

        if ( tuple == null || CountOf( tuple.Type ) == 0 || !field.Member.Name.StartsWith( "Item" ) )
            return default;

        var place = int.Parse( field.Member.Name[4..] );

        for ( ; tuple is MemberExpression { Member.Name: "Rest", Expression: { } outer } && IsTuple( outer.Type ); tuple = outer )
            place += RestIndex;

        return IsTuple( tuple.Type ) ? (tuple, place) : default;
    }

    /// <summary>
    /// Whether this is a System.Tuple, which has its values in properties.
    /// </summary>
    public static bool IsReferenceTuple( Type type )
    {
        return Count( type ) > 1;

        static int Count( Type type )
        {
            if ( !type.IsClass || !type.IsGenericType || type.Namespace != nameof( System ) || !type.Name.StartsWith( "Tuple`" ) )
                return 0;

            var types = type.GetGenericArguments();

            return types.Length <= RestIndex ? types.Length
                : Count( types[RestIndex] ) is > 0 and var rest ? RestIndex + rest
                : 0;
        }
    }

    public delegate bool Conversion( Expression value, Type type, out Expression result );

    public static Expression ConvertValues( IReadOnlyList<Expression> values, Type type, Conversion convert )
    {
        if ( !IsTuple( type ) || TypesOf( type ) is not { } types || types.Length != values.Count )
            return null;

        var converted = new Expression[types.Length];

        for ( var i = 0; i < types.Length; i++ )
        {
            if ( !convert( values[i], types[i], out converted[i] ) )
                return null;
        }

        return Create( converted );
    }

    private static Expression WithNamesOf( Expression value, Expression tuple ) =>
        tuple == null ? null : TupleNames.Set( tuple, TupleNames.Of( value ) );

    /// <summary>
    /// Converts a tuple by converting each value, or returns null when one of them can't be.
    /// </summary>
    public static Expression ConvertTuple( Expression value, Type type, Conversion convert )
    {
        var from = Nullable.GetUnderlyingType( value.Type );
        var to = Nullable.GetUnderlyingType( type );

        if ( !IsTuple( from ?? value.Type ) || !IsTuple( to ?? type ) )
            return null;

        if ( from == null && ValuesOf( value ) is { } values )
            return Lift( WithNamesOf( value, ConvertValues( values, to ?? type, convert ) ) );

        // The tuple is worked out once, however many values it has

        var held = value as ParameterExpression ?? TupleNames.Variable( value );
        var source = from == null ? (Expression) held : Property( held, "Value" );
        var converted = Lift( WithNamesOf( source, ConvertValues( Fields( source ), to ?? type, convert ) ) );

        if ( converted != null && from != null && to != null )
            converted = Condition( Property( held, "HasValue" ), converted, Default( type ) );

        return converted == null || held == value
            ? converted
            : Block( type, [held], Assign( held, value ), converted );

        Expression Lift( Expression tuple ) => tuple == null || to == null ? tuple : Convert( tuple, type );
    }
}

/// <summary>
/// A tuple with a value that has no type of its own: ( x => x + 1, 2 ).
/// </summary>
internal sealed class UntypedTupleExpression( IReadOnlyList<Expression> values ) : TargetTypedExpression
{
    public IReadOnlyList<Expression> Values => values;
    public string[] Names { get; set; }

    public override Exception NoTarget() => values.Select( Find ).First( value => value != null ).NoTarget();

    public override Expression Bind( Type type )
    {
        return TupleValue.ConvertValues( values, type, ImplicitConversion.TryConvertExactly ) is NewExpression tuple
            ? TupleNames.Set( tuple, Names == null ? null : TupleShape.Create( Names, [.. TupleValue.ValuesOf( tuple ).Select( TupleNames.Of )] ) )
            : null;
    }
}
