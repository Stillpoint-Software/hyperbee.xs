using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class EnumerableExtensionsTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "enumerable { 7; }" )]
    [DataRow( "enumerable { }" )]
    [DataRow( "enumerable { break; }" )]
    [DataRow( "var x = enumerable { 7; }; 1;" )]
    [DataRow( "enumerable { var y = enumerable { yield 1; }; 7; }" )]
    public void Parse_ShouldFail_WithNoYield( string script )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        StringAssert.Contains( error.Message, "An enumerable block needs at least one yield." );
        Assert.IsNotNull( error.Buffer );
    }

    [TestMethod]
    [DataRow( "enumerable { if ( true ) { yield 1; } }" )]
    [DataRow( "enumerable { break; yield 1; }" )]
    [DataRow( "enumerable { while ( true ) { yield 1; break; } }" )]
    [DataRow( "enumerable { try { 7; yield 1; } finally { 8; } }" )]
    public void Parse_ShouldSucceed_WithAYieldAnywhere( string script )
        => Assert.AreEqual( typeof( IEnumerable<int> ), Xs.Parse( script ).Type );

    [TestMethod]
    public void Compile_ShouldSucceed_WithEnumerableBlock()
    {
        var expression = Xs.Parse(
            """
            enumerable {
                yield 1;
                yield 2;
                yield 3;
            }
            """ );

        var lambda = Lambda<Func<IEnumerable<int>>>( expression );

        var compiled = lambda.Compile();
        var result = compiled().ToArray();

        Assert.HasCount( 3, result );
        Assert.AreEqual( 1, result[0] );
        Assert.AreEqual( 2, result[1] );
        Assert.AreEqual( 3, result[2] );
    }

    [TestMethod]
    public void Compile_ShouldSucceed_WithEnumerableBlockBreak()
    {
        var expression = Xs.Parse(
            """
            enumerable {
                yield 1;
                yield 2;
                break;
                yield 3;
            }
            """ );

        var lambda = Lambda<Func<IEnumerable<int>>>( expression );

        var compiled = lambda.Compile();
        var result = compiled().ToArray();

        Assert.HasCount( 2, result );
        Assert.AreEqual( 1, result[0] );
        Assert.AreEqual( 2, result[1] );
    }

    [TestMethod]
    public void Compile_ShouldSucceed_WithComplexEnumerable()
    {
        var expression = Xs.Parse(
            """
            enumerable {
                for( var i = 0; i < 3; i++ )
                {
                    yield i;
                }
            }
            """ );

        var lambda = Lambda<Func<IEnumerable<int>>>( expression );

        var compiled = lambda.Compile();
        var result = compiled().ToArray();

        Assert.HasCount( 3, result );
        Assert.AreEqual( 0, result[0] );
        Assert.AreEqual( 1, result[1] );
        Assert.AreEqual( 2, result[2] );
    }
}
