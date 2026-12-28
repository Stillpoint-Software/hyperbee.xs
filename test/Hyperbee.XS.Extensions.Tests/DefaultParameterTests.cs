using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

// int F( int a, int b = 2 )

[TestClass]
public class DefaultParameterTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. Hyperbee.Xs.Extensions.XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "int F( int a, int b = 2 ) => a * 10 + b; F( 1 );", 12 )]
    [DataRow( "int F( int a, int b = 2 ) => a * 10 + b; F( 1, 3 );", 13 )]
    [DataRow( "int F( int a = 1, int b = 2 ) => a * 10 + b; F();", 12 )]
    [DataRow( "int F( int a = 1, int b = 2, int c = 3 ) => a * 100 + b * 10 + c; F( c: 9 );", 129 )]
    [DataRow( "int F( int a, int b = 2, int c = 3 ) => a * 100 + b * 10 + c; F( c: 9, a: 5 );", 529 )]
    [DataRow( "int F( int a, int b = -2 ) => a + b; F( 1 );", -1 )]
    [DataRow( "int F( int a, int b = 1 + 2 * 3 ) => a + b; F( 1 );", 8 )]
    [DataRow( "long F( long a = 5 ) => a; F();", 5L )]
    [DataRow( "double F( double a = 5 ) => a; F();", 5.0 )]
    [DataRow( "byte F( byte a = 5 ) => a; F();", (byte) 5 )]
    [DataRow( "bool F( bool a = true ) => a; F();", true )]
    [DataRow( "string F( string a = \"x), = y\" ) => a; F();", "x), = y" )]
    [DataRow( "char F( char a = ')' ) => a; F();", ')' )]
    [DataRow( "bool F( string a = null ) => a == null; F();", true )]
    [DataRow( "bool F( int? a = null ) => a == null; F();", true )]
    [DataRow( "int F( int? a = 5 ) => a.Value; F();", 5 )]
    [DataRow( "int F( int a = default ) => a; F();", 0 )]
    [DataRow( "int F( int a = default( int ) ) => a; F();", 0 )]
    [DataRow( "bool F( DateTime a = default ) => a == DateTime.MinValue; F();", true )]
    [DataRow( "bool F( DayOfWeek a = DayOfWeek.Friday ) => a == DayOfWeek.Friday; F();", true )]
    [DataRow( "int F( int a = int.MaxValue ) => a; F();", int.MaxValue )]
    [DataRow( "F( 1 ); int F( int a, int b = 2 ) => a * 10 + b;", 12 )]
    [DataRow( "int G() => F( 1 ); int F( int a, int b = 2 ) => a * 10 + b; G();", 12 )]
    [DataRow( "int F( int a, int b = 0 ) { if ( a == 0 ) return b; return F( a - 1, b + 2 ); } F( 3 );", 6 )]
    [DataRow( "int F( int a, int b = 1 ) { if ( a == 0 ) return b; return F( a - 1 ); } F( 3, 9 );", 1 )]
    [DataRow( "const int k = 4; { int F( int a = k ) => a; F(); }", 4 )]
    [DataRow( "int F( ref int a, int b = 2 ) { a += b; return a; } var x = 1; F( ref x ); x;", 3 )]
    [DataRow( "int F( ( int, int ) t = default, int b = 2 ) => t.Item1 + b; F();", 2 )]
    [DataRow( "int F( int a, int b = 2 ) => a + b; Func<int, int, int> f = F; f( 1, 5 );", 6 )]
    [DataRow( "int F( int a, int b = 2, ) => a + b; F( 1 );", 3 )]
    public void AParameter_ShouldTakeItsDefault( string script, object expected ) => AssertResult( script, expected );

    [TestMethod]
    [DataRow( "int F( int a = 1, int b ) => a; F( 1, 2 );", "The parameter 'b' needs a default value too, because the one before it has one." )]
    [DataRow( "int F( int a = \"x\" ) => a; F();", "The default value of 'a' has to be an 'int', but this is a 'string'." )]
    [DataRow( "int F( int a = null ) => a; F();", "The default value of 'a' has to be an 'int', but this is null." )]
    [DataRow( "byte F( byte a = 300 ) => a; F();", "The default value of 'a' has to be a 'byte', but this is an 'int'." )]
    [DataRow( "int F( int a, int b = a ) => a; F( 1 );", "The default value of 'b' has to be a constant, such as 5, \"text\" or null." )]
    [DataRow( "var x = 1; int F( int a = x ) => a; F();", "The default value of 'a' has to be a constant, such as 5, \"text\" or null." )]
    [DataRow( "int F( int a = Math.Abs( -1 ) ) => a; F();", "The default value of 'a' has to be a constant, such as 5, \"text\" or null." )]
    [DataRow( "int F( int a = ) => a; F();", "The default value of 'a' has to be a constant, such as 5, \"text\" or null." )]
    [DataRow( "int F( ref int a = 1 ) => a;", "The 'ref' parameter 'a' can't have a default value." )]
    [DataRow( "int F( out int a = 1 ) => a;", "The 'out' parameter 'a' can't have a default value." )]
    [DataRow( "int F( int a, int b = 2 ) => a; F();", "This function takes 'int', 'int', but was given no arguments." )]
    [DataRow( "int F( int a, int b = 2 ) => a; F( 1, 2, 3 );", "This function takes 'int', 'int', but was given 'int', 'int', 'int'." )]
    [DataRow( "int F( int a, int b = 2 ) => a; F( b: 1 );", "The function needs a value for 'a'." )]
    [DataRow( "int F( int a, int b = 2 ) => a; Func<int, int, int> f = F; f( 1 );", "This function takes 'int', 'int', but was given 'int'." )]
    public void ADefault_ShouldBeRefused_WhenItIsNoConstantThatFits( string script, string expected ) => AssertError( script, expected );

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
