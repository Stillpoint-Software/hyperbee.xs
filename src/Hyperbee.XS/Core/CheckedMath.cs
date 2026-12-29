using System.Linq.Expressions;
using System.Reflection;

namespace Hyperbee.XS.Core;

/// <summary>
/// The arithmetic of "checked", where a result that doesn't fit its type is an error.
/// </summary>
internal static class CheckedMath
{
    // Operators are built by methods that don't know where in the script they are, so the thread that parses
    // remembers it.

    [ThreadStatic]
    private static bool _isOn;

    public static bool IsOn => _isOn;

    /// <summary>
    /// Says what counts from here on, until the result is disposed.
    /// </summary>
    public static Part Set( bool isOn )
    {
        var part = new Part( _isOn );
        _isOn = isOn;
        return part;
    }

    public readonly struct Part( bool previous ) : IDisposable
    {
        public void Dispose() => _isOn = previous;
    }

    public static Expression MakeBinary( ExpressionType type, Expression left, Expression right )
    {
        return Expression.MakeBinary( !_isOn || !IsWhole( left.Type ) ? type : type switch
        {
            ExpressionType.Add => ExpressionType.AddChecked,
            ExpressionType.Subtract => ExpressionType.SubtractChecked,
            ExpressionType.Multiply => ExpressionType.MultiplyChecked,
            _ => type
        }, left, right );
    }

    public static Expression Negate( Expression value ) =>
        !_isOn ? Expression.Negate( value )
        : Find( value.Type, "op_CheckedUnaryNegation", value.Type ) is { } method ? Expression.Negate( value, method )
        : IsWhole( value.Type ) ? Expression.NegateChecked( value )
        : Expression.Negate( value );

    public static Expression Convert( Expression value, Type type ) =>
        !_isOn ? Expression.Convert( value, type )
        : FindConversion( value.Type, type ) is { } method ? Expression.Convert( value, type, method )
        : CanOverflow( value.Type, type ) ? Expression.ConvertChecked( value, type )
        : Expression.Convert( value, type );

    /// <summary>
    /// An operator that a type defines for "checked", such as op_CheckedIncrement.
    /// </summary>
    public static MethodInfo Find( Type type, string name, params Type[] types )
    {
        type = Underlying( type );

        return type.IsPrimitive || type.IsEnum || type.IsInterface ? null : type
            .GetMethods( BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy )
            .FirstOrDefault( method => method.Name == name && !InOperator.TakesIn( method ) &&
                method.GetParameters().Select( parameter => parameter.ParameterType ).SequenceEqual( types.Select( Underlying ) ) );
    }

    private static MethodInfo FindConversion( Type from, Type to )
    {
        return Search( from ) ?? Search( to );

        MethodInfo Search( Type owner )
        {
            owner = Underlying( owner );

            return owner.IsPrimitive || owner.IsEnum || owner.IsInterface || Underlying( from ) == Underlying( to ) ? null : owner
                .GetMethods( BindingFlags.Public | BindingFlags.Static )
                .FirstOrDefault( method => method.Name == "op_CheckedExplicit" && method.ReturnType == Underlying( to ) &&
                    method.GetParameters() is [var parameter] && parameter.ParameterType == Underlying( from ) );
        }
    }

    /// <summary>
    /// Whether an expression gives another result in "checked" than outside it: true when it is a checked one,
    /// false when it is not, and null when it makes no difference.
    /// </summary>
    public static bool? StateOf( Expression node )
    {
        switch ( node )
        {
            case BinaryExpression { Method: { } method }:
                return StateOf( method );

            case UnaryExpression { Method: { } method }:
                return StateOf( method );

            case BinaryExpression
            {
                NodeType: ExpressionType.AddChecked or ExpressionType.SubtractChecked or ExpressionType.MultiplyChecked or
                    ExpressionType.AddAssignChecked or ExpressionType.SubtractAssignChecked or ExpressionType.MultiplyAssignChecked
            }:
            case UnaryExpression { NodeType: ExpressionType.NegateChecked }:
                return IsWhole( node.Type ) ? true : null;

            case BinaryExpression
            {
                NodeType: ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or
                    ExpressionType.AddAssign or ExpressionType.SubtractAssign or ExpressionType.MultiplyAssign
            }:
            case UnaryExpression
            {
                NodeType: ExpressionType.Negate or ExpressionType.PreIncrementAssign or ExpressionType.PreDecrementAssign or
                    ExpressionType.PostIncrementAssign or ExpressionType.PostDecrementAssign
            }:
                return IsWhole( node.Type ) ? false : null;

            case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert:
                return CanOverflow( convert.Operand.Type, node.Type ) ? node.NodeType == ExpressionType.ConvertChecked : null;

            default:
                return null;
        }

        static bool? StateOf( MethodInfo method ) =>
            method.Name.StartsWith( "op_Checked", StringComparison.Ordinal ) ? true
            : method.Name.StartsWith( "op_", StringComparison.Ordinal ) && method.DeclaringType!.GetMethods( BindingFlags.Public | BindingFlags.Static )
                .Any( other => other.Name == $"op_Checked{method.Name[3..]}" && other.ReturnType == method.ReturnType &&
                    other.GetParameters().Select( parameter => parameter.ParameterType ).SequenceEqual( method.GetParameters().Select( parameter => parameter.ParameterType ) ) ) ? false
            : null;
    }

    public static bool IsWhole( Type type ) =>
        Underlying( type ) is { IsEnum: false } underlying && Type.GetTypeCode( underlying ) is >= TypeCode.Char and <= TypeCode.UInt64;

    private static bool CanOverflow( Type from, Type to )
    {
        from = Number( from );
        to = Number( to );

        return from != to && IsWhole( to ) && (IsWhole( from ) || from == typeof( float ) || from == typeof( double )) && !TypeResolver.IsWideningConversion( from, to );

        static Type Number( Type type ) => Underlying( type ) is { IsEnum: true } type1 ? Enum.GetUnderlyingType( type1 ) : Underlying( type );
    }

    private static Type Underlying( Type type ) => Nullable.GetUnderlyingType( type ) ?? type;
}
