using System.Linq.Expressions;
using FastExpressionCompiler;

using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

[TestClass]
public class XsParserLiteralTests
{
    public static XsParser Xs { get; } = new();

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithStringLiteralDefault( CompilerType compiler )
    {
        var expression = Xs.Parse( "\"Some String\";" );

        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( "Some String", result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithCharLiteralDefault( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 'c';" );
        var lambda = Lambda<Func<char>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 'c', result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithIntegerLiteralDefault( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 12345;" );
        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 12345, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithIntegerLiteral( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 12345N;" );
        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 12345, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithLongLiteral( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 12345L;" );
        var lambda = Lambda<Func<long>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 12345L, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithFloatLiteral( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 123.45F;" );
        var lambda = Lambda<Func<float>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 123.45F, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithDoubleLiteral( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 123.45D;" );
        var lambda = Lambda<Func<double>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 123.45D, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithDoubleLiteralResult( CompilerType compiler )
    {
        var expression = Xs.Parse( "123.45D;" );
        var lambda = Lambda<Func<double>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 123.45D, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithLiteralMethodCallChaining( CompilerType compiler )
    {
        var expression = Xs.Parse( "123.45D.ToString();" );
        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( "123.45", result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithLiteralGroupingMethodCallChaining( CompilerType compiler )
    {
        var expression = Xs.Parse( "(123.45D + 7D).ToString();" );
        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( "130.45", result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithLongAsForcedInt( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 12345L as int;" );
        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 12345, result );
    }

    [TestMethod]
    //[DataRow( CompilerType.Fast )]  // Issue: https://github.com/dadhi/FastExpressionCompiler/pull/456
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithLongAsLong( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 12345L as? long;" );
        var lambda = Lambda<Func<long?>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 12345, result );
    }

    [TestMethod]
    //[DataRow( CompilerType.Fast )]  // Issue: https://github.com/dadhi/FastExpressionCompiler/pull/456
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithLongAsInt( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 12345L as? int;" );
        var lambda = Lambda<Func<int?>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.IsNull( result );
    }

    [TestMethod]
    //[DataRow( CompilerType.Fast )]  // Issue: https://github.com/dadhi/FastExpressionCompiler/pull/456
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithLongAsIntFallback( CompilerType compiler )
    {
        var expression = Xs.Parse( "var x = 12345L as? int ?? 10;" );
        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 10, result );
    }

    [TestMethod]
    //[DataRow( CompilerType.Fast )]  // Issue: https://github.com/dadhi/FastExpressionCompiler/pull/456
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithLongIsLong( CompilerType compiler )
    {
        var expression = Xs.Parse( "12345L is long;" );
        var lambda = Lambda<Func<bool>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.IsTrue( result );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldFail_WithUnclosedString( CompilerType compiler )
    {
        var ex = Assert.Throws<SyntaxException>( () =>
        {
            Xs.Parse(
                """
                var x = "Hello;
                x;
                """ );
        } );
        Console.WriteLine( ex.Message );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldFail_WithUnclosedParenthesis( CompilerType compiler )
    {
        var ex = Assert.Throws<SyntaxException>( () =>
        {
            Xs.Parse(
                """
                var x = (5 + 10;
                x;
                """ );
        } );
        Console.WriteLine( ex.Message );
    }

    [TestMethod]
    [DataRow( CompilerType.Fast )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldFail_WithInvalidCharacter( CompilerType compiler )
    {
        var ex = Assert.Throws<SyntaxException>( () =>
        {
            Xs.Parse(
                """
                var x = 5 @ 10;
                x;
                """ );
        } );
        Console.WriteLine( ex.Message );
    }

    [TestMethod]
    [DynamicData( nameof( Decimals ) )]
    public void Parse_ShouldSucceed_WithDecimalLiteral( CompilerType compiler, string script, string expected )
    {
        var function = Lambda<Func<decimal>>( Xs.Parse( script ) ).Compile( compiler );

        // The text shows the trailing zeros, which a comparison of the values would not.
        Assert.AreEqual( expected, function().ToString( System.Globalization.CultureInfo.InvariantCulture ) );
    }

    public static IEnumerable<object[]> Decimals =>
        from compiler in new[] { CompilerType.Fast, CompilerType.System, CompilerType.Interpret }
        from test in new (string Script, string Expected)[]
        {
            ("12.50M;", "12.50"),
            ("12.50m;", "12.50"),
            ("5M;", "5"),
            ("0M;", "0"),
            ("-1.5M;", "-1.5"),
            ("1e3M;", "1000"),
            ("79228162514264337593543950335M;", "79228162514264337593543950335"),
            ("0.0000000000000000000000000001M;", "0.0000000000000000000000000001"),
            ("0.1M + 0.2M;", "0.3"),
            ("var price = 12.50M; price * 3M;", "37.50"),
            ("var price = 12.50M; price -= 2.25M; price;", "10.25"),
            ("var total = 0M; if ( 1.5M > 1.25M ) { total = 1.5M; } total;", "1.5"),
            ("Math.Round( 2.345M, 2 );", "2.34"),
            ("var half = ( decimal x ) => x / 2M; half( 5M );", "2.5")
        }
        select new object[] { compiler, test.Script, test.Expected };

    [TestMethod]
    [DataRow( "1.5M" )]
    [DataRow( "1.5D" )]
    [DataRow( "1.5F" )]
    [DataRow( "15L" )]
    [DataRow( "15" )]
    public void Parse_ShouldKeepTheTypeOfEachNumberSuffix( string literal )
    {
        var expected = literal[^1] switch
        {
            'M' => typeof( decimal ),
            'D' => typeof( double ),
            'F' => typeof( float ),
            'L' => typeof( long ),
            _ => typeof( int )
        };

        Assert.AreEqual( expected, Xs.Parse( literal + ";" ).Type );
    }

    [TestMethod]
    public void ToExpressionString_ShouldWriteADecimal()
    {
        StringAssert.Contains( ExpressionWriterExtensions.ToExpressionString( Xs.Parse( "12.50M;" ) ), "12.50M" );
    }
}
