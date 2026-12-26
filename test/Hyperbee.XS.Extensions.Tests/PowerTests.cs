using System.Globalization;
using System.Linq.Expressions;
using System.Numerics;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// "**" gives the right number, or an error that says why it can't.
/// </summary>
[TestClass]
public class PowerTests
{
    private static XsParser Xs => field ??= new( TestInitializer.XsConfig );

    [TestMethod]
    // Whole numbers keep the type of the left side
    [DataRow( "2 ** 3;", 8 )]
    [DataRow( "2 ** 0;", 1 )]
    [DataRow( "0 ** 0;", 1 )]
    [DataRow( "0 ** 5;", 0 )]
    [DataRow( "2 ** 30;", 1073741824 )]
    [DataRow( "46340 ** 2;", 2147395600 )]
    [DataRow( "( -2 ) ** 31;", int.MinValue )]
    [DataRow( "( -3 ) ** 3;", -27 )]
    [DataRow( "1 ** 2000000000;", 1 )]
    [DataRow( "( -1 ) ** 2000000001;", -1 )]
    [DataRow( "0 ** 2000000000;", 0 )]
    [DataRow( "2 ** 3L;", 8 )]
    [DataRow( "2 ** ( ulong ) 3;", 8 )]
    [DataRow( "2 ** ( uint ) 3;", 8 )]
    [DataRow( "2 ** ( byte ) 3;", 8 )]
    [DataRow( "1 ** ulong.MaxValue;", 1 )]
    [DataRow( "( -1 ) ** ulong.MaxValue;", -1 )]
    [DataRow( "( -1 ) ** long.MinValue;", 1 )]
    [DataRow( "2 ** 3 ** 2;", 512 )]
    [DataRow( "int x = 2 ** 3; x;", 8 )]
    [DataRow( "var a = new int[] { 1, 2, 3 }; a[2 ** 1];", 3 )]
    // More digits than a double has
    [DataRow( "3L ** 39;", 4052555153018976267L )]
    [DataRow( "( -3L ) ** 39;", -4052555153018976267L )]
    [DataRow( "3037000499L ** 2;", 9223372030926249001L )]
    [DataRow( "2L ** 62;", 4611686018427387904L )]
    [DataRow( "( -2L ) ** 63;", long.MinValue )]
    [DataRow( "7L ** 22;", 3909821048582988049L )]
    [DataRow( "( ulong ) 2 ** 63;", 9223372036854775808UL )]
    [DataRow( "( ulong ) 3 ** 40;", 12157665459056928801UL )]
    [DataRow( "( ulong ) 4294967295 ** 2;", 18446744065119617025UL )]
    [DataRow( "( uint ) 2 ** 31;", 2147483648U )]
    [DataRow( "( uint ) 65535 ** 2;", 4294836225U )]
    // A negative exponent, where the result is whole
    [DataRow( "1 ** -5;", 1 )]
    [DataRow( "( -1 ) ** -3;", -1 )]
    [DataRow( "( -1L ) ** -4;", 1L )]
    [DataRow( "( ulong ) 1 ** -1;", 1UL )]
    // A type smaller than int gives an int, as with "*"
    [DataRow( "byte a = 200; a ** 2;", 40000 )]
    [DataRow( "short a = -200; a ** 3;", -8000000 )]
    [DataRow( "sbyte a = -128; a ** 2;", 16384 )]
    [DataRow( "ushort a = 40000; a ** 1;", 40000 )]
    [DataRow( "'a' ** 2;", 9409 )]
    // A fraction gives a double or a float, as with "*"
    [DataRow( "4 ** 0.5;", 2.0 )]
    [DataRow( "2 ** 0.5;", 1.4142135623730951 )]
    [DataRow( "2 ** -1.0;", 0.5 )]
    [DataRow( "2.0 ** -1;", 0.5 )]
    [DataRow( "100000.0 ** 2;", 1e10 )]
    [DataRow( "100000 ** 2.0;", 1e10 )]
    [DataRow( "2.0 ** 0.5;", 1.4142135623730951 )]
    [DataRow( "4L ** 0.5;", 2.0 )]
    [DataRow( "( ulong ) 4 ** 0.5;", 2.0 )]
    [DataRow( "byte a = 4; a ** 0.5;", 2.0 )]
    [DataRow( "2.0 ** ulong.MaxValue;", double.PositiveInfinity )]
    [DataRow( "0.0 ** -1;", double.PositiveInfinity )]
    [DataRow( "1e200 ** 2;", double.PositiveInfinity )]
    [DataRow( "( -8.0 ) ** 0.5;", double.NaN )]
    [DataRow( "1.5f ** 2;", 2.25f )]
    [DataRow( "4 ** 0.5f;", 2f )]
    [DataRow( "4f ** 0.5f;", 2f )]
    [DataRow( "1.5f ** 2.0;", 2.25 )]
    [DataRow( "2.0 ** 0.5f;", 1.4142135623730951 )]
    // Null
    [DataRow( "int? a = 3; a ** 2;", 9 )]
    [DataRow( "int? a = null; a ** 2;", null )]
    [DataRow( "int? a = 2; 3L ** a;", 9L )]
    [DataRow( "int? a = null; 3L ** a;", null )]
    [DataRow( "int? a = 4; a ** 0.5;", 2.0 )]
    [DataRow( "int? a = null; a ** 0.5;", null )]
    [DataRow( "double? a = 0.5; 4 ** a;", 2.0 )]
    [DataRow( "byte? a = 200; a ** 2;", 40000 )]
    [DataRow( "ulong? a = 3; ulong? b = 40; a ** b;", 12157665459056928801UL )]
    // Assignment
    [DataRow( "var x = 2; x **= 3; x;", 8 )]
    [DataRow( "var x = 2; x **= 3L; x;", 8 )]
    [DataRow( "var x = 3L; x **= 39; x;", 4052555153018976267L )]
    [DataRow( "var x = 2.0; x **= -1; x;", 0.5 )]
    [DataRow( "var x = 4.0; x **= 0.5; x;", 2.0 )]
    [DataRow( "var x = 1.5f; x **= 2; x;", 2.25f )]
    [DataRow( "byte x = 15; x **= 2; x;", (byte) 225 )]
    [DataRow( "sbyte x = -2; x **= 7; x;", (sbyte) -128 )]
    [DataRow( "byte? x = 15; x **= 2; x;", (byte) 225 )]
    [DataRow( "byte x = 15; int? n = 2; x **= n; x;", (byte) 225 )]
    [DataRow( "byte? x = 15; int? n = null; x **= n; x;", null )]
    [DataRow( "int? x = 3; x **= 2; x;", 9 )]
    [DataRow( "double? x = 4; x **= 0.5; x;", 2.0 )]
    public void Power_ShouldGiveTheRightNumber( string script, object expected ) => AssertResult( script, expected );

