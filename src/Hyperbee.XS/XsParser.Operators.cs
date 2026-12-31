using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.ImplicitConversion;

namespace Hyperbee.XS;

// An expression tree operator takes two operands of one type. These give the operands of a script
// the type that C# would, and then build the operator.

public partial class XsParser
{
    private static Func<Expression, Expression, Expression> Operator( ExpressionType type ) =>
        ( left, right ) => OperateIfPossible( type, left, right );

    private static Expression OperateIfPossible( ExpressionType type, Expression left, Expression right )
    {
        var result = Operate( type, left, right );

        if ( IsConstant( left ) && IsConstant( right ) && (type is ExpressionType.Divide or ExpressionType.Modulo || Underlying( result.Type ) == typeof( decimal ) || CheckedMath.IsOn) )
            ThrowIfFails( result );

        return result;
    }

    // Tries what has only constants in it

    private static void ThrowIfFails( Expression constant )
    {
        try
        {
            Evaluate( Convert( constant, typeof( object ) ) );
        }
        catch ( DivideByZeroException )
        {
            throw new SyntaxException( "This always divides by zero." );
        }
        catch ( ArithmeticException exception ) when ( constant.NodeType == ExpressionType.Power )
        {
            throw new SyntaxException( exception.Message );
        }
        catch ( OverflowException )
        {
            throw new SyntaxException( $"The result is always too large for a '{Underlying( constant.Type )}'." );
        }
    }

    private static Expression Operate( ExpressionType type, Expression left, Expression right )
    {
        if ( type is ExpressionType.Equal or ExpressionType.NotEqual )
        {
            if ( left is UntypedDefaultExpression && right is not TargetTypedExpression )
                left = Default( right.Type );
            else if ( right is UntypedDefaultExpression && left is not TargetTypedExpression )
                right = Default( left.Type );

            // default == default, and [] == []

            if ( left is TargetTypedExpression untyped && right is TargetTypedExpression )
                throw untyped.NoTarget();
        }

        if ( type is ExpressionType.Equal or ExpressionType.NotEqual && (IsTupleOperand( left ) || IsTupleOperand( right )) )
            return CompareTuples( type, left, right );

        if ( IsNull( left ) )
            left = TypedNull( type, right, left );
        else if ( IsNull( right ) )
            right = type is ExpressionType.LeftShift or ExpressionType.RightShift ? Default( typeof( int? ) ) : TypedNull( type, left, right );

        var leftType = Underlying( left.Type );
        var rightType = Underlying( right.Type );

        if ( leftType.IsEnum || rightType.IsEnum )
            return OperateOnEnum( type, left, right );

        if ( IsNative( leftType ) && (IsNative( rightType ) || IsNumber( rightType )) || IsNative( rightType ) && IsNumber( leftType ) )
            return OperateOnNative( type, left, right );

        if ( type is ExpressionType.LeftShift or ExpressionType.RightShift )
        {
            var isLifted = IsNullable( left.Type ) || IsNullable( right.Type );

            left = Widen( left );

            if ( !IsNumber( leftType ) && FindOperator( type, left, right ) is { } shift && InOperator.NeedsCall( shift, left, right ) )
                return OperateWith( shift, left, right );

            return MakeBinary( type,
                isLifted && leftType.IsValueType ? ConvertOrKeep( left, typeof( Nullable<> ).MakeGenericType( Underlying( left.Type ) ) ) : left,
                ConvertOrKeep( right, isLifted ? typeof( int? ) : typeof( int ) ) );
        }

        if ( IsNumber( leftType ) && IsNumber( rightType ) )
        {
            if ( PromotedType( type, left, right ) is { } promoted )
            {
                if ( IsNullable( left.Type ) || IsNullable( right.Type ) )
                    promoted = typeof( Nullable<> ).MakeGenericType( promoted );

                left = Promote( left, promoted );
                right = Promote( right, promoted );
            }

            return CheckedMath.MakeBinary( type, left, right );
        }

        if ( FindOperator( type, left, right ) is { } method && (left.Type != right.Type || InOperator.NeedsCall( method, left, right ) || CheckedMath.IsOn) )
            return OperateWith( method, left, right );

        if ( TryCompareToNone( type, left, right, out var hasNone ) )
            return hasNone;

        var (first, second) = (left, right);

        // int? and null, or bool? and bool
        if ( left.Type != right.Type && (left.Type.IsValueType || right.Type.IsValueType) && !IsPlainObject( left ) && !IsPlainObject( right ) )
        {
            if ( TryConvert( right, left.Type, out var converted ) )
                right = converted;
            else if ( TryConvert( left, right.Type, out converted ) )
                left = converted;
        }

        try
        {
            return MakeBinary( type, left, right );
        }
        catch ( InvalidOperationException ) when ( FindOperatorInSteps( type, first, second ) != null )
        {
            return OperateWith( FindOperatorInSteps( type, first, second ), first, second );
        }
        catch ( InvalidOperationException ) when ( FindNumberBeside( first, second ) is { } number )
        {
            return IsNumber( Underlying( first.Type ) )
                ? Operate( type, first, ConvertInStepsOrKeep( second, SameNullable( number, second.Type ) ) )
                : Operate( type, ConvertInStepsOrKeep( first, SameNullable( number, first.Type ) ), second );
        }
        catch ( InvalidOperationException ) when ( CanCompareWithEquals( type, first, second ) && Underlying( left.Type ) == Underlying( right.Type ) )
        {
            return CompareWithEquals( type, left, right );
        }

        Expression OperateWith( MethodInfo method, Expression left, Expression right )
        {
            var parameters = method.GetParameters();
            var isLifted = IsNullable( left.Type ) || IsNullable( right.Type );

            if ( InOperator.NeedsCall( method, left, right ) )
            {
                return InOperator.Call( type, method,
                    Pass( left, InOperator.TypeOf( parameters[0] ), isLifted ),
                    Pass( right, InOperator.TypeOf( parameters[1] ), isLifted ) );
            }

            return MakeBinary( type,
                Pass( left, parameters[0].ParameterType, isLifted ),
                Pass( right, parameters[1].ParameterType, isLifted ),
                liftToNull: false,
                method );
        }

        // Beside a nullable, both sides are nullable: DateTime? + TimeSpan
        static Expression Pass( Expression value, Type type, bool isLifted )
        {
            if ( !isLifted )
                return ConvertInStepsOrKeep( value, type );

            if ( !IsNullable( value.Type ) )
                value = ConvertInStepsOrKeep( value, type );

            return ConvertInStepsOrKeep( value, typeof( Nullable<> ).MakeGenericType( type ) );
        }

        // C# has no "==" between an object and a value
        static bool IsPlainObject( Expression value ) => value.Type == typeof( object ) && !IsNull( value );

        static Expression Promote( Expression value, Type type ) =>
            IsNullable( type ) ? ConvertNullable( value, type ) : ConvertNumber( value, type );

        static Expression ConvertNullable( Expression value, Type type )
        {
            if ( value.Type == type )
                return value;

            return IsNullable( value.Type )
                ? Convert( value, type )
                : Convert( ConvertNumber( value, Underlying( type ) ), type );
        }
    }

