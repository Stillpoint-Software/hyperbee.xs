using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

// The conversions C# makes without a cast. Expression trees make none of them, so every operand,
// argument and assigned value is converted here first.

internal static class ImplicitConversion
{
    /// <summary>
    /// Converts a value to a type, if C# would do so without a cast.
    /// </summary>
    public static bool TryConvert( Expression value, Type type, out Expression result )
    {
        result = value;

        var from = value.Type;

        if ( from == type )
            return true;

        if ( from == typeof( void ) || type == typeof( void ) || type.IsByRef )
            return false;

        if ( value is TargetTypedExpression )
        {
            var isBound = TargetTypedExpression.TryBind( value, type, out var bound );
            result = isBound ? bound : value;
            return isBound;
        }

        // The type of such a lambda says nothing yet, and a Func<object> would take it as it is

        if ( value is LambdaExpression untyped && ScriptLambda.BodyOf( untyped ) is TargetTypedExpression )
            return TryConvertLambda( untyped, type, out result );

        var nullable = Nullable.GetUnderlyingType( type );

        if ( IsNull( value ) )
        {
            if ( type.IsValueType && nullable == null )
                return false;

            result = Default( type ); // unlike a null constant, it keeps its type when written as XS
            return true;
        }

        if ( nullable != null )
        {
            var fromNullable = Nullable.GetUnderlyingType( from );

            if ( fromNullable != null && TupleValue.ConvertTuple( value, type, TryConvertExactly ) is { } lifted )
            {
                result = lifted;
                return true;
            }

            if ( fromNullable != null )
            {
                if ( !TypeResolver.IsWideningConversion( fromNullable, nullable ) )
                    return NumberStep.IsOn ? TryConvertMissing( value, type, out result ) : !NumberStep.IsOff && TryConvertNative( value, type, out result );

                result = Convert( value, type );
                return true;
            }

            if ( !TryConvert( value, nullable, out var inner ) )
                return false;

            result = Convert( inner, type );
            return true;
        }

        // .NET calls a span an object, but it can't be one

        if ( from.IsByRefLike && !type.IsByRefLike )
            return false;

        if ( type.IsAssignableFrom( from ) )
        {
            result = from.IsValueType ? Convert( value, type ) : value;
            return true;
        }

        if ( TypeResolver.IsWideningConversion( from, type ) || IsConstantInRange( value, type ) )
        {
            result = ConvertNumber( value, type );
            return true;
        }

        if ( type.IsEnum && TryGetInteger( value, out var zero ) && zero == 0 )
        {
            result = Constant( Enum.ToObject( type, 0 ), type );
            return true;
        }

        if ( value is LambdaExpression lambda && TryConvertLambda( lambda, type, out result ) )
            return true;

        if ( TargetTypedExpression.TryBind( value, type, out var choice ) )
        {
            result = choice;
            return true;
        }

        if ( TupleValue.ConvertTuple( value, type, TryConvertExactly ) is { } tuple )
        {
            result = tuple;
            return true;
        }

        if ( type.IsByRefLike || from.IsByRefLike )
            return false;

        if ( FindImplicitOperator( from, type ) is not { } method )
        {
            // Without a call to choose for, nothing else can want the number

            if ( !NumberStep.IsOff && TryConvertNative( value, type, out result ) )
                return true;

            return NumberStep.IsOn && NumberStep.Find( from, type, isCast: false ) is { } number &&
                TryConvert( value, number, out var step ) && TryConvert( step, type, out result );
        }

        result = InOperator.TakesIn( method ) ? Call( method, value ) : Convert( value, type, method );
        return true;
    }

    // Price? p = d, for a decimal? that can be missing

