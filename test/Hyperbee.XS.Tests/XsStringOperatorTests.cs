using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

[TestClass]
public class XsStringOperatorTests
{
    // The test data is read before TestInitializer runs, so this parser has a configuration of its own.
    public static XsParser Xs { get; } = new( new XsConfig( TypeResolver.Create( Assembly.GetExecutingAssembly() ) ) );

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void ToXS_ShouldParseBack_ToTheSameScript( string script ) => AssertParsesBack( Xs.Parse( script ) );

    public static IEnumerable<object[]> Scripts => new[]
    {
        "( 1 + 2 ) * 3;",
        "1 + 2 * 3;",
        "10 - ( 5 - 2 );",
        "10 - 5 - 2;",
        "100 / ( 10 / 5 );",
        "100 / 10 / 5;",
        "17 % ( 5 * 2 );",
        "2 * ( 3 + 4 );",
        "( 1 + 2 ).ToString();",
        "5.ToString();",
        "5L.ToString();",
        "( -5 ).ToString();",
        "-( 1 + 2 );",
        "-( -5 );",
        "var a = 5; -( -a );",
        "var a = 5; 3 - -a;",
        "var a = 5; a - ( a++ );",
        "~( 1 + 2 );",
        "var a = true; !( a && false );",
        "var a = true; !( !a );",
        "var a = true; !a || a;",
        "( true || false ) && false;",
        "true || false && false;",
        "( 1 < 2 ) == ( 3 < 4 );",
        "( 1 == 2 ) == false;",
        "1 << ( 2 + 1 );",
        "( 1 << 2 ) + 1;",
        "( 6 & 3 ) == 2;",
        "6 & 3 | 8 ^ 1;",
        "6 & ( 3 | 8 );",
        "( 6 ^ 3 ) & 5;",
        "2 ** 3 ** 2;",
        "( 2 ** 3 ) ** 2;",
        "2 * 3 ** 2;",
        "( 2 * 3 ) ** 2;",
        "2.5D ** 2D;",
        "var a = 2; a **= 3; a;",
        "var a = 2; var b = 3; a = b = 7; a + b;",
        "var a = 2; ( a = 5 ) + 1;",
        "var s = \"x\"; var n = default( string ); n ?? s ?? \"z\";",
        "var s = \"x\"; var n = default( string ); ( n ?? s ).Length;",
        "var n = default( string ); n ??= \"ab\"; n;",
        "var a = 5; a != 3;",
        "var a = 5; a != 3 && a >= 5 || a <= 1;",
        "1L + 2L;",
        "3000000000L;",
        "-3L;",
        "1.5D + 2D;",
        "1D;",
        "0.1D + 0.2D;",
        "1E+20D;",
        "1.5F;",
        "3F;",
        "2147483647;",
        "'c';",
        "'\\'';",
        "'\\\\';",
        "'\\n';",
        "\"\";",
        "\"\\\"\";",
        "\"a \\\" b\";",
        "\"\\\"quoted\\\"\";",
        "\"line\\nnext\\ttab \\\\ slash\";",
        "\"back\\\\slash\";",
        "\"{brace}\";",
        "5 as long;",
        "( 1 + 2 ) as long;",
        "5 as long + 1L;",
        "( 5 as object ) is int;",
        "( 5 as long ).ToString();",
        "( 5 as object ) as? int;",
        "\"x\" as? string;",
        "!( \"x\" is string );",
        "( () => 7 )();",
        "var f = ( int x ) => x + 1; f( 2 ) * 3;",
        "var f = ( int x ) => ( int y ) => x * y; f( 2 )( 3 );",
        "( if ( true ) { 1; } else { 2; } ) + 5;",
        "( switch ( 1 ) { case 1: 4; default: 5; } ) * 2;",
        "var r = 1; if ( r == 1 ) { r = 2; }; -r;",
        "var a = new int[] { 1, 2 }; ( a[0] + a[1] ) * 2;",
        "var a = new int[3]; a.Length;",
        "var a = new int[3]; a[1] = 4; a[1] + a.Length;",
        "string.Empty;",
        "int.MaxValue;",
        "double.NaN;",
        "Math.Max( 1 + 2, 3 * ( 4 + 5 ) );",
        "var x = 1; ++x + x++;",
        "var x = 5; ( x > 3 ) == true;",
        "?true && !?false;",
        "new List<int>() { 1, 2, 3 }.Count + 1;",
        "var x = 10; x -= 2 + 1; x *= 2; x %= 5; x <<= 2; x >>= 1; x |= 1; x &= 7; x ^= 2; x;"
    }
    .Select( script => new object[] { script } );

