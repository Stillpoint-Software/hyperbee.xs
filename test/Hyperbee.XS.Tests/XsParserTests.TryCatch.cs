using System.Linq.Expressions;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

[TestClass]
public class XsParserTryCatchTests
{
    public static XsParser Xs { get; } = new();

    [TestMethod]
    [DataRow( "var elsewhere = 1; if ( true ) { 1; } elsewhere = 5; elsewhere;" )]
    [DataRow( "var else1 = 1; if ( false ) { 1; } else1 = 5; else1;" )]
    [DataRow( "var finallyDone = 1; try { 1; } catch ( Exception ) { 2; } finallyDone = 5; finallyDone;" )]
    [DataRow( "var catcher = 1; try { 1; } catch ( Exception ) { 2; } catcher = 5; catcher;" )]
    [DataRow( "var catch_ = 1; try { 1; } finally { 2; } catch_ = 5; catch_;" )]
    [DataRow( "var r = 0; if ( false ) { 1; } else{ r = 5; } r;" )]
    [DataRow( "var r = 0; try{ throw new Exception(); }catch( Exception ){ r = 4; }finally{ r++; } r;" )]
    public void Parse_ShouldReadAName_ThatStartsWithAKeyword( string script )
    {
        Assert.AreEqual( 5, Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithTryCatch( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            try
            {
                x = 42; // do something
            }
            catch(Exception e)
            {
                x -= 10;
            }
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithTryFinally( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            try
            {
                x = 10;
            }
            finally
            {
                x += 32;
            }
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithTryCatchFinally( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            try
            {
                x = 32; // do something
            }
            catch(Exception e)
            {
                x -= 10;
            }
            finally
            {
                x += 10;
            }
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldCatchException( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            try
            {
                throw new InvalidOperationException();
            }
            catch(InvalidOperationException e)
            {
                x = 42;
            }
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldHandleMultipleCatchBlocks( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            try
            {
                throw new ArgumentException();
            }
            catch(InvalidOperationException)
            {
                x = 10;
            }
            catch(ArgumentException)
            {
                x = 42;
            }
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithNestedTryCatch( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            try
            {
                try
                {
                    throw new InvalidOperationException();
                }
                catch(InvalidOperationException)
                {
                    x = 10;
                }
            }
            finally
            {
                x += 32;
            }
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldRethrowException( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            try
            {
                try
                {
                    throw new InvalidOperationException();
                }
                catch(InvalidOperationException e)
                {
                    x = 32;
                    throw;
                }
            }
            catch(InvalidOperationException)
            {
                x += 10;
            }
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldThrowNewException( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            try
            {
                try
                {
                    throw new InvalidOperationException();
                }
                catch(InvalidOperationException e)
                {
                    x = 32;
                    throw new ArgumentException();
                }
            }
            catch(ArgumentException)
            {
                x += 10;
            }
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldThrowWithOutTry( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            
            throw new ArgumentException("Argument Error");

            x = 42;
            x;
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );

        try
        {
            var result = function();
            Assert.Fail( "Expected exception" );
        }
        catch ( ArgumentException argEx )
        {
            Assert.AreEqual( "Argument Error", argEx.Message );
        }
        catch ( InvalidOperationException ioEx )
        {
            Assert.AreEqual( "Argument Error", ioEx.InnerException!.Message );
        }
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithCatchVariableInScope( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            try
            {
                throw new InvalidOperationException( "four" );
                0;
            }
            catch ( InvalidOperationException ex )
            {
                ex.Message.Length;
            }
            """
        );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 4, result );
    }

    [TestMethod]
    public void Parse_ShouldFail_WithCatchVariableOutsideCatch()
    {
        Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse(
            """
            try { 0; } catch ( Exception ex ) { 1; }
            ex;
            """
        ) );
    }

    [TestMethod]
    public void Compile_ShouldDeclareTheException_OnlyInItsCatch()
    {
        var tree = Xs.Parse( "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( e.Message == \"a\" ) { 1; }" );

        var finder = new VariableFinder();
        finder.Visit( tree );

        Assert.IsEmpty( finder.Names );
        Assert.AreEqual( 1, finder.Catches );
    }

    private sealed class VariableFinder : System.Linq.Expressions.ExpressionVisitor
    {
        public List<string> Names { get; } = [];
        public int Catches { get; private set; }

        protected override Expression VisitBlock( BlockExpression node )
        {
            Names.AddRange( node.Variables.Select( variable => variable.Name ) );
            return base.VisitBlock( node );
        }

        protected override CatchBlock VisitCatchBlock( CatchBlock node )
        {
            Catches++;
            return base.VisitCatchBlock( node );
        }
    }
}