    // pair == null asks whether a nullable has no value, also when its type has no "==" of its own

    private static bool TryCompareToNone( ExpressionType type, Expression left, Expression right, out Expression result )
    {
        result = null;

        if ( type is not (ExpressionType.Equal or ExpressionType.NotEqual) || left.Type != right.Type || !IsNullable( left.Type ) || Underlying( left.Type ).IsPrimitive )
            return false;

        var value = right is DefaultExpression ? left : left is DefaultExpression ? right : null;

        if ( value == null || FindOperator( type, left, right ) != null )
            return false;

        var hasValue = Property( value, "HasValue" );
        result = type == ExpressionType.Equal ? Not( hasValue ) : hasValue;
        return true;
    }

    // weight + 1.5, when Weight goes to an int: the one number that the other side converts to without a cast

    private static Type FindNumberBeside( Expression left, Expression right )
    {
        var leftType = Underlying( left.Type );
        var rightType = Underlying( right.Type );

        if ( NumberStep.IsOff || IsNumber( leftType ) == IsNumber( rightType ) )
            return null;

        var owner = IsNumber( leftType ) ? rightType : leftType;

        if ( owner.IsPrimitive || owner.IsEnum || owner.IsInterface || owner == typeof( void ) || owner == typeof( object ) )
            return null;

        var numbers = owner.GetMethods( BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy )
            .Where( method => method.Name == "op_Implicit" && IsNumber( method.ReturnType ) && InOperator.TypeOf( method.GetParameters()[0] ) == owner )
            .Select( method => method.ReturnType )
            .Distinct()
            .ToArray();

        return numbers is [var only] ? only : null;
    }

    // Two structs without an "==" of their own are equal when their Equals says so

    private static bool CanCompareWithEquals( ExpressionType type, Expression left, Expression right )
    {
        // "null" beside a struct that always has a value is a mistake
        var isNone = left.Type != right.Type && (left is DefaultExpression && IsNullable( left.Type ) || right is DefaultExpression && IsNullable( right.Type ));

        return type is ExpressionType.Equal or ExpressionType.NotEqual && !isNone && Underlying( left.Type ) == Underlying( right.Type ) &&
            Underlying( left.Type ) is { IsValueType: true, IsPrimitive: false, IsEnum: false, IsByRefLike: false } struc && struc != typeof( void );
    }

    private static Expression CompareWithEquals( ExpressionType type, Expression left, Expression right )
    {
        // An Equals that takes the struct itself needs no object. That of a nullable also knows a missing value.

        var equals = IsNullable( left.Type ) || IsNullable( right.Type )
            ? null
            : left.Type.GetMethod( nameof( Equals ), BindingFlags.Public | BindingFlags.Instance, null, [left.Type], null );

        if ( equals?.GetParameters()[0].ParameterType != left.Type || equals.ReturnType != typeof( bool ) )
            equals = null;

        var result = equals != null
            ? Call( left, equals, right )
            : Call( left, typeof( object ).GetMethod( nameof( Equals ), [typeof( object )] )!, Convert( right, typeof( object ) ) );

        return type == ExpressionType.Equal ? result : Not( result );
    }

    // The tree has no operators for a nint and a nuint, so they count as a long and a ulong, or as an int and a uint
    // in a process of 32 bits. The result is a nint again when the other side is one, or goes to one without a cast.