    [TestMethod]
    [DynamicData( nameof( Operators ) )]
    public void ToXS_ShouldKeepTheGrouping_OfEveryPairOfOperators( ExpressionType outer )
    {
        // Every operator that fits is tried on each side, in a tree that has no parentheses of its own.
        var tried = 0;

        foreach ( var inner in AllOperators )
        {
            foreach ( var (left, right) in Operands( inner ) )
            {
                foreach ( var other in Values )
                {
                    tried += Try( () => MakeBinary( outer, MakeBinary( inner, left, right ), other ) );
                    tried += Try( () => MakeBinary( outer, other, MakeBinary( inner, left, right ) ) );
                }
            }
        }

        Assert.IsTrue( tried > 0 );

        static int Try( Func<Expression> create )
        {
            Expression expression;

            try
            {
                expression = create();
            }
            catch ( InvalidOperationException )
            {
                return 0; // the types do not fit
            }

            AssertParsesBack( expression );
            return 1;
        }
    }

    [TestMethod]
    [DynamicData( nameof( Operators ) )]
    public void ToXS_ShouldKeepTheGrouping_UnderAUnaryACastAndACall( ExpressionType type )
    {
        foreach ( var (left, right) in Operands( type ) )
        {
            var operation = MakeBinary( type, left, right );

            AssertParsesBack( Call( operation, operation.Type.GetMethod( "ToString", Type.EmptyTypes )! ) );
            AssertParsesBack( Convert( operation, typeof( object ) ) );
            AssertParsesBack( TypeIs( Convert( operation, typeof( object ) ), typeof( int ) ) );

            if ( operation.Type == typeof( bool ) )
                AssertParsesBack( Not( operation ) );

            if ( operation.Type == typeof( int ) || operation.Type == typeof( double ) )
                AssertParsesBack( Negate( operation ) );
        }
    }

    private static readonly ExpressionType[] AllOperators =
    [
        ExpressionType.Power, ExpressionType.Multiply, ExpressionType.Divide, ExpressionType.Modulo,
        ExpressionType.Add, ExpressionType.Subtract, ExpressionType.LeftShift, ExpressionType.RightShift,
        ExpressionType.LessThan, ExpressionType.LessThanOrEqual, ExpressionType.GreaterThan,
        ExpressionType.GreaterThanOrEqual, ExpressionType.Equal, ExpressionType.NotEqual, ExpressionType.And,
        ExpressionType.ExclusiveOr, ExpressionType.Or, ExpressionType.AndAlso, ExpressionType.OrElse
    ];

    public static IEnumerable<object[]> Operators => AllOperators.Select( type => new object[] { type } );

    private static readonly Expression[] Values = [Constant( 3 ), Constant( true ), Constant( 1.5D )];

    private static IEnumerable<(Expression Left, Expression Right)> Operands( ExpressionType type )
    {
        return type switch
        {
            ExpressionType.Power => [(Constant( 2D ), Constant( 3D ))],
            ExpressionType.AndAlso or ExpressionType.OrElse => [(Constant( false ), Constant( true ))],
            ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr or ExpressionType.Equal or ExpressionType.NotEqual =>
                [(Constant( 6 ), Constant( 3 )), (Constant( true ), Constant( false ))],
            ExpressionType.LeftShift or ExpressionType.RightShift => [(Constant( 9 ), Constant( 1 ))],
            _ => [(Constant( 7 ), Constant( 2 )), (Constant( 7.5D ), Constant( 2D ))]
        };
    }

