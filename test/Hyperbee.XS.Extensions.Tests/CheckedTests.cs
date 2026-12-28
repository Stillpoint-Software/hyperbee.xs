using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class CheckedTests
{
    [TestMethod]
    [DataRow( "checked( int.MaxValue + 1 );", "always too large" )]
    [DataRow( "checked( (byte) 300 );", "always too large" )]
    [DataRow( "checked( 300 as byte );", "always too large" )]
    [DataRow( "checked( -int.MinValue );", "always too large" )]
    [DataRow( "checked { long.MaxValue * 2; }", "always too large" )]
    [DataRow( "checked 5;", "checked( value ) or checked { ... }" )]
    [DataRow( "checked( 5;", "Expected ')'" )]
    public void AMistake_ShouldBeExplained( string script, string expected )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Parse( script ) );
        Assert.Contains( expected, error.Message );
    }

    [TestMethod]
    [DataRow( "var checked = 1; checked + 1;", 2 )]
    [DataRow( "Func<int, int> checked = x => x + 1; checked( 5 );", 6 )]
    [DataRow( "int unchecked( int x ) => x * 2; unchecked( 4 );", 8 )]
    [DataRow( "checked { 5; }", 5 )]
    [DataRow( "var x = checked { var t = 2; t * 3; }; x;", 6 )]
    [DataRow( "var a = int.MaxValue; try { checked( a + 1 ); } catch { } a + 1;", int.MinValue )]
    [DataRow( "var a = int.MaxValue; try { checked( a + ); } catch { } 1;", null )]
    public void AScript_ShouldRun( string script, int? expected )
    {
        if ( expected == null )
        {
            // What a script that doesn't parse leaves behind can't change the next one

            Assert.ThrowsExactly<SyntaxException>( () => Parse( script ) );
            (script, expected) = ("var a = int.MaxValue; a + 1;", int.MinValue);
        }

        Assert.AreEqual( expected, System.Linq.Expressions.Expression.Lambda<Func<int>>( Parse( script ) ).Compile()() );
    }

    [TestMethod]
    public void DeepNesting_ShouldStayChecked()
    {
        var script = $"var a = int.MaxValue; checked( {new string( '(', 40 )}a + 1{new string( ')', 40 )} );";

        Assert.ThrowsExactly<OverflowException>( () => System.Linq.Expressions.Expression.Lambda<Func<int>>( Parse( script ) ).Compile()() );
    }

    [TestMethod]
    public void ToXS_ShouldSayWhatIsChecked()
    {
        Assert.Contains( "checked( a + 1 + unchecked( a * 2 ) )", Parse( "var a = 1; checked( a + 1 + unchecked( a * 2 ) );" ).ToXS() );
    }

    private static System.Linq.Expressions.Expression Parse( string script ) =>
        new XsParser( new XsConfig( TypeResolver.Create( typeof( Enumerable ).Assembly, typeof( object ).Assembly ) ) ).Parse( script );
}