    private static Expression OperateOnNative( ExpressionType type, Expression left, Expression right )
    {
        var isShift = type is ExpressionType.LeftShift or ExpressionType.RightShift;

        if ( isShift && !IsNative( left.Type ) )
            throw NoOperator( type, left, right );

        var native = Underlying( IsNative( left.Type ) ? left.Type : right.Type );
        var other = Underlying( IsNative( left.Type ) ? right.Type : left.Type );

        // Nothing holds both a nuint and a negative number. A uint and an int would find a long in 32 bits.

        if ( !isShift && (native == typeof( UIntPtr ) ? other == typeof( IntPtr ) || IsSigned( other ) && !(IsOne( left ) && IsOne( right )) : other == typeof( UIntPtr )) )
            throw NoOperator( type, left, right );

        var result = Operate( type, FromNative( left ), isShift ? right : FromNative( right ) );

        return !IsComparison( type ) && (isShift || IsOne( left ) && IsOne( right )) ? ToNative( result, native ) : result;

        bool IsOne( Expression value ) => Underlying( value.Type ) == native || TryConvertNative( value, SameNullable( native, value.Type ), out _ );
    }

    private static bool IsNative( Type type ) => Underlying( type ) is var native && (native == typeof( IntPtr ) || native == typeof( UIntPtr ));

    internal static Expression FromNative( Expression value ) => IsNative( value.Type )
        ? Convert( value, SameNullable( NumberOfNative( Underlying( value.Type ) ), value.Type ) )
        : value;

    private static Type NumberOfNative( Type native ) => (IntPtr.Size, native == typeof( IntPtr )) switch
    {
        (4, true ) => typeof( int ),
        (4, false ) => typeof( uint ),
        (_, true ) => typeof( long ),
        _ => typeof( ulong )
    };

    private static Expression ToNative( Expression number, Type native ) => Convert( number, SameNullable( Underlying( native ), number.Type ) );

    private static Type SameNullable( Type type, Type other ) => IsNullable( other ) ? typeof( Nullable<> ).MakeGenericType( type ) : type;

    // Beside a value, null is a value of the same type that is missing: 5 + null is an int? with none

    private static Expression TypedNull( ExpressionType type, Expression value, Expression none )
    {
        if ( !value.Type.IsValueType || value.Type == typeof( void ) )
            return none;

        var underlying = Underlying( value.Type );

        // An enum takes a number: Friday + null
        if ( underlying.IsEnum && type is ExpressionType.Add )
            underlying = Enum.GetUnderlyingType( underlying );

        return Default( typeof( Nullable<> ).MakeGenericType( underlying ) );
    }

    // The type C# gives both operands, or null when they can stay as they are, or have none.

    private static Type PromotedType( ExpressionType type, Expression left, Expression right )
    {
        var leftType = Underlying( left.Type );
        var rightType = Underlying( right.Type );

        if ( leftType == rightType )
        {
            // Expression trees have no arithmetic for these
            return !IsComparison( type ) && IsSmall( leftType ) || !IsComparison( type ) && leftType == typeof( char )
                ? typeof( int )
                : IsNullable( left.Type ) != IsNullable( right.Type ) ? leftType : null;
        }

        if ( Either( typeof( decimal ) ) )
            return Either( typeof( double ) ) || Either( typeof( float ) ) ? null : typeof( decimal );

        if ( Either( typeof( double ) ) )
            return typeof( double );

        if ( Either( typeof( float ) ) )
            return typeof( float );

        // An unsigned type stays when the other side is a constant that fits it

        if ( Either( typeof( ulong ) ) )
        {
            var other = leftType == typeof( ulong ) ? right : left;
            return !IsSigned( Underlying( other.Type ) ) || TryConvertTo( other, typeof( ulong ), out _ ) ? typeof( ulong ) : null;
        }

        if ( Either( typeof( long ) ) )
            return typeof( long );

        if ( Either( typeof( uint ) ) )
        {
            var other = leftType == typeof( uint ) ? right : left;
            return !IsSigned( Underlying( other.Type ) ) || TryConvertTo( other, typeof( uint ), out _ ) ? typeof( uint ) : typeof( long );
        }

        return typeof( int );

        bool Either( Type candidate ) => leftType == candidate || rightType == candidate;
    }