    [TestMethod]
    [DataRow( "2.5m ** 2;", "6.25" )]
    [DataRow( "2 ** 3m;", "8" )]
    [DataRow( "10m ** 28;", "10000000000000000000000000000" )]
    [DataRow( "( -10m ) ** 27;", "-1000000000000000000000000000" )]
    [DataRow( "1.1m ** 20;", "6.72749994932560009201" )]
    [DataRow( "3m ** 58;", "4710128697246244834921603689" )]
    [DataRow( "123456789.123456789m ** 2;", "15241578780673678.515622620750" )]
    [DataRow( "2m ** -2;", "0.25" )]
    [DataRow( "( -2m ) ** -3;", "-0.125" )]
    [DataRow( "0.1m ** -28;", "10000000000000000000000000000" )]
    [DataRow( "10m ** -28;", "0.0000000000000000000000000001" )]
    [DataRow( "10m ** -29;", "0" )]
    [DataRow( "2m ** -2000000000;", "0" )]
    [DataRow( "0.5m ** 2000000000;", "0" )]
    [DataRow( "1m ** ulong.MaxValue;", "1" )]
    [DataRow( "( -1m ) ** ulong.MaxValue;", "-1" )]
    [DataRow( "( -1m ) ** 4;", "1" )]
    [DataRow( "0m ** 0;", "1" )]
    [DataRow( "5m ** 0;", "1" )]
    [DataRow( "3m ** 2.0m;", "9" )]
    [DataRow( "decimal.MaxValue ** 1;", "79228162514264337593543950335" )]
    [DataRow( "decimal.MinValue ** 1;", "-79228162514264337593543950335" )]
    [DataRow( "decimal? a = 1.5m; a ** 2;", "2.25" )]
    [DataRow( "var x = 1.5m; x **= 2; x;", "2.25" )]
    [DataRow( "var x = 1.5m; x **= 2m; x;", "2.25" )]
    public void Power_ShouldKeepTheDigitsOfADecimal( string script, string expected ) =>
        AssertResult( script, decimal.Parse( expected, CultureInfo.InvariantCulture ) );

