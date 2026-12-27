using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Scripts that gave a wrong answer, were refused, or got a message that did not help, in 1.13.0 or in the new syntax.
/// </summary>
[TestClass]
public class ReleaseFixTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    // "case double.NaN:" matches NaN, as "is" and a switch expression do

    [TestMethod]
    [DataRow( "var n = double.NaN; switch ( n ) { case double.NaN: 42; default: 1; }" )]
    [DataRow( "var n = float.NaN; switch ( n ) { case float.NaN: 42; default: 1; }" )]
    [DataRow( "var n = double.NaN; switch ( n ) { case float.NaN: 42; default: 1; }" )]
    [DataRow( "double? n = double.NaN; switch ( n ) { case null: 1; case double.NaN: 42; default: 2; }" )]
    [DataRow( "object n = double.NaN; switch ( n ) { case double.NaN: 42; default: 1; }" )]
    [DataRow( "const double k = double.NaN; var n = double.NaN; switch ( n ) { case k: 42; default: 1; }" )]
    [DataRow( "var n = double.NaN; switch ( n ) { case 0.0 / 0.0: 42; default: 1; }" )]
    [DataRow( "var n = double.NaN; switch ( n ) { case 1.0: case double.NaN: 42; default: 1; }" )]
    [DataRow( "var n = double.NaN; var r = 0; switch ( n ) { case 1.0: r = 1; break; case double.NaN: r = 42; break; default: r = 2; break; } r;" )]
    [DataRow( "var n = 5.0; switch ( n ) { case double.NaN: 1; case 5.0: 42; default: 2; }" )]
    [DataRow( "double? n = null; switch ( n ) { case double.NaN: 1; default: 42; }" )]
    [DataRow( "double? n = double.NaN; n is double.NaN ? 42 : 1;" )]
    [DataRow( "double? n = null; n is double.NaN ? 1 : 42;" )]
    [DataRow( "double? n = null; n switch { double.NaN => 1, null => 42, _ => 2 };" )]
    [DataRow( "const double k = double.NaN; var n = double.NaN; n is k ? 42 : 1;" )]
    [DataRow( "var n = double.NaN; n switch { 0.0 / 0.0 => 42, _ => 1 };" )]
    [DataRow( "var n = double.NaN; n is not double.NaN ? 1 : 42;" )]
    public void Case_ShouldMatchNaN( string script ) => AssertResult( script );

    [TestMethod]
    public void Case_ShouldNotRepeatNaN()
    {
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( "var n = 1.0; switch ( n ) { case double.NaN: 1; case double.NaN: 2; default: 3; }" ) );
        StringAssert.Contains( exception.Message, "never runs" );
    }

    // An async block can be empty

    [TestMethod]
    [DataRow( "var t = async { }; t.Wait(); t.IsCompleted ? 42 : 0;" )]
    [DataRow( "Func<Task> f = () => async { }; f().Wait(); 42;" )]
    [DataRow( "async { await async { }; return 42; }.Result;" )]
    [DataRow( "async { int F() => 1; }.Wait(); 42;" )]
    [DataRow( "async { /* nothing */ }.Wait(); 42;" )]
    public void AsyncBlock_CanBeEmpty( string script ) => AssertResult( script );

    private static void AssertResult( string script )
    {
        var hyperbee = HyperbeeCompiler.Compile( Lambda( script ) )();
        var system = Lambda( script ).Compile()();
        var interpreted = Lambda( script ).Compile( preferInterpretation: true )();
        var written = Lambda( Xs.Parse( script ).ToXS( WriterConfig ) ).Compile()();

        Assert.AreEqual( (42, 42, 42, 42), (hyperbee, system, interpreted, written), script );

        static Expression<Func<int>> Lambda( string text ) => Expression.Lambda<Func<int>>( Xs.Parse( text ) );
    }
}