    private static Expression OperateOnEnum( ExpressionType type, Expression left, Expression right )
    {
        var enumType = Underlying( left.Type ).IsEnum ? Underlying( left.Type ) : Underlying( right.Type );
        var bothEnum = Underlying( left.Type ) == Underlying( right.Type );

        // Friday == 0
        if ( !bothEnum && IsComparison( type ) )
        {
            if ( Underlying( left.Type ).IsEnum && TryConvert( right, enumType, out var converted ) )
                right = converted;
            else if ( Underlying( right.Type ).IsEnum && TryConvert( left, enumType, out converted ) )
                left = converted;
            else
                throw NoOperator( type, left, right );

            bothEnum = Underlying( left.Type ) == Underlying( right.Type );
        }

        // Friday | 0, and 0 - Friday
        if ( !bothEnum && type is (ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr or ExpressionType.Subtract) )
        {
            if ( Underlying( right.Type ).IsEnum && TryConvert( left, enumType, out var converted ) )
                left = converted;
            else if ( type != ExpressionType.Subtract && TryConvert( right, enumType, out converted ) )
                right = converted;

            bothEnum = Underlying( left.Type ) == Underlying( right.Type );
        }

        var number = Enum.GetUnderlyingType( enumType );

        if ( left.Type == right.Type && type is (ExpressionType.Equal or ExpressionType.NotEqual) )
            return MakeBinary( type, left, right );

        if ( bothEnum && (IsComparison( type ) || type == ExpressionType.Subtract) )
            return Operate( type, ToNumber( left ), ToNumber( right ) );

        var givesEnum = bothEnum
            ? type is ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr
            : type is ExpressionType.Add or ExpressionType.Subtract && TakesNumber( Underlying( left.Type ).IsEnum ? right : left );

        if ( !givesEnum )
            throw NoOperator( type, left, right );

        var result = Operate( type, ToNumber( left ), ToNumber( right ) );

        return CheckedMath.Convert( result, IsNullable( result.Type ) ? typeof( Nullable<> ).MakeGenericType( enumType ) : enumType );

        bool TakesNumber( Expression value ) =>
            Underlying( value.Type ) == number || TypeResolver.IsWideningConversion( Underlying( value.Type ), number ) || TryConvert( value, number, out _ );

        Expression ToNumber( Expression value )
        {
            if ( !Underlying( value.Type ).IsEnum )
                return value;

            return Convert( value, IsNullable( value.Type ) ? typeof( Nullable<> ).MakeGenericType( number ) : number );
        }
    }

    private static InvalidOperationException NoOperator( ExpressionType type, Expression left, Expression right ) =>
        new( $"{type} has no meaning for '{left.Type}' and '{right.Type}'." ); // the parser names the operator

    // An operator that a type defines, for operands it needs converted: TimeSpan * 2

    private static MethodInfo FindOperator( ExpressionType type, Expression left, Expression right )
    {
        using ( NumberStep.Set( NumberStep.Mode.Without ) )
        {
            return FindOperators( type, left, right ).FirstOrDefault();
        }
    }

    // price + 1, when Money converts from a decimal. Two that fit are one too many.

    private static MethodInfo FindOperatorInSteps( ExpressionType type, Expression left, Expression right )
    {
        if ( NumberStep.IsOff )
            return null;

        using ( NumberStep.Set( NumberStep.Mode.With ) )
        {
            return FindOperators( type, left, right ) is [var only] ? only : null;
        }
    }

    // The ones that take the operands as they are, or else the ones that take them converted

    private static MethodInfo[] FindOperators( ExpressionType type, Expression left, Expression right )
    {
        var name = type switch
        {
            ExpressionType.Add => "op_Addition",
            ExpressionType.Subtract => "op_Subtraction",
            ExpressionType.Multiply => "op_Multiply",
            ExpressionType.Divide => "op_Division",
            ExpressionType.Modulo => "op_Modulus",
            ExpressionType.And => "op_BitwiseAnd",
            ExpressionType.Or => "op_BitwiseOr",
            ExpressionType.ExclusiveOr => "op_ExclusiveOr",
            ExpressionType.LeftShift => "op_LeftShift",
            ExpressionType.RightShift => "op_RightShift",
            ExpressionType.Equal => "op_Equality",
            ExpressionType.NotEqual => "op_Inequality",
            ExpressionType.LessThan => "op_LessThan",
            ExpressionType.LessThanOrEqual => "op_LessThanOrEqual",
            ExpressionType.GreaterThan => "op_GreaterThan",
            ExpressionType.GreaterThanOrEqual => "op_GreaterThanOrEqual",
            _ => null
        };

        if ( name == null || IsNull( left ) || IsNull( right ) || left.Type == typeof( void ) || right.Type == typeof( void ) )
            return [];

        // The tree finds the operators of these itself

        if ( left.Type == right.Type && (Underlying( left.Type ).IsPrimitive || left.Type == typeof( string ) || left.Type == typeof( object )) )
            return [];

        // Beside a nullable, the operators of the type itself count when they take and give values

        var isLifted = IsNullable( left.Type ) || IsNullable( right.Type );

        left = WithoutNullable( left );
        right = WithoutNullable( right );

        // In "checked", a type can have another operator

        if ( CheckedMath.IsOn && type is ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.Divide && Find( $"op_Checked{name[3..]}" ) is { Length: > 0 } found )
            return found;

        return Find( name );

        MethodInfo[] Find( string name )
        {
            var methods = left.Type.GetMethods( BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy )
                .Concat( right.Type.GetMethods( BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy ) )
                .Where( method => method.Name == name && method.GetParameters().Length == 2 && (!isLifted || CanLift( method )) )
                .Distinct()
                .ToArray();

            var exact = Array.FindAll( methods, method => Matches( method, exactly: true ) );
            return exact.Length > 0 ? exact : Array.FindAll( methods, method => Matches( method, exactly: false ) );
        }

        static Expression WithoutNullable( Expression value ) =>
            IsNullable( value.Type ) ? Default( Underlying( value.Type ) ) : value;

        static bool CanLift( MethodInfo method ) =>
            IsPlainValue( method.ReturnType ) && method.GetParameters().All( parameter => IsPlainValue( InOperator.TypeOf( parameter ) ) );

        static bool IsPlainValue( Type type ) => type.IsValueType && !IsNullable( type );

        bool Matches( MethodInfo method, bool exactly )
        {
            var parameters = method.GetParameters();

            return exactly
                ? InOperator.TypeOf( parameters[0] ) == left.Type && InOperator.TypeOf( parameters[1] ) == right.Type
                : TryConvert( left, InOperator.TypeOf( parameters[0] ), out _ ) && TryConvert( right, InOperator.TypeOf( parameters[1] ), out _ );
        }
    }