    private static bool TryConvertMissing( Expression value, Type type, out Expression result )
    {
        var from = Nullable.GetUnderlyingType( value.Type )!;
        var to = Nullable.GetUnderlyingType( type )!;

        if ( FindImplicitOperator( from, to ) is { } method )
        {
            var converted = InOperator.TakesIn( method ) ? InOperator.Call( ExpressionType.Extension, method, value ) : Convert( value, type, method );
            result = converted.Type == type ? converted : Convert( converted, type );
            return true;
        }

        result = value;

        return TryConvertNative( value, type, out result ) || NumberStep.Find( from, to, isCast: false ) is { } number &&
            TryConvert( value, typeof( Nullable<> ).MakeGenericType( number ), out var step ) && TryConvert( step, type, out result );
    }

    // An int goes to a nint, and a nint to a long. .NET has only casts between them.

    internal static bool TryConvertNative( Expression value, Type type, out Expression result )
    {
        result = value;

        var from = Nullable.GetUnderlyingType( value.Type ) ?? value.Type;
        var to = Nullable.GetUnderlyingType( type ) ?? type;

        if ( from != value.Type && to == type )
            return false; // a value can't be missing there

        var number = to == typeof( IntPtr ) && Fits( from, typeof( int ) ) ? typeof( int )
            : to == typeof( UIntPtr ) && (Fits( from, typeof( uint ) ) || IsConstantInRange( value, typeof( uint ) )) ? typeof( uint )
            : from == typeof( IntPtr ) && Fits( typeof( long ), to ) ? typeof( long )
            : from == typeof( UIntPtr ) && Fits( typeof( ulong ), to ) ? typeof( ulong )
            : null;

        if ( number == null )
            return false;

        if ( from != number )
            value = IsNumber( from ) && value.Type == from ? ConvertNumber( value, number ) : Convert( value, value.Type == from ? number : typeof( Nullable<> ).MakeGenericType( number ) );

        result = value.Type == type ? value : Convert( value, type );
        return true;

        static bool Fits( Type one, Type other ) => one == other || TypeResolver.IsWideningConversion( one, other );
    }

    // A lambda is written without its delegate type: list.FindAll( ( int x ) => x > 1 ) needs a Predicate

    private static bool TryConvertLambda( LambdaExpression lambda, Type type, out Expression result )
    {
        result = lambda;

        if ( ExpressionTree.DelegateOf( type ) is not { ContainsGenericParameters: false } delegateType || delegateType.GetMethod( "Invoke" ) is not { } invoke )
            return false;

        if ( !invoke.GetParameters().Select( parameter => parameter.ParameterType ).SequenceEqual( lambda.Parameters.Select( parameter => parameter.IsByRef ? parameter.Type.MakeByRefType() : parameter.Type ) ) )
            return false;

        var body = ScriptLambda.BodyOf( lambda );

        if ( AlwaysThrows( body ) )
            body = GiveType( body, invoke.ReturnType );
        else if ( TargetTypedExpression.PrefersTarget( body ) && invoke.ReturnType != typeof( void ) && body.Type != invoke.ReturnType )
        {
            if ( !TargetTypedExpression.TryBind( body, invoke.ReturnType, out body ) )
                return false;
        }
        else if ( invoke.ReturnType == typeof( void ) ? body is TargetTypedExpression : !TryConvertExactly( body, invoke.ReturnType, out body ) )
            return false;

        var converted = ScriptLambda.Convert( lambda, delegateType, body );
        result = delegateType == type ? converted : ExpressionTree.Quote( converted );
        return true;
    }

    /// <summary>
    /// Converts a value that goes to a declared type. A constant calculation goes to a smaller type when
    /// its result fits: byte b = 1 + 2.
    /// </summary>
    public static bool TryConvertTo( Expression value, Type type, out Expression result )
    {
        if ( TryConvert( value, type, out result ) )
            return true;

        if ( TryConvertToSpan( value, type, out result ) )
            return true;

        // Only a calculation, because any other constant has been tried

        if ( value is not (BinaryExpression or UnaryExpression) || value.Type != typeof( int ) && value.Type != typeof( long ) || !IsNumber( Nullable.GetUnderlyingType( type ) ?? type ) )
            return false;

        return XsParser.ResultOfConstant( value ) is { } constant && TryConvert( Constant( constant ), type, out result );
    }