    // Close to 1, a large exponent still counts. Each step rounds to 28 digits, as "*" does

    [TestMethod]
    [DataRow( "1.0001m ** 1000;", "1.1051653926032326972401842" )]
    [DataRow( "0.999m ** 1000;", "0.36769542477096404462680613" )]
    [DataRow( "0.999m ** -1000;", "2.7196422164428503653975534" )]
    [DataRow( "1.0000000001m ** 10000000000;", "2.718281828323" )]
    [DataRow( "1.0000000000000000001m ** 10000000000000000000m;", "2.71828182" )]
    public void Power_ShouldCountALargeExponentOfADecimal( string script, string digits )
    {
        foreach ( var (name, run) in Compiled( Xs.Parse( script ) ) )
            StringAssert.StartsWith( ( (decimal) run() ).ToString( CultureInfo.InvariantCulture ), digits, name );
    }

    [TestMethod]
    [DataRow( "2 ** 3;", typeof( int ) )]
    [DataRow( "2 ** 3L;", typeof( int ) )]
    [DataRow( "2L ** 3;", typeof( long ) )]
    [DataRow( "( uint ) 2 ** 3;", typeof( uint ) )]
    [DataRow( "( ulong ) 2 ** 3;", typeof( ulong ) )]
    [DataRow( "( byte ) 2 ** 3;", typeof( int ) )]
    [DataRow( "2 ** 0.5;", typeof( double ) )]
    [DataRow( "2 ** 0.5f;", typeof( float ) )]
    [DataRow( "2f ** 3;", typeof( float ) )]
    [DataRow( "2f ** 0.5;", typeof( double ) )]
    [DataRow( "2 ** 3m;", typeof( decimal ) )]
    [DataRow( "2m ** 3;", typeof( decimal ) )]
    [DataRow( "int? a = 2; a ** 3;", typeof( int? ) )]
    [DataRow( "int? a = 2; a ** 0.5;", typeof( double? ) )]
    [DataRow( "int? a = 2; 2L ** a;", typeof( long? ) )]
    [DataRow( "2 ** null;", typeof( int? ) )]
    public void Power_ShouldHaveTheTypeOfItsNumbers( string script, Type expected ) =>
        Assert.AreEqual( expected, Xs.Parse( script ).Type );

    // Both sides are constants, so the mistake shows before the script runs