    // Assignment

    // The assignments of "int x = 1, y = 2". They belong to the block they are in, not to one of their own.
    private static readonly ConditionalWeakTable<Expression, object> Declarations = new();

    // The variables that "const" declared, which a script can't assign to again
    private static readonly ConditionalWeakTable<Expression, object> Constants = new();

    internal static bool IsConstantVariable( ParameterExpression variable ) => Constants.TryGetValue( variable, out _ );

    // const int k = 5; byte b = k;

    internal static Expression ValueOfConstant( Expression value )
    {
        while ( value is ParameterExpression && Constants.TryGetValue( value, out var constant ) )
            value = (Expression) constant;

        return value;
    }

    private static void ThrowIfConstant( Expression target )
    {
        if ( Constants.TryGetValue( target, out _ ) )
            throw new SyntaxException( $"The constant '{target}' cannot be changed." );

        if ( target is ParameterExpression named && Functions.TryGetValue( named, out var function ) )
            throw new SyntaxException( $"'{function.Name}' is a function, so it can't be changed." );

        if ( target is ParameterExpression { IsByRef: true } parameter && ModifierOf( parameter ) == "in" )
            throw new SyntaxException( $"'{parameter.Name}' can't be changed, because it is an 'in' parameter." );

        if ( target is ParameterExpression variable && ParseScope.IsReadOnly( variable ) )
            throw new SyntaxException( $"'{target}' cannot be changed, because 'using' closes it." );

        if ( target is MemberExpression { Expression: { Type.IsValueType: true } owner } && !IsPlace( owner ) )
            throw new SyntaxException( $"This changes a copy of a '{owner.Type}', so the change would be lost. Put the value in a variable first." );

        // Whether a struct is read where it is kept. Any other expression gives a copy of it.

        static bool IsPlace( Expression value ) => value switch
        {
            ParameterExpression => true,
            MemberExpression { Member: System.Reflection.FieldInfo } member => member.Expression is not { Type.IsValueType: true } owner || IsPlace( owner ),
            IndexExpression index => index.Indexer == null || SpanItems.SpanOf( index ) != null,
            BlockExpression when ElementPlace.Find( value ) is { } place => IsPlace( place.Element ),
            _ => value.NodeType == ExpressionType.ArrayIndex
        };
    }

    private static Expression AssignValue( Expression target, Expression value )
    {
        if ( target is TupleTarget tuple )
            return tuple.Assign( value );

        if ( ElementPlace.Find( target ) is { } place )
            return place.With( element => AssignValue( element, value ) );

        ThrowIfConstant( target );
        TupleNames.Expect( value, target.Type, TupleNames.Of( target ) );

        var converted = ConvertInStepsOrKeep( value, target.Type );

        if ( target is ParameterExpression variable )
            ScriptLambda.SetName( converted, variable.Name );

        return target is MemberExpression { Expression: { Type.IsValueType: true } and not ParameterExpression } member && CanAssign( member.Expression )
            ? AssignInStruct( member, converted )
            : Assign( target, converted );

        static bool CanAssign( Expression owner ) => owner switch
        {
            MemberExpression { Member: System.Reflection.FieldInfo { IsInitOnly: false } } field =>
                field.Expression is not { Type.IsValueType: true } or ParameterExpression || CanAssign( field.Expression ),
            IndexExpression => true,
            BlockExpression => ElementPlace.Find( owner ) != null,
            _ => false
        };
    }

    // x[0].A = 1, and t.Item8 = 1, which is t.Rest.Item1. The interpreter of .NET changes a copy of a struct
    // that isn't a variable itself, so this changes one that is, and puts it back.

    private static Expression AssignInStruct( MemberExpression target, Expression value )
    {
        var variables = new List<ParameterExpression>();
        var body = new List<Expression>();

        var held = (MemberExpression) HoldTarget( target, variables, body );
        var result = TupleNames.Variable( value );
        var owner = TupleNames.Variable( held.Expression! );

        var block = Block(
            [.. variables, result, owner],
            [
                .. body,
                Assign( result, value ),
                Assign( owner, held.Expression ),
                Assign( held.Update( owner ), result ),
                AssignValue( held.Expression, owner ),
                result
            ] );

        if ( !StandsInBlock( target ) )
            AssignmentsInStructs.Add( block, Assign( target, value ) );

        return block;

        static bool StandsInBlock( Expression value ) => value is MemberExpression { Expression: { } owner } ? StandsInBlock( owner ) : value is BlockExpression;
    }

    private static readonly ConditionalWeakTable<Expression, Expression> AssignmentsInStructs = new();

    /// <summary>
    /// The assignment that a script wrote, when it takes more than one step to do.
    /// </summary>
    internal static Expression FindAssignment( Expression steps ) => AssignmentsInStructs.TryGetValue( steps, out var written ) ? written : null;

