using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

// Operators and conversions that take their values with "in", as in operator +( in Money a, in Money b ).
// An expression tree has no operator for them, so a script calls the method.

internal static class InOperator
{
    /// <summary>
    /// The type of the value that a parameter takes, with or without "in".
    /// </summary>
    public static Type TypeOf( ParameterInfo parameter ) =>
        parameter is { IsIn: true, ParameterType: { IsByRef: true } type } ? type.GetElementType() : parameter.ParameterType;

    public static bool TakesIn( MethodInfo method ) => method != null && Array.Exists( method.GetParameters(), parameter => parameter.ParameterType.IsByRef );

    /// <summary>
    /// Whether the tree has no operator for these values. Where .NET can't compile code, it also has none that gives
    /// a nullable value of a type that it doesn't know itself, such as Int128.
    /// </summary>
    public static bool NeedsCall( MethodInfo method, params Expression[] values ) => TakesIn( method ) ||
        !RuntimeFeature.IsDynamicCodeSupported && method is { ReturnType: { IsValueType: true, IsPrimitive: false } result } && result != typeof( decimal ) &&
        Array.Exists( values, value => Nullable.GetUnderlyingType( value.Type ) != null );

    /// <summary>
    /// The operator of a type for one value, such as "-", when the tree has none for it.
    /// </summary>
    public static Expression Unary( string name, Expression value )
    {
        var type = Nullable.GetUnderlyingType( value.Type ) ?? value.Type;

        if ( !HasOperators( type ) )
            return null;

        var found = CheckedMath.IsOn ? Search( $"op_Checked{name[3..]}" ) ?? Search( name ) : Search( name );
        return found != null ? Call( ExpressionType.Extension, found, value ) : null;

        MethodInfo Search( string name ) => Find( type, name, method => NeedsCall( method, value ) && TypeOf( method.GetParameters()[0] ) == type );
    }

    /// <summary>
    /// The conversion that a cast needs, when it takes the value with "in".
    /// </summary>
    public static Expression Conversion( Expression value, Type type )
    {
        var from = Nullable.GetUnderlyingType( value.Type ) ?? value.Type;
        var to = Nullable.GetUnderlyingType( type ) ?? type;

        if ( from == to || !HasOperators( from ) && !HasOperators( to ) )
            return null;

        var method = Search( from ) ?? Search( to );

        if ( method == null )
            return null;

        var result = Call( ExpressionType.Extension, method, value );
        return result.Type == type ? result : Convert( result, type );

        MethodInfo Search( Type owner ) => HasOperators( owner )
            ? Find( owner, "op_Explicit", Fits ) ?? Find( owner, "op_Implicit", Fits )
            : null;

        bool Fits( MethodInfo method ) => TakesIn( method ) && method.ReturnType == to && TypeOf( method.GetParameters()[0] ).IsAssignableFrom( from );
    }

    // The types that the tree knows need no search

    private static bool HasOperators( Type type ) => !type.IsPrimitive && !type.IsEnum && !type.IsInterface && type != typeof( string ) && type != typeof( object );

    private static MethodInfo Find( Type type, string name, Func<MethodInfo, bool> fits ) =>
        type.GetMethods( BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy )
            .FirstOrDefault( method => method.Name == name && method.GetParameters().Length == 1 && fits( method ) );

    /// <summary>
    /// Calls an operator. Beside a nullable value it gives nothing when one is missing, and a comparison gives a bool.
    /// </summary>
    public static Expression Call( ExpressionType type, MethodInfo method, params Expression[] values )
    {
        var parameters = method.GetParameters();

        if ( !values.Where( ( value, i ) => IsMissing( value, TypeOf( parameters[i] ) ) ).Any() )
            return Expression.Call( method, values );

        var held = values.Select( value => TupleNames.Variable( value ) ).ToArray();
        var hasAll = held.Where( ( value, i ) => IsMissing( value, TypeOf( parameters[i] ) ) )
            .Select( value => (Expression) Property( value, "HasValue" ) )
            .Aggregate( AndAlso );

        var call = Expression.Call( method, held.Select( ( value, i ) => IsMissing( value, TypeOf( parameters[i] ) ) ? (Expression) Property( value, "Value" ) : value ) );

        return Block( held, [.. held.Zip( values, Assign ), Choose()] );

        Expression Choose()
        {
            switch ( type )
            {
                case ExpressionType.Equal or ExpressionType.NotEqual:
                    var hasNone = held.Select( HasNoValue ).Aggregate( AndAlso );
                    return Condition( hasAll, call, type == ExpressionType.Equal ? hasNone : Not( hasNone ) );

                case ExpressionType.LessThan or ExpressionType.LessThanOrEqual or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual:
                    return AndAlso( hasAll, call );
            }

            var result = method.ReturnType.IsValueType && Nullable.GetUnderlyingType( method.ReturnType ) == null
                ? typeof( Nullable<> ).MakeGenericType( method.ReturnType )
                : method.ReturnType;

            return Condition( hasAll, call.Type == result ? call : Convert( call, result ), Default( result ) );
        }

        static bool IsMissing( Expression value, Type type ) => Nullable.GetUnderlyingType( value.Type ) != null && Nullable.GetUnderlyingType( type ) == null;

        static Expression HasNoValue( Expression value ) =>
            Nullable.GetUnderlyingType( value.Type ) != null ? Not( Property( value, "HasValue" ) ) : Constant( false );
    }
}
