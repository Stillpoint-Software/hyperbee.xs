using System.Linq.Expressions;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

// ( 1, "a" ) is a ValueTuple. One with more than seven values nests the rest in another, which .NET
// shows in every member, so a script can't write one.

internal static class TupleValue
{
    public const int MaxCount = 7;

    private static readonly Type[] Definitions =
    [
        typeof( ValueTuple<,> ), typeof( ValueTuple<,,> ), typeof( ValueTuple<,,,> ), typeof( ValueTuple<,,,,> ), typeof( ValueTuple<,,,,,> ), typeof( ValueTuple<,,,,,,> )
    ];

    public static bool IsTuple( Type type ) =>
        type.IsValueType && type.IsGenericType && Array.IndexOf( Definitions, type.GetGenericTypeDefinition() ) >= 0;

    public static Type MakeType( IReadOnlyList<Type> types )
    {
        if ( types.Count > MaxCount )
            throw new SyntaxException( $"A tuple can have at most {MaxCount} values, but this has {types.Count}." );

        if ( types.FirstOrDefault( type => type.IsByRefLike || type == typeof( void ) ) is { } wrong )
            throw new SyntaxException( $"A tuple can't hold a '{wrong}'." );

        return Definitions[types.Count - 2].MakeGenericType( [.. types] );
    }

    /// <summary>
    /// The values between the parentheses of a tuple that a script writes. Each one can take its type
    /// from where the tuple is used, as in ( long, string ) t = ( 1, null ).
    /// </summary>
    public static Expression Literal( IReadOnlyList<Expression> values )
    {
        if ( values.Count > MaxCount )
            MakeType( [.. values.Select( value => value.Type )] ); // says what is wrong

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
        Type[] types = [.. values.Select( value => value.Type )];
        return New( MakeType( types ).GetConstructor( types )!, values );
    }

    /// <summary>
    /// The values that a tuple is made of here, or null when it comes from somewhere else.
    /// </summary>
    public static IReadOnlyList<Expression> ValuesOf( Expression tuple ) => tuple switch
    {
        UntypedTupleExpression untyped => untyped.Values,
        NewExpression { Arguments.Count: > 0 } created when IsTuple( created.Type ) => created.Arguments,
        _ => null
    };

    public static Expression[] Fields( Expression tuple ) =>
        [.. tuple.Type.GetGenericArguments().Select( ( _, i ) => PropertyOrField( tuple, $"Item{i + 1}" ) )];

    /// <summary>
    /// Whether this is a System.Tuple, which has its values in properties.
    /// </summary>
    public static bool IsReferenceTuple( Type type ) =>
        type.IsClass && type.IsGenericType && type.Namespace == nameof( System ) && type.Name.StartsWith( "Tuple`" ) && type.GetGenericArguments().Length is > 1 and <= MaxCount;

    public delegate bool Conversion( Expression value, Type type, out Expression result );

    public static Expression ConvertValues( IReadOnlyList<Expression> values, Type type, Conversion convert )
    {
        if ( !IsTuple( type ) || type.GetGenericArguments() is not { } types || types.Length != values.Count )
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
            ? TupleNames.Set( tuple, Names == null ? null : TupleShape.Create( Names, [.. tuple.Arguments.Select( TupleNames.Of )] ) )
            : null;
    }
}