    private static Func<Expression, Expression, Expression> CompoundAssign(
        ExpressionType type,
        Func<Expression, Expression, Expression> assign )
    {
        return ( left, right ) =>
        {
            if ( ElementPlace.Find( left ) is { } place )
                return place.With( element => CompoundAssign( type, assign )( element, right ) );

            ThrowIfConstant( left );

            var target = Underlying( left.Type );
            var isShift = type is ExpressionType.LeftShift or ExpressionType.RightShift;

            if ( IsNative( target ) )
            {
                if ( !isShift && !IsNull( right ) && !TryConvertInSteps( right, left.Type, out right ) )
                    throw NoOperator( type, left, right );

                return AssignOnce( left, value => Cast( Operate( type, value, right ), left.Type ) );
            }

            if ( isShift && (IsNullable( right.Type ) || !IsNumber( target ) && (IsNullable( left.Type ) || InOperator.NeedsCall( FindOperator( type, left, right ), left, right ))) )
                return AssignOnce( left, value => Cast( Operate( type, value, right ), left.Type ) );

            if ( isShift )
                right = ConvertOrKeep( right, typeof( int ) );
            else if ( IsNumber( target ) )
                right = FindOperator( type, left, right ) == null ? ConvertInStepsOrKeep( right, left.Type ) : ConvertOrKeep( right, left.Type );

            // C# computes in a wider type and converts back: b += 1 for a byte
            var needsCast = target.IsEnum || IsSmall( target ) || target == typeof( char );

            // The result could be missing, and the target has no way to say so
            if ( target.IsEnum && !IsNullable( left.Type ) && (IsNullable( right.Type ) || IsNull( right )) )
                throw NoOperator( type, left, right );

            if ( needsCast && (isShift || TryConvert( right, left.Type, out _ ) || target.IsEnum) )
                return AssignOnce( left, value => Cast( Operate( type, value, right ), left.Type ) );

            if ( !isShift && !IsNumber( target ) && (left.Type != right.Type || InOperator.NeedsCall( FindOperator( type, left, right ), left, right )) )
            {
                // TimeSpan *= 2
                var result = Operate( type, left, right );

                if ( left.Type.IsAssignableFrom( result.Type ) )
                    return AssignOnce( left, value => Operate( type, value, right ) );
            }

            if ( CheckedMath.IsOn && type is ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.Divide )
                return AssignOnce( left, value => Operate( type, value, right ) );

            return IsInStruct( left )
                ? AssignOnce( left, value => MakeBinary( type, value, right ) )
                : assign( left, right );
        };
    }

    private static Expression Cast( Expression value, Type type ) => value.Type == type ? value : CheckedMath.Convert( value, type );

    // A cast that the script has written, which C# tries when it is constant

    private static Expression ConvertByScript( Expression value, Type type )
    {
        var result = Cast( value, type );

        if ( CheckedMath.IsOn && result.NodeType == ExpressionType.ConvertChecked && IsConstant( value ) )
            ThrowIfFails( result );

        return result;
    }

    // ( Money ) 1 goes by way of the decimal that Money converts from. An operator that takes the value as it is
    // comes first.

    private static Expression ConvertByScriptInSteps( Expression value, Type type )
    {
        try
        {
            return ConvertByScript( value, type );
        }
        catch ( InvalidOperationException ) when ( FindStep() != null )
        {
            var number = FindStep();
            return CastValue( type, CastValue( IsNullable( value.Type ) ? typeof( Nullable<> ).MakeGenericType( number ) : number, value ) );
        }

        Type FindStep() => NumberStep.IsOff ? null : NumberStep.Find( Underlying( value.Type ), Underlying( type ), isCast: true );
    }

    // .NET calls a span an object, but it can't be one

    private static Expression ThrowIfBoxed( Expression value, Type type ) => value.Type.IsByRefLike && value.Type != type && type.IsAssignableFrom( value.Type )
        ? throw new SyntaxException( $"{ScriptError.OfConversion( value, type )} Copy its items first, as in 'ToArray()'." )
        : value;

    // ( long ) 5

    internal static Expression CastValue( Type type, Expression value )
    {
        ThrowIfBoxed( value, type );

        if ( IsNull( value ) && TryConvert( value, type, out var none ) )
            return none;

        if ( value.Type != type && TupleValue.ConvertTuple( value, type, TryCast ) is { } tuple )
            return tuple;

        var from = Underlying( value.Type );
        var to = Underlying( type );

        // The tree would turn true into 1
        if ( from != to && (from == typeof( bool ) && IsNumberOrEnum( to ) || to == typeof( bool ) && IsNumberOrEnum( from )) )
            throw new SyntaxException( $"Cannot convert type '{value.Type}' to '{type}'." );

        // A nint goes to and from other numbers and enums as the long that it counts as

        if ( from != to && IsNative( from ) && (IsNative( to ) || IsNumberOrEnum( to )) )
            return CastValue( type, FromNative( value ) );

        if ( IsNative( to ) && IsNumberOrEnum( from ) )
        {
            var number = SameNullable( NumberOfNative( to ), value.Type );
            return Convert( Cast( CastValue( number, value ), number ), type );
        }

        // The tree has no conversion between a decimal and an enum
        if ( from == typeof( decimal ) && to.IsEnum || from.IsEnum && to == typeof( decimal ) )
        {
            var number = Enum.GetUnderlyingType( to.IsEnum ? to : from );
            value = Convert( value, IsNullable( value.Type ) ? typeof( Nullable<> ).MakeGenericType( number ) : number );
        }

        if ( value is TargetTypedExpression target )
            return TryConvert( value, type, out var bound ) ? bound : throw target.CannotBe( type );

        if ( ListValue.IsList( value ) && TryConvertExactly( value, type, out var list ) )
            return list;

        // A lambda takes the type it is given
        return value is LambdaExpression && TryConvert( value, type, out var lambda )
            ? lambda
            : InOperator.Conversion( value, type ) ?? ScriptError.Build( () => ConvertByScriptInSteps( value, type ), () => ScriptError.OfConversion( value, type ) );

        static bool TryCast( Expression value, Type type, out Expression result )
        {
            result = CastValue( type, value );
            return true;
        }
    }

