using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// What the Hyperbee compiler has to get right for a script, checked against the .NET compiler.
/// </summary>
[TestClass]
public class CompilerResultTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    // Nothing is less or greater than NaN. Fails with Hyperbee.Expressions.Compiler 1.7.10, which takes
    // the wrong branch.

    [TestMethod]
    [DataRow( "var a = double.NaN; if ( a < 5.0 ) 1; else 2;" )]
    [DataRow( "var a = double.NaN; if ( a > 5.0 ) 1; else 2;" )]
    [DataRow( "var a = 5.0; a < double.NaN ? 1 : 2;" )]
    [DataRow( "var a = float.NaN; a > 5F ? 1 : 2;" )]
    [DataRow( "var a = double.NaN; var n = 2; while ( a < 5.0 ) { n = 1; break; } n;" )]
    [DataRow( "double.NaN switch { < 5.0 => 1, _ => 2 };" )]
    [DataRow( "var a = double.NaN; if ( a is > 5.0 ) 1; else 2;" )]
    [DataRow( "var a = double.NaN; if ( a <= 5.0 || a >= 5.0 || a == a ) 1; else 2;" )]
    [DataRow( "var a = double.NaN; var b = a < 5.0; b ? 1 : 2;" )]
    [DataRow( "var a = double.NaN; if ( !( a < 5.0 ) ) 2; else 1;" )]
    public void NaN_ShouldNotBeLessOrGreater( string script ) => AssertResult( script, 2 );

    // A switch as an operand, before something that jumps

    [TestMethod]
    [DataRow( "var v = 3; 1 + ( v switch { 7 or 7 => 1, 8 => 2, _ => 9 } + try { 5; } catch ( Exception e ) { 6; } );" )]
    [DataRow( "var v = 3; 1 + ( v switch { 7 => throw new Exception(), 8 => 2, _ => 9 } + try { 5; } catch ( Exception e ) { 6; } );" )]
    [DataRow( "var v = 3; 1 + ( ( switch ( v ) { case 7: 1; case 8: 2; default: 9; } ) + try { 5; } catch ( Exception e ) { 6; } );" )]
    [DataRow( "var r = 0; try { r = 1 + ( { throw new Exception(); 7; } switch { 7 => 1, 8 => 2, _ => 9 } + try { 5; } catch ( Exception e ) { 6; } ); } catch { r = 15; } r;" )]
    [DataRow( "var r = 0; try { r = 1 + ( ( switch ( { throw new Exception(); 7; } ) { case 7: 1; default: 9; } ) + try { 5; } catch ( Exception e ) { 6; } ); } catch { r = 15; } r;" )]
    public void Switch_ShouldBeAnOperand( string script ) => AssertResult( script, 15 );

    private static void AssertResult( string script, int expected )
    {
        var hyperbee = HyperbeeCompiler.Compile( Lambda() )();
        var system = Lambda().Compile()();
        var interpreted = Lambda().Compile( preferInterpretation: true )();

        Assert.AreEqual( (expected, expected, expected), (hyperbee, system, interpreted), script );

        Expression<Func<int>> Lambda() => Expression.Lambda<Func<int>>( Xs.Parse( script ) );
    }
}
