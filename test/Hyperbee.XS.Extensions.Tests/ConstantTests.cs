using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class ConstantTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "byte b = 200 + 100;" )]
    [DataRow( "byte b = 1 - 2;" )]
    [DataRow( "uint u = 1 - 2;" )]
    [DataRow( "byte b = 1L + 2L;" )]
    [DataRow( "char c = 1 + 2;" )]
    [DataRow( "var x = 1; byte b = x + 2;" )]
    [DataRow( "byte b = 1.0 + 2.0;" )]
    public void ACalculationThatDoesNotFit_ShouldBeRefused( string script )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.Contains( "can't be set to a value of type", error.Message );
    }

    // Without a declared type, a calculation keeps the type that it has, unless the value beside it is unsigned

    [TestMethod]
    [DataRow( "uint u = 5; ( u + ( 1 - 2 ) ).GetType().Name;", "Int64" )]
    [DataRow( "uint u = 5; var x = 2; ( u + ( 1 + x ) ).GetType().Name;", "Int64" )]
    [DataRow( "var c = true; byte b = 5; ( c ? b : 1 + 2 ).GetType().Name;", "Int32" )]
    public void ACalculation_ShouldKeepItsType( string script, string expected )
    {
        Assert.AreEqual( expected, System.Linq.Expressions.Expression.Lambda<Func<string>>( Xs.Parse( script ) ).Compile()() );
    }
}