    [TestMethod]
    [DynamicData( nameof( Constants ) )]
    public void ToXS_ShouldKeepTheValueAndTypeOfAConstant( object value )
    {
        AssertParsesBack( Constant( value ) );
        AssertParsesBack( Call( Constant( value ), value.GetType().GetMethod( "ToString", Type.EmptyTypes )! ) );
    }

    public static IEnumerable<object[]> Constants => new object[]
    {
        0, -5, int.MaxValue, int.MinValue, 7L, -7L, long.MaxValue, long.MinValue,
        1F, -1.5F, float.MaxValue, float.Epsilon, float.NaN, float.PositiveInfinity, float.NegativeInfinity,
        2D, -0.1D, double.MaxValue, double.Epsilon, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
        (byte) 200, (sbyte) -5, (sbyte) 5, (short) -300, (short) 300, (ushort) 60000, 4000000000U, 5UL, ulong.MaxValue,
        12.50M, 5M, 0M, -1.5M, 0.0000000000000000000000000001M, decimal.MaxValue, decimal.MinValue,
        DayOfWeek.Friday, (DayOfWeek) 42, (DayOfWeek) (-1), Permissions.Read, Permissions.Read | Permissions.Write,
        SmallEnum.One, (SmallEnum) 200, BigEnum.Top, (BigEnum) (ulong.MaxValue - 1),
        new DateTime( 2026, 12, 22 ), new DateTime( 2026, 12, 22, 13, 4, 5 ),
        new DateTime( 2026, 12, 22, 0, 0, 0, DateTimeKind.Utc ), new DateTime( 2026, 12, 22, 13, 4, 5, DateTimeKind.Local ),
        new DateTime( 2026, 12, 22, 13, 4, 5 ).AddTicks( 1 ), new DateTime( 639177984000000001L, DateTimeKind.Utc ),
        DateTime.MinValue, DateTime.MaxValue,
        new DateTimeOffset( 2026, 12, 22, 13, 4, 5, TimeSpan.FromHours( -5.5 ) ),
        new DateTimeOffset( 639177984000000001L, TimeSpan.FromHours( 2 ) ),
        TimeSpan.Zero, new TimeSpan( 3, 4, 5, 6 ), new TimeSpan( -1, -2, -3 ), new TimeSpan( 5L ), new TimeSpan( -5L ),
        TimeSpan.MaxValue, TimeSpan.MinValue,
        new DateOnly( 2026, 12, 22 ), new TimeOnly( 13, 4, 5 ), new TimeOnly( 5L ),
        true, 'x', '"', '\'', '\\', '\n', '\t', '\0', '\u0001',
        "", " ", "text", "it's", "\"", "\"both\"", "a\\nb", "\r\n\t\0\u0001", "{x}", "\"\"\""
    }
    .Select( value => new[] { value } );