    /// <summary>
    /// Converts a value that goes to a declared type, or to an argument that nothing else takes. A number can first
    /// become the one that a conversion operator takes: Weight w = 1, when Weight converts from a long.
    /// </summary>
    public static bool TryConvertInSteps( Expression value, Type type, out Expression result )
    {
        var converted = NumberStep.Try( () => TryConvertTo( value, type, out var found ) ? found : null );
        result = converted ?? value;
        return converted != null;
    }

    /// <summary>
    /// An array goes to a span, and text to a span of characters. An argument does so only when nothing else takes it.
    /// </summary>
    internal static bool TryConvertToSpan( Expression value, Type type, out Expression result )
    {
        result = value;

        if ( SpanItems.TypeOf( type ) == null || value is TargetTypedExpression || value.Type == typeof( void ) || FindImplicitOperator( value.Type, type ) is not { } method )
            return false;

        result = Call( method, value );
        return true;
    }

    /// <summary>
    /// Converts a value to a type exactly, so that both sides of a choice have one type.
    /// </summary>
    public static bool TryConvertExactly( Expression value, Type type, out Expression result )
    {
        if ( !TryConvertTo( value, type, out result ) )
            return false;

        if ( result.Type != type )
            result = Convert( result, type );

        return true;
    }

    /// <summary>
    /// Converts a value that goes to a declared type. One that can't have the type stays as it is.
    /// </summary>
    public static Expression ConvertInStepsOrKeep( Expression value, Type type ) =>
        TryConvertInSteps( value, type, out var result ) ? result : ConvertOrKeep( value, type );

    public static Expression ConvertOrKeep( Expression value, Type type )
    {
        if ( TryConvertTo( value, type, out var result ) )
            return result;

        if ( value is TargetTypedExpression target )
            throw target.CannotBe( type );

        TargetTypedExpression.ThrowIfNoTarget( value );
        return value;
    }

    /// <summary>
    /// Gives two values the one type that either converts to, if there is one.
    /// </summary>
    public static bool TryUnify( ref Expression left, ref Expression right )
    {
        if ( left.Type == right.Type )
            return true;

        if ( IsNull( left ) )
            return Unify( ref right, ref left );

        if ( IsNull( right ) )
            return Unify( ref left, ref right );

        // A constant takes the type of the other side when it can: x ? 1 : someByte
        if ( TryMatch( right, left.Type, out var converted ) )
        {
            right = converted;
            return true;
        }

        if ( TryMatch( left, right.Type, out converted ) )
        {
            left = converted;
            return true;
        }

        return false;

        // A calculation keeps its own type here, because neither side has a declared one. Beside an unsigned
        // value it has none that fits both, so it counts as its result does: x ? someUint : 1 + 2

        static bool TryMatch( Expression value, Type type, out Expression result )
        {
            if ( !(IsLargeUnsigned( type ) ? TryConvertTo( value, type, out result ) : TryConvert( value, type, out result )) )
                return false;

            if ( result.Type != type )
                result = Convert( result, type );

            return true;
        }

        // Beside null, an int becomes an int?
        static bool Unify( ref Expression value, ref Expression none )
        {
            if ( value.Type == typeof( void ) )
                return false;

            if ( value.Type.IsValueType && Nullable.GetUnderlyingType( value.Type ) == null )
                value = Convert( value, typeof( Nullable<> ).MakeGenericType( value.Type ) );

            none = Default( value.Type );
            return true;
        }
    }

    private static bool IsLargeUnsigned( Type type ) =>
        (Nullable.GetUnderlyingType( type ) ?? type) is var number && (number == typeof( uint ) || number == typeof( ulong ));

    /// <summary>
    /// True for "throw x" where a value goes. It takes the type of the value that it stands in for.
    /// </summary>
    public static bool IsThrow( Expression value ) =>
        value is UnaryExpression { NodeType: ExpressionType.Throw, Operand: not null } && value.Type == typeof( void );

    // x => { Log( x ); throw new Exception(); } fits every delegate, because it returns nothing