    // test ? left : right

    // A side can throw instead of having a value

    private static Parser<Expression> Choice( Parser<Expression> expression ) =>
        XsParsers.Located( expression ).Then( static ( ctx, side ) => IsThrow( side.Value ) ? side.Value : XsParsers.RequireValue( ctx, side.Value, side.Offset ) );

    private static Expression Choose( Expression test, Expression left, Expression right )
    {
        if ( IsThrow( left ) && IsThrow( right ) )
            throw new SyntaxException( "The two sides of '?:' have no common type, because both of them throw." );

        Expression[] sides = [left, right];

        if ( FindCommonType( sides ) is not { } type )
            return new UntypedChoiceExpression( Message(), sides, Build );

        // int[] a = x ? [1] : [2], but not byte b = x ? 1 : 2, which C# refuses too

        return Array.Exists( sides, ListValue.IsList ) ? TargetTypedExpression.WithChoice( Build( type ), Build ) : Build( type );

        // object o = x ? 1 : "a" gives each side the type of o
        Expression Build( Type target ) =>
            ConvertAll( sides, target ) is [var whenTrue, var whenFalse] ? Condition( test, whenTrue, whenFalse, target ) : null;

        string Message() => (TargetTypedExpression.Find( left ) ?? TargetTypedExpression.Find( right ))?.NoTarget() is SyntaxException mistake
            ? mistake.Text
            : Array.TrueForAll( sides, side => IsNull( side ) || IsThrow( side ) )
            ? "Nothing says which type this 'null' has. Write it, as in 'default( string )'."
            : $"The two sides of '?:' have no common type: {left.Type} and {right.Type}.";
    }

    private static Expression ThrowIfNoException( ParseContext context, Expression exception, int offset )
    {
        return typeof( Exception ).IsAssignableFrom( XsParsers.RequireType( exception ).Type )
            ? exception
            : throw ScriptError.At( context, offset, new InvalidOperationException( $"Invalid throw argument: Expected an exception type, but found {exception.Type}." ) );
    }

    // Unary operators

    private static Expression NegateValue( Expression value )
    {
        if ( Underlying( value.Type ) == typeof( UIntPtr ) )
            throw NoOperator( ExpressionType.Negate, value, value );

        if ( IsNative( value.Type ) )
            return ToNative( NegateValue( FromNative( value ) ), value.Type );

        // The negative of a number is a number too. The smallest int and long can only be written so,
        // because their digits alone are out of range.

        object negative = value is not ConstantExpression constant ? null : constant.Value switch
        {
            2147483648u => int.MinValue,
            9223372036854775808UL => long.MinValue,
            uint number => -(long) number,
            int number => -number,
            long number => -number,
            float number => -number,
            double number => -number,
            decimal number => -number,
            _ => null
        };

        var isSmallest = CheckedMath.IsOn && value is ConstantExpression { Value: int.MinValue or long.MinValue };

        if ( negative != null && !IsNullable( value.Type ) && !isSmallest )
            return Constant( negative );

        // The negative of a uint is a long
        if ( Underlying( value.Type ) == typeof( uint ) )
            return Negate( Convert( value, IsNullable( value.Type ) ? typeof( long? ) : typeof( long ) ) );

        var result = InOperator.Unary( "op_UnaryNegation", value ) ?? CheckedMath.Negate( Widen( value ) );

        if ( CheckedMath.IsOn && IsConstant( value ) )
            ThrowIfFails( result );

        return result;
    }

    private static Expression PlusValue( Expression value )
    {
        if ( IsNative( value.Type ) )
            return value;

        if ( InOperator.Unary( "op_UnaryPlus", value ) is { } plus )
            return plus;

        var widened = Widen( value );
        return widened is ConstantExpression && IsNumber( Underlying( widened.Type ) ) ? widened : UnaryPlus( widened );
    }

    // The tree has no ">>>", so a number moves its bits as the unsigned number that has the same ones