    [TestMethod]
    public void ToXS_ShouldWriteNumbersTheSameWay_InEveryCulture()
    {
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo( "de-DE" );
            AssertParsesBack( Add( Constant( 1.5D ), Constant( 2.25D ) ) );
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [TestMethod]
    public void ToXS_ShouldNotJoinAStatement_ToTheOneBeforeIt()
    {
        var x = Variable( typeof( int ), "x" );

        AssertParsesBack( Block( [x],
            Assign( x, Constant( 2 ) ),
            IfThen( Equal( x, Constant( 2 ) ), Assign( x, Constant( 3 ) ) ),
            Multiply( Add( x, Constant( 1 ) ), Constant( 3 ) ) ) );

        AssertParsesBack( Block( [x],
            Assign( x, Constant( 2 ) ),
            IfThenElse( Equal( x, Constant( 2 ) ), Assign( x, Constant( 3 ) ), Assign( x, Constant( 4 ) ) ),
            Negate( x ) ) );
    }

    [TestMethod]
    public void ToXS_ShouldWriteCheckedAndArrayOperators()
    {
        var array = NewArrayInit( typeof( int ), Constant( 4 ), Constant( 5 ) );

        AssertParsesBack( MultiplyChecked( AddChecked( Constant( 1 ), Constant( 2 ) ), SubtractChecked( Constant( 9 ), Constant( 4 ) ) ) );
        AssertParsesBack( NegateChecked( Add( Constant( 1 ), Constant( 2 ) ) ) );
        AssertParsesBack( Add( ArrayIndex( array, Constant( 1 ) ), ArrayLength( array ) ) );
    }

    [TestMethod]
    public void ToXS_ShouldKeepTheGrouping_OfABlockWithOneExpression()
    {
        AssertParsesBack( Multiply( Block( Add( Constant( 1 ), Constant( 2 ) ) ), Constant( 3 ) ) );
    }

    [TestMethod]
    public void ToXS_ShouldWriteNullAndArraySizes()
    {
        AssertParsesBack( Xs.Parse( "null == null;" ) );
        AssertParsesBack( Xs.Parse( "var a = new int[2, 3]; a.Length;" ) );
    }

    [TestMethod]
    public void ToXS_ShouldAddNoParentheses_WhenNoneAreNeeded()
    {
        Assert.AreEqual( "1 + 2 * 3;\n", Add( Constant( 1 ), Multiply( Constant( 2 ), Constant( 3 ) ) ).ToXS() );
        Assert.AreEqual( "(1 + 2) * 3;\n", Multiply( Add( Constant( 1 ), Constant( 2 ) ), Constant( 3 ) ).ToXS() );
        Assert.AreEqual( "10 - 5 - 2;\n", Subtract( Subtract( Constant( 10 ), Constant( 5 ) ), Constant( 2 ) ).ToXS() );
    }

    private static void AssertParsesBack( Expression expression )
    {
        var xs = expression.ToXS();
        Expression parsed;

        try
        {
            parsed = Xs.Parse( xs );
        }
        catch ( Exception ex )
        {
            throw new AssertFailedException( $"Does not parse: {xs}", ex );
        }

        Assert.AreEqual( expression.Type, parsed.Type, xs );
        var (expected, actual) = (Run( expression ), Run( parsed ));

        Assert.AreEqual( expected, actual, xs );

        // Equality leaves out the kind of a date, the offset of a time and the zeros of a decimal.
        Assert.AreEqual( Exact( expected ), Exact( actual ), xs );

        static string Exact( object value ) => value switch
        {
            DateTime date => date.ToString( "O", CultureInfo.InvariantCulture ) + date.Kind,
            DateTimeOffset date => date.ToString( "O", CultureInfo.InvariantCulture ),
            _ => System.Convert.ToString( value, CultureInfo.InvariantCulture )
        };

        static object Run( Expression expression ) => Lambda<Func<object>>( Convert( expression, typeof( object ) ) ).Compile( preferInterpretation: true )();
    }

    [TestMethod]
    public void ToXS_ShouldWriteReadableConstants()
    {
        Assert.AreEqual( "12.50M;\n", Constant( 12.50M ).ToXS() );
        Assert.AreEqual( "DayOfWeek.Friday;\n", Constant( DayOfWeek.Friday ).ToXS() );
        Assert.AreEqual( "3 as Permissions;\n", Constant( Permissions.Read | Permissions.Write ).ToXS() );
        Assert.AreEqual( "new DateTime( 2026, 12, 22 );\n", Constant( new DateTime( 2026, 12, 22 ) ).ToXS() );
    }

    [TestMethod]
    public void ToXS_ShouldKeepAnEnumADateAndADecimal_InsideAnExpression()
    {
        AssertParsesBack( Equal( Constant( DayOfWeek.Friday ), Constant( (DayOfWeek) 42 ) ) );
        AssertParsesBack( Property( Constant( new DateTime( 2026, 12, 22 ) ), nameof( DateTime.DayOfWeek ) ) );
        AssertParsesBack( Subtract( Constant( new DateTime( 2026, 12, 22 ) ), Constant( new TimeSpan( 5L ) ) ) );
        AssertParsesBack( Multiply( Add( Constant( 1.10M ), Constant( 2M ) ), Constant( -3M ) ) );
    }
}

[Flags]
public enum Permissions
{
    None = 0,
    Read = 1,
    Write = 2
}

public enum SmallEnum : byte
{
    One = 1
}

public enum BigEnum : ulong
{
    Top = ulong.MaxValue
}
