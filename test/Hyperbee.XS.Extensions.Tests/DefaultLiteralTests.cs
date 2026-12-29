using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

// int x = default;

[TestClass]
public class DefaultLiteralTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. Hyperbee.Xs.Extensions.XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "int x = default; x;", 0 )]
    [DataRow( "string x = default; x == null;", true )]
    [DataRow( "int? x = default; x == null;", true )]
    [DataRow( "DateTime x = default; x == DateTime.MinValue;", true )]
    [DataRow( "( int, string ) x = default; x.Item1;", 0 )]
    [DataRow( "var x = 5; x = default; x;", 0 )]
    [DataRow( "var x = 5; x == default;", false )]
    [DataRow( "var x = 0; default == x;", true )]
    [DataRow( "var x = 5; x != default;", true )]
    [DataRow( "var s = \"a\"; s == default;", false )]
    [DataRow( "Math.Max( 5, default );", 5 )]
    [DataRow( "string.IsNullOrEmpty( default );", true )]
    [DataRow( "var b = true; b ? default : 5;", 0 )]
    [DataRow( "var b = true; b ? 5 : default;", 5 )]
    [DataRow( "var x = 1; x switch { 1 => default, _ => 5 };", 0 )]
    [DataRow( "var x = 1; switch ( x ) { case 1: x = default; break; default: x = 7; break; } x;", 0 )]
    [DataRow( "var x = 2; switch ( x ) { case 1: x = 3; break; default: x = default; break; } x;", 0 )]
    [DataRow( "int F() => default; F();", 0 )]
    [DataRow( "int F( int a ) { if ( a == 1 ) return default; return 5; } F( 1 );", 0 )]
    [DataRow( "Func<int> f = () => default; f();", 0 )]
    [DataRow( "int[] a = [1, default]; a[1];", 0 )]
    [DataRow( "var a = new int[] { 1, default }; a[1];", 0 )]
    [DataRow( "var l = new List<int> { default }; l[0];", 0 )]
    [DataRow( "var l = new List<int>(); l.Add( default ); l[0];", 0 )]
    [DataRow( "new Exception( \"a\" ) { HelpLink = default }.HelpLink == null;", true )]
    [DataRow( "var n = 5 as int?; n = default; n == null;", true )]
    [DataRow( "5 + default;", 5 )]
    [DataRow( "var a = [1, default]; a[1];", 0 )]
    [DataRow( "default( int );", 0 )]
    [DataRow( "default ( int );", 0 )]
    public void Default_ShouldTakeTheTypeOfItsPlace( string script, object expected ) => AssertResult( script, expected );

    [TestMethod]
    [DataRow( "var x = default;" )]
    [DataRow( "default;" )]
    [DataRow( "default.ToString();" )]
    [DataRow( "default == default;" )]
    [DataRow( "new { A = default };" )]
    public void Default_ShouldBeRefused_WithoutAType( string script ) =>
        AssertError( script, "Nothing says which type 'default' has here. Write it, as in 'default( int )'." );

    private static void AssertResult( string script, object expected )
    {
        var value = Xs.Parse( script );
        var text = value.ToXS( WriterConfig );

        Assert.AreEqual( expected, Run( value, lambda => lambda.Compile() ), script );
        Assert.AreEqual( expected, Run( Xs.Parse( script ), lambda => HyperbeeCompiler.Compile( lambda ) ), script );
        Assert.AreEqual( expected, Run( Xs.Parse( text ), lambda => lambda.Compile() ), text );
    }

    private static object Run( Expression value, Func<Expression<Func<object>>, Func<object>> compile ) =>
        compile( Expression.Lambda<Func<object>>( Expression.Convert( value, typeof( object ) ) ) )();

    private static void AssertError( string script, string expected )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.AreEqual( expected, error.Message.Split( '\n' )[0], script );
    }
}