    /// <summary>
    /// True for code that ends with a throw. It has no value of its own, and <see cref="GiveType"/> gives it a type.
    /// </summary>
    public static bool AlwaysThrows( Expression value ) => value switch
    {
        BlockExpression block when block.Type == typeof( void ) => AlwaysThrows( block.Expressions[^1] ),
        ConditionalExpression choice when choice.Type == typeof( void ) => AlwaysThrows( choice.IfTrue ) && AlwaysThrows( choice.IfFalse ),
        SwitchExpression choice when choice.Type == typeof( void ) => AlwaysThrows( choice.DefaultBody ) && choice.Cases.All( item => AlwaysThrows( item.Body ) ),
        TryExpression region when region.Type == typeof( void ) => AlwaysThrows( region.Body ) && region.Handlers.All( handler => AlwaysThrows( handler.Body ) ),
        _ => value is UnaryExpression { NodeType: ExpressionType.Throw } && value.Type == typeof( void )
    };

    /// <summary>
    /// Gives the parts of a statement that throw the type of the others, when those have one type.
    /// </summary>
    public static void GiveThrowsAType( Expression[] parts )
    {
        if ( Array.Find( parts, part => !AlwaysThrows( part ) ) is not { } value || value.Type == typeof( void ) )
            return;

        if ( !Array.TrueForAll( parts, part => part.Type == value.Type || AlwaysThrows( part ) ) )
            return;

        for ( var i = 0; i < parts.Length; i++ )
        {
            if ( AlwaysThrows( parts[i] ) )
                parts[i] = GiveType( parts[i], value.Type );
        }
    }

    /// <summary>
    /// Gives the parts of a statement that end with a return the type of the first one that has a value of its own.
    /// </summary>
    public static void GiveReturnsAType( Expression[] parts )
    {
        if ( Array.Find( parts, part => !AlwaysReturns( part ) && !AlwaysThrows( part ) ) is not { } value || value.Type == typeof( void ) )
            return;

        for ( var i = 0; i < parts.Length; i++ )
        {
            if ( parts[i].Type != value.Type && AlwaysReturns( parts[i] ) )
                parts[i] = GiveType( parts[i], value.Type );
        }
    }

    private static bool AlwaysReturns( Expression value ) => value.Type != typeof( void ) && value switch
    {
        BlockExpression block => AlwaysReturns( block.Expressions[^1] ),
        ConditionalExpression choice => AlwaysReturns( choice.IfTrue ) && AlwaysReturns( choice.IfFalse ),
        _ => value is GotoExpression { Kind: GotoExpressionKind.Return }
    };

    /// <summary>
    /// Gives a type to code that ends with a throw or a return.
    /// </summary>
    public static Expression GiveType( Expression thrown, Type type ) => thrown switch
    {
        BlockExpression block => Block( type, block.Variables, [.. block.Expressions.Take( block.Expressions.Count - 1 ), GiveType( block.Expressions[^1], type )] ),
        ConditionalExpression choice => Condition( choice.Test, GiveType( choice.IfTrue, type ), GiveType( choice.IfFalse, type ), type ),
        SwitchExpression choice => Switch( type, choice.SwitchValue, GiveType( choice.DefaultBody, type ), choice.Comparison,
            choice.Cases.Select( item => SwitchCase( GiveType( item.Body, type ), item.TestValues ) ) ),
        TryExpression region => MakeTry( type, GiveType( region.Body, type ), region.Finally, region.Fault,
            region.Handlers.Select( handler => handler.Update( handler.Variable, handler.Filter, GiveType( handler.Body, type ) ) ) ),
        GotoExpression jump => Return( jump.Target, jump.Value, type ),
        _ => Throw( ((UnaryExpression) thrown).Operand, type )
    };

    /// <summary>
    /// Gives values one type that all of them convert to. A throw takes the type of the others.
    /// Returns null when there is none.
    /// </summary>
    public static Type FindCommonType( IReadOnlyList<Expression> values )
    {
        Expression common = null;
        var hasType = false; // null has the type object here, and says nothing about the others

        foreach ( var value in values )
        {
            var next = value;

            if ( IsThrow( value ) || value is UntypedDefaultExpression )
                continue;

            if ( value is TargetTypedExpression || value.Type == typeof( void ) || common != null && !TryUnify( ref common, ref next ) )
                return null;

            common ??= next;
            hasType |= !IsNull( value );
        }

        return hasType ? common.Type : null;
    }