    [TestMethod]
    [DataRow( "100000 ^** 2;", "too large for a 'System.Int32'" )]
    [DataRow( "100000 ^** 2;", "2.0 ** 3" )]
    [DataRow( "2 ^** 31;", "too large for a 'System.Int32'" )]
    [DataRow( "46341 ^** 2;", "too large" )]
    [DataRow( "( -2 ) ^** 33;", "too large" )]
    [DataRow( "2 ^** 'a';", "too large" )]
    [DataRow( "2 ^** 2000000000;", "too large" )]
    [DataRow( "2 ^** ulong.MaxValue;", "too large" )]
    [DataRow( "3L ^** 40;", "too large for a 'System.Int64'" )]
    [DataRow( "2L ^** 63;", "too large for a 'System.Int64'" )]
    [DataRow( "( uint ) 2 ^** 32;", "too large for a 'System.UInt32'" )]
    [DataRow( "( ulong ) 2 ^** 64;", "too large for a 'System.UInt64'" )]
    [DataRow( "10m ^** 29;", "too large for a 'System.Decimal'" )]
    [DataRow( "0.1m ^** -29;", "too large for a 'System.Decimal'" )]
    [DataRow( "0.1m ^** -2000000000;", "too large for a 'System.Decimal'" )]
    [DataRow( "2 ^** -1;", "not a whole number" )]
    [DataRow( "2 ^** -1;", "2.0 ** 3" )]
    [DataRow( "( -2L ) ^** -3;", "not a whole number" )]
    [DataRow( "( uint ) 2 ^** -1;", "not a whole number" )]
    [DataRow( "( ulong ) 2 ^** -1;", "not a whole number" )]
    [DataRow( "2 ^** long.MinValue;", "not a whole number" )]
    [DataRow( "0 ^** -1;", "divides by zero" )]
    [DataRow( "( ulong ) 0 ^** -1;", "divides by zero" )]
    [DataRow( "0m ^** -1;", "divides by zero" )]
    [DataRow( "4m ^** 0.5m;", "whole number as the exponent" )]
    [DataRow( "const int a = 100000; a ^** 2;", "too large" )]
    [DataRow( "1 + 100000 ^** 2;", "too large" )]
    [DataRow( "2 ^** 3 ** 4;", "too large" )]
    // As with "*", these have no type for the result
    [DataRow( "2.5m ^** 0.5;", "'**' can't be used with" )]
    [DataRow( "2.5 ^** 2m;", "'**' can't be used with" )]
    [DataRow( "2.5m ^** 0.5f;", "'**' can't be used with" )]
    // The result has no place in the variable, and the mistake shows there, as with "*="
    [DataRow( "var x = 4; ^x **= 0.5;", "'**=' can't be used with" )]
    [DataRow( "var x = 4L; ^x **= 0.5;", "'**=' can't be used with" )]
    [DataRow( "byte x = 4; ^x **= 0.5;", "'**=' can't be used with" )]
    [DataRow( "var x = 4; ^x **= 2m;", "'**=' can't be used with" )]
    [DataRow( "var x = 4f; ^x **= 0.5;", "'**=' can't be used with" )]
    [DataRow( "var x = 4m; ^x **= 0.5;", "'**=' can't be used with" )]
    [DataRow( "var x = 4.0; ^x **= 2m;", "'**=' can't be used with" )]
    [DataRow( "int? x = 4; ^x **= 0.5;", "'**=' can't be used with" )]
    public void Power_ShouldBeRefused_WhenItNeverHasARightNumber( string script, string part )
    {
        var place = script.IndexOf( '^' );
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script.Remove( place, 1 ) ), script );

        StringAssert.Contains( error.Message, part );
        Assert.AreEqual( place + 1, error.Column, error.Message );
    }

    [TestMethod]
    [DataRow( "var a = 100000; a ** 2;", typeof( OverflowException ), "The result of '**' is too large for a 'System.Int32'." )]
    [DataRow( "var n = 31; 2 ** n;", typeof( OverflowException ), "System.Int32" )]
    [DataRow( "int? a = 100000; a ** 2;", typeof( OverflowException ), "System.Int32" )]
    [DataRow( "var a = -100000; a ** 3;", typeof( OverflowException ), "System.Int32" )]
    [DataRow( "var a = 3L; a ** 40;", typeof( OverflowException ), "System.Int64" )]
    [DataRow( "var a = ( uint ) 2; a ** 32;", typeof( OverflowException ), "System.UInt32" )]
    [DataRow( "var a = ( ulong ) 2; a ** 64;", typeof( OverflowException ), "System.UInt64" )]
    [DataRow( "var a = 10m; a ** 29;", typeof( OverflowException ), "System.Decimal" )]
    [DataRow( "var a = -1; 2 ** a;", typeof( ArithmeticException ), "not a whole number" )]
    [DataRow( "var a = -1; 0 ** a;", typeof( DivideByZeroException ), "" )]
    [DataRow( "var a = -1; 0m ** a;", typeof( DivideByZeroException ), "" )]
    [DataRow( "var a = 0.5m; 4 ** a;", typeof( ArithmeticException ), "whole number as the exponent" )]
    [DataRow( "var a = 100000; a **= 2; a;", typeof( OverflowException ), "System.Int32" )]
    [DataRow( "var a = 3L; a **= 40; a;", typeof( OverflowException ), "System.Int64" )]
    [DataRow( "byte a = 16; a **= 2; a;", typeof( OverflowException ), "" )]
    [DataRow( "byte? a = 16; a **= 2; a;", typeof( OverflowException ), "" )]
    [DataRow( "byte a = 16; int? n = 2; a **= n; a;", typeof( OverflowException ), "" )]
    [DataRow( "short a = 200; a **= 2; a;", typeof( OverflowException ), "" )]
    [DataRow( "sbyte a = 2; a **= 7; a;", typeof( OverflowException ), "" )]
    [DataRow( "var a = 'a'; a **= 3; a;", typeof( OverflowException ), "" )]
    [DataRow( "var a = 2; a **= -1; a;", typeof( ArithmeticException ), "not a whole number" )]
    public void Power_ShouldThrow_WhenItHasNoRightNumber( string script, Type expected, string part )
    {
        foreach ( var (name, run) in Compiled( Xs.Parse( script ) ) )
        {
            try
            {
                Assert.Fail( $"{name} gives {run()}" );
            }
            catch ( ArithmeticException exception )
            {
                Assert.AreEqual( expected, exception.GetType(), name );
                StringAssert.Contains( exception.Message, part, name );
            }
        }
    }

    [TestMethod]
    public void Power_ShouldAgreeWithBigInteger()
    {
        long[] values = [0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 11, 15, 16, 100, 127, 128, 255, 256, 1000, 1290, 1291, 1625, 1626, 46340, 46341, 65535, 65536, 2097151, 2097152, int.MaxValue, uint.MaxValue, 3037000499, 3037000500, long.MaxValue];

        AssertType( Compile<int>(), int.MinValue, int.MaxValue );
        AssertType( Compile<uint>(), uint.MinValue, uint.MaxValue );
        AssertType( Compile<long>(), long.MinValue, long.MaxValue );
        AssertType( Compile<ulong>(), ulong.MinValue, ulong.MaxValue );

        static Func<T, int, T> Compile<T>() => Xs.Compile<Func<T, int, T>>( "a ** n;", "a", "n" );

        void AssertType<T>( Func<T, int, T> power, BigInteger min, BigInteger max )
        {
            foreach ( var value in values.SelectMany( value => new BigInteger[] { value, -value } ).Append( min ).Append( max ).Where( value => value >= min && value <= max ) )
            {
                for ( var n = 0; n <= 70; n++ )
                {
                    var expected = BigInteger.Pow( value, n );
                    var left = (T) Convert.ChangeType( decimal.Parse( value.ToString(), CultureInfo.InvariantCulture ), typeof( T ), CultureInfo.InvariantCulture );

                    if ( expected >= min && expected <= max )
                        Assert.AreEqual( expected.ToString(), power( left, n ).ToString(), $"{value} ** {n}" );
                    else
                        Assert.ThrowsExactly<OverflowException>( () => power( left, n ), $"{value} ** {n}" );
                }
            }
        }
    }

    [TestMethod]
    [DataRow( "2 ** 3;", "2 ** 3" )]
    [DataRow( "2 ** 0.5;", " ** 0.5" )]
    [DataRow( "var a = 2; a ** 3 ** a;", "a ** 3 ** a" )]
    public void ToXS_ShouldLeaveOutTheCastThatPowerAdds( string script, string expected ) =>
        StringAssert.Contains( Xs.Parse( script ).ToXS(), expected );

    // A tree from elsewhere can hold a power of two doubles, which is what "**" is for them

    [TestMethod]
    public void ToXS_ShouldWriteThePowerOfAnotherTree()
    {
        var text = Expression.Power( Expression.Constant( 2.0 ), Expression.Constant( 0.5 ) ).ToXS();

        Assert.AreEqual( Math.Sqrt( 2 ), Xs.Compile<Func<double>>( text )(), text );
    }

    private static void AssertResult( string script, object expected )
    {
        foreach ( var (name, run) in Compiled( Xs.Parse( script ) ) )
            Assert.AreEqual( expected, run(), name );

        var written = Xs.Parse( script ).ToXS( new XsVisitorConfig( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] ) );

        foreach ( var (name, run) in Compiled( Xs.Parse( written ) ) )
            Assert.AreEqual( expected, run(), $"{name}, as XS:\n{written}" );
    }

    private static IEnumerable<(string Name, Func<object> Run)> Compiled( Expression tree )
    {
        var lambda = Expression.Lambda<Func<object>>( Expression.Convert( tree, typeof( object ) ) );

        yield return ("System", lambda.Compile());
        yield return ("Interpret", lambda.Compile( preferInterpretation: true ));
        yield return ("Hyperbee", HyperbeeCompiler.Compile( lambda ));
    }
}