    private static Expression UnsignedShift( Expression left, Expression right )
    {
        if ( IsNull( left ) )
            throw new InvalidOperationException( ScriptError.OfOperator( ">>>", left, right ) );

        if ( IsNative( left.Type ) )
            return ToNative( UnsignedShift( FromNative( left ), right ), left.Type );

        left = Widen( left );

        var type = Underlying( left.Type );

        if ( type == typeof( uint ) || type == typeof( ulong ) )
            return Operate( ExpressionType.RightShift, left, right );

        if ( type == typeof( int ) || type == typeof( long ) )
        {
            var unsigned = type == typeof( int ) ? typeof( uint ) : typeof( ulong );
            var shifted = Operate( ExpressionType.RightShift, Convert( left, SameNullable( unsigned, left.Type ) ), right );

            return Convert( shifted, SameNullable( type, shifted.Type ) );
        }

        // An operator of a type itself, such as Int128

        var method = type.GetMethods( BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy ).FirstOrDefault( found =>
            found.Name == "op_UnsignedRightShift" && found.GetParameters() is [var one, var other] && InOperator.TypeOf( one ) == type &&
            (Underlying( right.Type ) == InOperator.TypeOf( other ) || TryConvert( right, InOperator.TypeOf( other ), out _ )) );

        if ( method == null )
            throw new InvalidOperationException( ScriptError.OfOperator( ">>>", left, right ) );

        if ( !IsNullable( right.Type ) )
            right = ConvertOrKeep( right, InOperator.TypeOf( method.GetParameters()[1] ) );

        if ( InOperator.NeedsCall( method, left, right ) )
            return InOperator.Call( ExpressionType.RightShift, method, left, right );

        var isLifted = IsNullable( left.Type ) || IsNullable( right.Type );

        return MakeBinary( ExpressionType.RightShift, Lift( left ), Lift( right ), liftToNull: false, method );

        Expression Lift( Expression value ) => isLifted && !IsNullable( value.Type ) ? Convert( value, typeof( Nullable<> ).MakeGenericType( value.Type ) ) : value;
    }

    private static Expression UnsignedShiftAssign( Expression left, Expression right )
    {
        ThrowIfConstant( left );
        return AssignOnce( left, value => Cast( UnsignedShift( value, right ), left.Type ) );
    }

    // Expression.Not flips the bits of a number, which is what "~" is for

    private static Expression NotValue( Expression value )
    {
        TargetTypedExpression.ThrowIfNoTarget( value );

        if ( InOperator.Unary( "op_LogicalNot", value ) is { } not )
            return not;

        var type = Underlying( value.Type );

        if ( type.IsEnum || type != typeof( bool ) && FindNot( type ) == null )
            throw new SyntaxException( $"'!' needs a bool, but found '{value.Type}'." );

        return Not( value );

        static MethodInfo FindNot( Type type ) => type.GetMethod( "op_LogicalNot", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy, null, [type], null );
    }

    private static Expression Complement( Expression value )
    {
        if ( IsNative( value.Type ) )
            return ToNative( Complement( FromNative( value ) ), value.Type );

        var type = Underlying( value.Type );

        if ( !type.IsEnum )
            return InOperator.Unary( "op_OnesComplement", value ) ?? OnesComplement( Widen( value ) );

        var number = Enum.GetUnderlyingType( type );
        return Convert( OnesComplement( Convert( value, IsNullable( value.Type ) ? typeof( Nullable<> ).MakeGenericType( number ) : number ) ), value.Type );
    }

    private static Expression CoalesceValues( Expression left, Expression right )
    {
        if ( IsNull( left ) )
            return Coalesce( left, right );

        var type = Underlying( left.Type );

        if ( IsThrow( right ) && (IsNullable( left.Type ) || !left.Type.IsValueType) )
            return Coalesce( left, GiveType( right, type ) );

        // int? ?? 5 gives an int
        if ( IsNullable( left.Type ) && TryConvertTo( right, type, out var converted ) || TryConvertTo( right, left.Type, out converted ) )
            return Coalesce( left, converted );

        // int? ?? 5L gives a long
        if ( IsNullable( left.Type ) && TypeResolver.IsWideningConversion( type, right.Type ) )
            return Coalesce( Convert( left, typeof( Nullable<> ).MakeGenericType( right.Type ) ), right );

        // Money? ?? 5, when Money converts from a decimal
        if ( IsNullable( left.Type ) && TryConvertInSteps( right, type, out converted ) || TryConvertInSteps( right, left.Type, out converted ) )
            return Coalesce( left, converted );

        // The tree would convert between an enum and a number
        if ( right.Type.IsValueType && (type.IsEnum || Underlying( right.Type ).IsEnum) )
            throw NoOperator( ExpressionType.Coalesce, left, right );

        return Coalesce( left, right );
    }

    // Types

    private static Type Underlying( Type type ) => Nullable.GetUnderlyingType( type ) ?? type;

    private static bool IsNullable( Type type ) => Nullable.GetUnderlyingType( type ) != null;

    private static bool IsNumberOrEnum( Type type ) => type.IsEnum || IsNumber( type );

    private static bool IsSmall( Type type ) => type == typeof( byte ) || type == typeof( sbyte ) || type == typeof( short ) || type == typeof( ushort );

    private static bool IsSigned( Type type ) =>
        type == typeof( sbyte ) || type == typeof( short ) || type == typeof( int ) || type == typeof( long );

    private static bool IsComparison( ExpressionType type ) =>
        type is ExpressionType.Equal or ExpressionType.NotEqual
            or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
            or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual;

    // Arithmetic on a byte or a char is done in int
    private static Expression Widen( Expression value )
    {
        var type = Underlying( value.Type );

        if ( !IsSmall( type ) && type != typeof( char ) )
            return value;

        return IsNullable( value.Type ) ? Convert( value, typeof( int? ) ) : ConvertNumber( value, typeof( int ) );
    }
}