    /// <summary>
    /// Gives each value a type, or returns null when one of them can't have it.
    /// </summary>
    public static Expression[] ConvertAll( IReadOnlyList<Expression> values, Type type )
    {
        var result = new Expression[values.Count];

        for ( var i = 0; i < result.Length; i++ )
        {
            if ( IsThrow( values[i] ) )
                result[i] = GiveType( values[i], type );
            else if ( !TryConvertExactly( values[i], type, out result[i] ) )
                return null;
        }

        return result;
    }

    public static bool IsNull( Expression value ) =>
        value is ConstantExpression { Value: null } && value.Type == typeof( object );

    /// <summary>
    /// Converts between number types. A constant stays a constant.
    /// </summary>
    public static Expression ConvertNumber( Expression value, Type type )
    {
        if ( value.Type == type )
            return value;

        if ( value is ConstantExpression { Value: char character } )
            value = Constant( (int) character );
        else if ( TryGetInteger( value, out var integer ) && value.Type != typeof( ulong ) )
            value = Constant( (long) integer );

        return value is ConstantExpression { Value: not null } constant && IsNumber( type ) && type != typeof( char )
            ? Constant( System.Convert.ChangeType( constant.Value, type, CultureInfo.InvariantCulture ), type )
            : Convert( value, type );
    }

    public static bool IsNumber( Type type )
    {
        return !type.IsEnum && Type.GetTypeCode( type ) is >= TypeCode.Char and <= TypeCode.Decimal;
    }

    // C# converts an int constant to a narrower type when its value fits
    private static bool IsConstantInRange( Expression value, Type type )
    {
        value = XsParser.ValueOfConstant( value );

        if ( type.IsEnum || !TryGetInteger( value, out var number ) || value.Type != typeof( int ) && value.Type != typeof( long ) )
            return false;

        return Type.GetTypeCode( type ) switch
        {
            TypeCode.UInt64 => number >= 0,
            _ when value.Type == typeof( long ) => false,
            TypeCode.Byte => number is >= byte.MinValue and <= byte.MaxValue,
            TypeCode.SByte => number is >= sbyte.MinValue and <= sbyte.MaxValue,
            TypeCode.Int16 => number is >= short.MinValue and <= short.MaxValue,
            TypeCode.UInt16 => number is >= ushort.MinValue and <= ushort.MaxValue,
            TypeCode.UInt32 => number >= 0,
            _ => false
        };
    }

    /// <summary>
    /// Reads an integer constant, or the negative of one.
    /// </summary>
    public static bool TryGetInteger( Expression value, out decimal number )
    {
        number = 0;

        if ( value is UnaryExpression { NodeType: ExpressionType.Negate, Method: null } negate && TryGetInteger( negate.Operand, out number ) )
        {
            number = -number;
            return true;
        }

        if ( value is not ConstantExpression { Value: { } constant } || constant is Enum )
            return false;

        if ( Type.GetTypeCode( constant.GetType() ) is not (>= TypeCode.SByte and <= TypeCode.UInt64) )
            return false;

        number = System.Convert.ToDecimal( constant, CultureInfo.InvariantCulture );
        return true;
    }

    private static MethodInfo FindImplicitOperator( Type from, Type to )
    {
        return Find( to ) ?? Find( from );

        MethodInfo Find( Type declaring )
        {
            return declaring
                .GetMethods( BindingFlags.Public | BindingFlags.Static )
                .FirstOrDefault( method => method.Name == "op_Implicit" && method.ReturnType == to &&
                    method.GetParameters() is [{ } parameter] && InOperator.TypeOf( parameter ) is var taken && taken.IsAssignableFrom( from ) &&
                    (taken == from || !from.IsValueType) );
        }
    }
}
