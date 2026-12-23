using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

[TestClass]
public class XsParserRawStringTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithRawStringLiteral( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """"
            var x = """Raw string with "With Quotes".""";
            x;
            """" );

        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( "Raw string with \"With Quotes\".", result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithSingleRawString( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """"
            var x = """!""";
            x;
            """" );

        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( "!", result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Parse_ShouldSucceed_WithRawStringWithRawString( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """"""
            var x = """"Raw string with """With Raw String"""."""";
            x;
            """""" );

        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( """"Raw string with """With Raw String"""."""", result );
    }

    [TestMethod]
    [DataRow( "\"\"\"a\"\"\";", "a" )]
    [DataRow( "\"\"\"abc\"\"\";", "abc" )]
    [DataRow( "\"\"\"abc\"\"\" ;", "abc" )]
    [DataRow( "var x = \"\"\"a\"\"\";x;", "a" )]
    [DataRow( "\"\"\"\"a\"\"\"b\"\"\"\";", "a\"\"\"b" )]
    public void Parse_ShouldSucceed_WithShortOrTightRawString( string script, string expected )
    {
        var expression = Xs.Parse( script );

        var function = Lambda<Func<string>>( expression ).Compile();

        Assert.AreEqual( expected, function() );
    }
}
