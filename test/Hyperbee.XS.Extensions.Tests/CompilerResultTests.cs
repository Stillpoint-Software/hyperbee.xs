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

    // Nothing is less or greater than NaN. Hyperbee.Expressions.Compiler 1.7.10 took the wrong branch.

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

    // A parameter is not the variable of the same name around it. Compiler 1.7.10 read the outer one when
    // both were the same object, so a script has to make a new one each time.

    [TestMethod]
    [DataRow( "Func<int, Func<int, int>> f = a => { Func<int, int> g = b => a * 10 + b; return g; }; f( 4 )( 2 );" )]
    [DataRow( "int F( int n ) { Func<int, int> g = m => n * 10 + m; return g( 2 ); } F( 4 );" )]
    [DataRow( "int F( int n ) => n < 1 ? 42 : new[] { n }.Sum( m => F( n - 1 ) ); F( 3 );" )]
    [DataRow( "var fs = new List<Func<int, int>>(); foreach ( var i in new[] { 4, 5 } ) { fs.Add( n => i * 10 + n ); } fs[0]( 2 );" )]
    [DataRow( "Func<int, int> f = n => n + 1; Predicate<int> p = n => f( n ) == 42; p( 41 ) ? f( 41 ) : 0;" )]
    public void Parameter_ShouldNotBeAnOuterVariable( string script )
    {
        AssertResult( script, 42 );

        var declared = new Declarations();
        declared.Visit( Xs.Parse( script ) );

        Assert.IsTrue( declared.Count > 1 );
        Assert.IsEmpty( declared.Twice, script );
    }

    private sealed class Declarations : ExpressionVisitor
    {
        private readonly HashSet<ParameterExpression> _around = [];

        public int Count { get; private set; }
        public List<string> Twice { get; } = [];

        protected override Expression VisitLambda<T>( Expression<T> node ) => Within( node.Parameters, () => base.VisitLambda( node ) );

        protected override Expression VisitBlock( BlockExpression node ) => Within( node.Variables, () => base.VisitBlock( node ) );

        private Expression Within( IEnumerable<ParameterExpression> variables, Func<Expression> visit )
        {
            var added = new List<ParameterExpression>();

            foreach ( var variable in variables )
            {
                Count++;

                if ( _around.Add( variable ) )
                    added.Add( variable );
                else
                    Twice.Add( variable.Name );
            }

            var result = visit();
            _around.ExceptWith( added );
            return result;
        }
    }

    private static void AssertResult( string script, int expected )
    {
        var hyperbee = HyperbeeCompiler.Compile( Lambda() )();
        var system = Lambda().Compile()();
        var interpreted = Lambda().Compile( preferInterpretation: true )();

        Assert.AreEqual( (expected, expected, expected), (hyperbee, system, interpreted), script );

        Expression<Func<int>> Lambda() => Expression.Lambda<Func<int>>( Xs.Parse( script ) );
    }
}
