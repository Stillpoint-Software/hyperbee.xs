using System.Linq.Expressions;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

[TestClass]
public class XsStringTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    public void ToXS_ShouldCreate_NestedLambdas()
    {
        var script = """
            var x = 2;
            var y = 3;
            var calc = (int a, int b) => {
                return () => a * b;
            };
            calc( x, y )();
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_Loops()
    {
        var script = """
            var l = 0;
            loop
            {
                l++; 
                if( l == 42 )
                {
                    break;
                }
            }
            l;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_Switch()
    {
        var script = """
            var x = 2;
            var result = 0;
            switch (x)
            {
                case 1:
                    result = 1;
                    goto here;
                case 2:
                    result = 2;
                    goto here;
                default:
                    result = -1;
                    goto here;
            }
            here:
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    [DataRow( "try { 1; } catch ( Exception e ) when ( e.Message == \"a\" ) { 2; }", "catch (Exception e) when (" )]
    [DataRow( "try { 1; } catch ( Exception ) when ( true ) { 2; }", "catch (Exception) when (true)" )]
    [DataRow( "try { 1; } catch when ( true ) { 2; }", "catch (Exception) when (true)" )]
    [DataRow( "try { 1; } catch { 2; }", "catch (Exception)" )]
    public void ToXS_ShouldWriteACatchFilter( string script, string expected )
    {
        var text = Xs.Parse( script ).ToXS();

        Assert.Contains( expected, text );
        Assert.AreEqual( text, Xs.Parse( text ).ToXS() );
    }

    [TestMethod]
    public void ToXS_ShouldWriteACatchFilter_InAnExpression()
    {
        // Leaving the filter out would write a clause that catches more than this one does

        var filtered = TryCatch( Call( typeof( int ), "Parse", null, Constant( "a" ) ), Catch( typeof( Exception ), Constant( 2 ), Constant( false ) ), Catch( typeof( Exception ), Constant( 40 ) ) );
        var text = Block( Add( Constant( 2 ), filtered ) ).ToXS();

        Assert.AreEqual( 42, Lambda<Func<int>>( Xs.Parse( text ) ).Compile()(), text );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_TryCatch()
    {
        var script = """
            var result = 0;
            try
            {
                var x = 1 / 0;
            }
            catch (Exception)
            {
                result = -1;
            }
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_Conditional()
    {
        var script = """
            var x = 5;
            var result = if( x == 5 )
            {   
                1;
            }
            else
            {
                2;
            };
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_Goto()
    {
        var script = """
            var result = 0;
            goto Label;
            result = 1;
            Label:
            result = 2;
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_Return()
    {
        var script = """
            var result = 0;
            return 42;
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_InstanceAndSetProperty()
    {
        var script = """
            var instance = new TestClass(0);
            instance.PropertyValue = 10;
            instance.PropertyValue;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_ArrayInitialization()
    {
        var script = """
            var a = new int[] { 1, 2, 3, 4, 5 };
            a[2];
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_ListInitialization()
    {
        var script = """
            var l = new List<int>() { 1, 2, 3, 4, 5 };
            l[2];
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_CallMethod()
    {
        var script = """
            var instance = new TestClass(5);
            instance.MethodValue();
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_GetIndexer()
    {
        var script = """
            var instance = new TestClass(0);
            instance[5];
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_SetIndexer()
    {
        var script = """
            var instance = new TestClass(0);
            instance[5] = 10;
            instance[5];
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_CallStaticMethod()
    {
        var script = """
            TestClass.StaticAddNumbers(3, 4);
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_IsTrueAndIsFalse()
    {
        var script = """
            var x = ?true;
            var y = !?false;
            x && y;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_TypeAs()
    {
        var script = """
            var obj = "test";
            var result = obj as? string;
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_Convert()
    {
        var script = """
            var obj = "test";
            var result = obj as string;
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_TypeIs()
    {
        var script = """
            var obj = "test";
            var result = obj is string;
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_CoalesceAssign()
    {
        var script = """
            var x = "hello";
            var result = default(string);
            result ??= x;
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_PowerAssign()
    {
        var script = """
            var x = 5;
            var result = 2;
            result **= x;
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_MathOperations()
    {
        var script = """
            var x = 5;
            var y = 10;
            var result = x + y * 2 - (x / y);
            result;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    [TestMethod]
    public void ToXS_ShouldCreate_AssignmentOperations()
    {
        var script = """
            var x = 5;
            x += 10;
            x -= 3;
            x *= 2;
            x /= 4;
            x;
            """;

        var expression = Xs.Parse( script );
        var xs = expression.ToXS();

        AssertXsScript( expression, xs );
    }

    // Writing a script and parsing it again gives the same script

    [TestMethod]
    [DynamicData( nameof( Statements ) )]
    public void ToXS_ShouldParseBack_ToTheSameScript( string script, int expected )
    {
        var expression = Xs.Parse( script );
        var xs = expression.ToXS();
        var parsed = Xs.Parse( xs );

        Assert.AreEqual( expected, Lambda<Func<int>>( expression ).Compile()(), script );
        Assert.AreEqual( expected, Lambda<Func<int>>( parsed ).Compile()(), xs );
        Assert.AreEqual( xs, parsed.ToXS() );
    }

    public static IEnumerable<object[]> Statements =>
        new (string Script, int Expected)[]
        {
            ("var x = 5; switch ( x ) { case 5: 7; default: 8; }", 7),
            ("var x = 5; var r = switch ( x ) { case 5: 7; case 6: 9; default: 8; }; r;", 7),
            ("var x = 5; var r = 0; switch ( x ) { case 5: r = 7; default: r = 8; } r;", 7),
            ("var x = 5; var r = 0; switch ( x ) { case 1: r = 1; r = 2; case 5: r = 7; r = r + 1; default: r = 8; r = 9; } r;", 8),
            ("var x = 5; var r = 0; switch ( x ) { case 5: if ( x == 5 ) { r = 7; } default: r = 8; } r;", 7),
            ("var x = 5; var r = 0; switch ( x ) { case 5: switch ( x ) { case 5: r = 7; default: r = 1; } default: r = 8; } r;", 7),
            ("var x = 5; var r = 0; switch ( x ) { case 5: try { r = 7; } catch ( Exception e ) { r = 1; } default: r = 8; } r;", 7),
            ("var x = 5; switch ( x ) { case 5: { default( int ); } default: 8; }", 0),
            ("var x = 5; try { x + 2; } catch ( Exception e ) { 3; }", 7),
            ("var x = 5; var r = try { x + 2; } catch ( Exception e ) { 3; }; r;", 7),
            ("var r = 0; try { r = 1; } catch ( Exception ) { r = 3; } r;", 1),
            ("var r = 0; try { r = 1; r = 2; } catch ( Exception e ) { r = 3; r = 4; } r;", 2),
            ("var r = 0; try { r = 1; } finally { r = r + 10; } r;", 11),
            ("var r = 0; try { r = 1; } finally { r = r + 10; r = r + 1; } r;", 12),
            ("var r = 0; try { r = 1; } catch ( ArgumentException a ) { r = 2; } catch ( Exception e ) { r = 3; } finally { r = r + 10; } r;", 11),
            ("var r = 0; try { try { r = 1; } finally { r = r + 1; } } catch ( Exception e ) { r = 3; } r;", 2),
            ("var r = 0; try { switch ( r ) { case 0: r = 5; default: r = 6; } } catch ( Exception e ) { r = 3; } r;", 5),
            ("var r = 0; try { throw new Exception( \"x\" ); } catch ( Exception e ) { r = 3; } r;", 3),
            ("var r = 0; try { r = 1; throw new Exception( \"x\" ); } catch ( Exception e ) { r = r + 3; } finally { r = r + 10; } r;", 14),
            ("var r = 0; try { if ( r == 0 ) { throw new Exception( \"x\" ); } } catch ( Exception e ) { r = e.Message.Length; } r;", 1),
            ("var r = 0; try { try { throw new Exception( \"x\" ); } catch ( Exception e ) { throw; } } catch ( Exception e ) { r = 4; } r;", 4),
            ("var r = 0; if ( r == 1 ) { r = 4; r = 1; } else { r = 5; r = 7; } r;", 7),
            ("var r = 0; if ( r == 1 ) { r = 4; } else if ( r == 0 ) { r = 6; } else { r = 5; } r;", 6),
            ("var r = 0; if ( r == 0 ) { try { r = 1; } finally { r = 2; } } r;", 2),
            ("var r = 0; if ( r == 0 ) { switch ( r ) { case 0: r = 5; default: r = 6; } } else { r = 1; } r;", 5),
            ("var a = 1; var b = 2; var r = 0; if ( a == 1 ) { if ( b == 1 ) { r = 1; } } else { r = 2; } r;", 0),
            ("var r = 0; loop { r++; if ( r == 4 ) { break; } else { continue; } } r;", 4),
            ("var r = 0; loop { try { r++; if ( r == 4 ) { break; } } finally { r = r + 0; } } r;", 4),
            ("var f = ( int a ) => { switch ( a ) { case 1: 10; default: 20; } }; f( 1 );", 10),
            ("var f = ( int a ) => { try { a + 1; } catch ( Exception e ) { 0; } }; f( 1 );", 2),
            ("var n = new int[] { 1, 2, 3 }.Length; n;", 3)
        }
        .Select( test => new object[] { test.Script, test.Expected } );

    private void AssertXsScript( Expression expression, string xs )
    {
        var code = expression.ToExpressionString();
        var xsExpression = Xs.Parse( xs );
        var xsCode = xsExpression.ToExpressionString();

        Assert.AreEqual( code, xsCode );
    }

}
