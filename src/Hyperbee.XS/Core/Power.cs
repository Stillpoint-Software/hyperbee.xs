using System.ComponentModel;
using System.Reflection;

namespace Hyperbee.XS.Core;

/// <summary>
/// Works out <c>**</c> for whole numbers and decimals, which <see cref="Math.Pow"/> would round. A compiled script calls these.
/// </summary>
[EditorBrowsable( EditorBrowsableState.Never )]
public static class Power
{
    private const string Hint = "Use a double on the left, as in '2.0 ** 3', when that is close enough.";

    internal static MethodInfo MethodFor( Type value, Type exponent ) => typeof( Power ).GetMethod( nameof( Of ), [value, exponent] );

    public static int Of( int value, int exponent ) => Of( value, (long) exponent );

    public static int Of( int value, long exponent ) => (int) Signed( value, Magnitude( exponent ), exponent < 0, int.MinValue, int.MaxValue, typeof( int ) );

    public static int Of( int value, ulong exponent ) => (int) Signed( value, exponent, false, int.MinValue, int.MaxValue, typeof( int ) );

    public static long Of( long value, int exponent ) => Of( value, (long) exponent );

    public static long Of( long value, long exponent ) => Signed( value, Magnitude( exponent ), exponent < 0, long.MinValue, long.MaxValue, typeof( long ) );

    public static long Of( long value, ulong exponent ) => Signed( value, exponent, false, long.MinValue, long.MaxValue, typeof( long ) );

    public static uint Of( uint value, int exponent ) => Of( value, (long) exponent );

    public static uint Of( uint value, long exponent ) => (uint) Unsigned( value, Magnitude( exponent ), exponent < 0, uint.MaxValue, typeof( uint ) );

    public static uint Of( uint value, ulong exponent ) => (uint) Unsigned( value, exponent, false, uint.MaxValue, typeof( uint ) );

    public static ulong Of( ulong value, int exponent ) => Of( value, (long) exponent );

    public static ulong Of( ulong value, long exponent ) => Unsigned( value, Magnitude( exponent ), exponent < 0, ulong.MaxValue, typeof( ulong ) );

    public static ulong Of( ulong value, ulong exponent ) => Unsigned( value, exponent, false, ulong.MaxValue, typeof( ulong ) );

    public static decimal Of( decimal value, decimal exponent )
    {
        if ( exponent != decimal.Truncate( exponent ) )
            throw new ArithmeticException( $"'**' on a 'System.Decimal' needs a whole number as the exponent. {Hint}" );

        if ( exponent == 0 || value == 1 )
            return 1;

        if ( value == 0 )
            return exponent > 0 ? 0 : throw new DivideByZeroException();

        var isOdd = exponent % 2 != 0;

        if ( value == -1 )
            return isOdd ? -1 : 1;

        // From here on the result is too large, or rounds to 0, long before the exponent is

        var size = Math.Abs( value );
        var count = (uint) Math.Min( Math.Abs( exponent ), uint.MaxValue );

        // The side of 1 where a decimal has its digits

        var isInverted = exponent < 0 && size < 1;

        if ( isInverted )
            size = 1 / size;

        decimal result;

        try
        {
            result = Multiply( size, count );
        }
        catch ( OverflowException ) when ( exponent < 0 && !isInverted )
        {
            return 0;
        }
        catch ( OverflowException )
        {
            throw TooLarge( typeof( decimal ) );
        }

        if ( exponent < 0 && !isInverted )
            result = 1 / result;

        return value < 0 && isOdd ? -result : result;

        static decimal Multiply( decimal size, uint count )
        {
            var result = 1m;

            while ( true )
            {
                if ( (count & 1) != 0 )
                    result *= size;

                count >>= 1;

                if ( count == 0 )
                    return result;

                size *= size;
            }
        }
    }

    private static ulong Magnitude( long value ) => value < 0 ? 0 - (ulong) value : (ulong) value;

    private static long Signed( long value, ulong exponent, bool isNegative, long min, long max, Type type )
    {
        // The magnitude can be one more below zero than above it

        var belowZero = value < 0 && (exponent & 1) != 0;
        var result = Unsigned( Magnitude( value ), exponent, isNegative, belowZero ? Magnitude( min ) : (ulong) max, type );

        return belowZero ? unchecked((long) (0 - result)) : (long) result;
    }

    private static ulong Unsigned( ulong value, ulong exponent, bool isNegative, ulong max, Type type )
    {
        if ( exponent == 0 || value == 1 )
            return 1;

        if ( isNegative )
        {
            throw value == 0
                ? new DivideByZeroException()
                : new ArithmeticException( $"The result of '**' is not a whole number, because the exponent is negative. {Hint}" );
        }

        if ( value == 0 )
            return 0;

        // At least 2 now, so this ends within 64 steps

        var result = 1UL;

        for ( var count = exponent; count > 0; count-- )
        {
            if ( result > max / value )
                throw TooLarge( type );

            result *= value;
        }

        return result;
    }

    private static OverflowException TooLarge( Type type ) =>
        new( $"The result of '**' is too large for a '{type}'. {(type == typeof( decimal ) || type == typeof( long ) || type == typeof( ulong ) ? Hint : "Use a long or a double on the left, as in '2L ** 3' or '2.0 ** 3'.")}" );
}
