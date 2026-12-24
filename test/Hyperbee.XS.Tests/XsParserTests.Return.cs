using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

[TestClass]
public class XsParserReturnTests
{
    public static XsParser Xs { get; } = new();

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithVoidReturn( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 10;
            if (true)
            {
                return;
            }
            return;
            """ );

        var lambda = Lambda<Action>( expression );

        var function = lambda.Compile( compiler );
        function(); // No exceptions should be thrown
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithIntReturn( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 10;
            if (true)
            {
                return 42;
            }
            10; // This is the last evaluated expression
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldFail_WithVoidAndIntReturnTypeMismatch( CompilerType compiler )
    {
        try
        {
            Xs.Parse(
                """
                var x = 10;
                if (true)
                {
                    return;
                }
                x = 20; // Type mismatch: void return and int assignment
                """ );

            Assert.Fail( "Expected an exception for mismatched return types." );
        }
        catch ( InvalidOperationException ex )
        {
            StringAssert.Contains( ex.Message, "Mismatched return types" );
        }
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldFail_WithMixedReturnTypes( CompilerType compiler )
    {
        try
        {
            Xs.Parse(
                """
                var x = 10;
                if (true)
                {
                    return 42;
                }
                return; // Mismatched: void vs int
                """ );

            Assert.Fail( "Expected an exception for mismatched return types." );
        }
        catch ( InvalidOperationException ex )
        {
            StringAssert.Contains( ex.Message, "Mismatched return types" );
        }
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithMatchingNestedReturns( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 10;
            if (true)
            {
                if (false)
                {
                    return 100;
                }
                return 42;
            }
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithReturnInLoop( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var result = 0;
            loop
            {
                result = 10;
                return 42;
            }
            return result;
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithReturnInSwitch( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 3;
            switch (x)
            {
                case 1:
                    return 10;
                case 3:
                    return 42;
                default:
                    return 0;
            }
            return x;
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithVoidReturnInSwitch( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 3;
            switch (x)
            {
                case 1:
                    return;
                case 3:
                    return;
                default:
                    return;
            }
            return;
            """ );

        var lambda = Lambda<Action>( expression );

        var function = lambda.Compile( compiler );
        function(); // No exceptions should be thrown
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithReturnAsOnlyStatement( CompilerType compiler )
    {
        var expression = Xs.Parse( "return 5;" );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 5, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithVoidReturnAsOnlyStatement( CompilerType compiler )
    {
        var expression = Xs.Parse( "return;" );

        var lambda = Lambda<Action>( expression );

        var function = lambda.Compile( compiler );
        function();
    }

    // The final value, when a return is not reached

    [TestMethod]
    [DynamicData( nameof( FinalValues ) )]
    public void Compile_ShouldGiveTheFinalValue_WhenNoReturnIsReached( CompilerType compiler, string script, int expected )
    {
        Assert.AreEqual( expected, Lambda<Func<int>>( Xs.Parse( script ) ).Compile( compiler )() );
    }

    [TestMethod]
    [DynamicData( nameof( FinalValues ) )]
    public void Compile_ShouldGiveTheFinalValue_InALambda( CompilerType compiler, string script, int expected )
    {
        Assert.AreEqual( expected, Lambda<Func<int>>( Xs.Parse( $"var run = () => {{ {script} }}; run();" ) ).Compile( compiler )() );
    }

    [TestMethod]
    [DynamicData( nameof( FinalValues ) )]
    public void ToXS_ShouldKeepTheFinalValue( CompilerType compiler, string script, int expected )
    {
        var text = Xs.Parse( script ).ToXS();

        Assert.AreEqual( expected, Lambda<Func<int>>( Xs.Parse( text ) ).Compile( compiler )(), text );
    }

    public static IEnumerable<object[]> FinalValues =>
        from compiler in new[] { CompilerType.Hyperbee, CompilerType.System, CompilerType.Interpret }
        from test in new (string Script, int Expected)[]
        {
            ("if ( false ) { return 1; } 5;", 5),
            ("if ( true ) { return 1; } 5;", 1),
            ("var x = 5; if ( x == 1 ) { return 1; } x;", 5),
            ("var x = 5; if ( x == 1 ) { return 1; } x = x + 1;", 6),
            ("var x = 5; if ( x == 1 ) { return 1; } if ( x == 5 ) { 7; } else { 8; }", 7),
            ("var x = 5; if ( x == 1 ) { return 1; } if ( x == 5 ) { return 7; } else { 8; }", 7),
            ("var x = 5; if ( x == 1 ) { return 1; } if ( x == 4 ) { return 7; } else { 8; }", 8),
            ("var x = 5; if ( x == 1 ) { return 1; } if ( x == 5 ) { return 7; } else { return 8; }", 7),
            ("var x = 5; if ( x == 1 ) { return 1; } switch ( x ) { case 5: 7; default: 8; }", 7),
            ("var x = 5; if ( x == 1 ) { return 1; } try { x + 2; } catch ( Exception e ) { return 3; }", 7),
            ("if ( false ) { return 1; } default( int );", 0),
            ("if ( false ) { return 1; } return 5;", 5)
        }
        select new object[] { compiler, test.Script, test.Expected };

    [TestMethod]
    public void Compile_ShouldGiveTheFinalValue_WhenItIsAReference()
    {
        Assert.AreEqual( "end", Lambda<Func<string>>( Xs.Parse( "if ( false ) { return \"early\"; } \"end\";" ) ).Compile()() );
    }

    [TestMethod]
    public void Compile_ShouldFail_WhenALambdasFinalValueHasAnotherType()
    {
        var ex = Assert.Throws<InvalidOperationException>( () => Xs.Parse( "var run = () => { if ( false ) { return 1; } \"text\"; }; run();" ) );

        StringAssert.Contains( ex.Message, "Mismatched return types" );
    }
}
