using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A task without a result, and a "try" in the condition of a catch.
/// </summary>
[TestClass]
public class TaskAndFilterTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "async { await Task.CompletedTask; 5; }.Result;" )]
    [DataRow( "async { var t = Task.CompletedTask; await t; 5; }.Result;" )]
    [DataRow( "var t = async { await Task.CompletedTask; }; t.Wait(); 5;" )]
    [DataRow( "var t = async { if ( true ) { await Task.CompletedTask; } }; t.Wait(); 5;" )]
    [DataRow( "async { try { await Task.CompletedTask; } finally { await Task.CompletedTask; } 5; }.Result;" )]
    [DataRow( "async { foreach ( var x in new[] { 1, 2 } ) { await Task.CompletedTask; } 5; }.Result;" )]
    [DataRow( "async { await Task.CompletedTask; await Task.FromResult( 5 ); }.Result;" )]
    [DataRow( "async { var f = async { await Task.CompletedTask; }; await f; 5; }.Result;" )]
    public void Await_ShouldRun_WhenTheTaskHasNoResult( string script ) => AssertValue( script, 5 );

    [TestMethod]
    [DataRow( "async { var x = await Task.CompletedTask; 5; };" )]
    [DataRow( "async { 1 + await Task.CompletedTask; };" )]
    public void Await_ShouldBeRefusedAsAValue_WhenTheTaskHasNoResult( string script ) =>
        Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

    // A host can put a task into a tree as a constant

    [TestMethod]
    public async Task Await_ShouldRun_ForATaskOfTheHost()
    {
        var body = ExpressionExtensions.BlockAsync( ExpressionExtensions.Await( Constant( Task.CompletedTask ) ), Constant( 5 ) );
        Assert.AreEqual( typeof( void ), ExpressionExtensions.Await( Constant( Task.CompletedTask ) ).Type );

        var lambda = Lambda<Func<Task<int>>>( body );
        Assert.AreEqual( 5, await lambda.Compile()() );
        Assert.AreEqual( 5, await HyperbeeCompiler.Compile( lambda )() );
    }

    // The condition of a catch can have a "try" of its own

    [TestMethod]
    [DataRow( "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( try { int.Parse( e.Message ) > 0; } catch { true; } ) { 5; }" )]
    [DataRow( "try { throw new Exception( \"7\" ); } catch ( Exception e ) when ( try { int.Parse( e.Message ) > 0; } catch { false; } ) { 5; }" )]
    [DataRow( "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( try { int.Parse( e.Message ) > 0; } catch { false; } ) { 1; } catch { 5; }" )]
    [DataRow( "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( { var n = 0; try { n = int.Parse( e.Message ); } catch { n = 3; } n == 3; } ) { 5; }" )]
    [DataRow( "var n = 0; var x = try { throw new Exception(); } catch when ( try { true; } finally { n = 2; } ) { 3; }; x + n;" )]
    [DataRow( "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( try { throw new Exception( \"b\" ); } catch ( Exception f ) when ( f.Message == \"b\" ) { e.Message == \"a\"; } ) { 5; }" )]
    [DataRow( "try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( try { try { int.Parse( e.Message ) > 0; } catch { throw; } } catch { true; } ) { 5; }" )]
    [DataRow( "try { throw new Exception(); } catch when ( using ( var m = new MemoryStream() ) { m.Length == 0; } ) { 5; }" )]
    [DataRow( "try { throw new Exception(); } catch when ( { var ok = false; foreach ( var i in new List<int> { 1, 2 } ) { ok = i == 2; } ok; } ) { 5; }" )]
    [DataRow( "try { throw new Exception(); } catch when ( { var ok = false; lock ( new object() ) { ok = true; } ok; } ) { 5; }" )]
    [DataRow( "var f = ( string s ) => { try { throw new Exception( s ); } catch ( Exception e ) when ( try { int.Parse( e.Message ) > 0; } catch { false; } ) { 5; } catch { 0; } }; f( \"a\" ) + f( \"1\" );" )]
    [DataRow( "try { try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( try { int.Parse( e.Message ) > 0; } catch { false; } ) { 1; } } catch { 5; }" )]
    [DataRow( "async { await Task.CompletedTask; try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( try { int.Parse( e.Message ) > 0; } catch { true; } ) { 5; } }.Result;" )]
    [DataRow( "1 + try { throw new Exception( \"a\" ); } catch ( Exception e ) when ( try { int.Parse( e.Message ) > 0; } catch { true; } ) { 4; };" )]
    public void Condition_ShouldRun_WhenItHasATry( string script ) => AssertHyperbee( script, 5 );

    // .NET's own compiler refuses such a condition, but its interpreter runs it

    private static void AssertHyperbee( string script, int expected )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            var lambda = Lambda<Func<int>>( parsed );
            Assert.AreEqual( expected, lambda.Compile( preferInterpretation: true )(), "interpreter" );
            Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )(), "Hyperbee" );
        }
    }

    private static void AssertValue( string script, int expected )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            var lambda = Lambda<Func<int>>( parsed );
            Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )() );
            Assert.AreEqual( expected, lambda.Compile()() );
        }
    }
}
