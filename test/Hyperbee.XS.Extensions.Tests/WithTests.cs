using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

// order with { Id = 2 }

[TestClass]
public class WithTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. Hyperbee.Xs.Extensions.XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    [DataRow( "var a = new { Id = 1, Name = \"x\" }; var b = a with { Id = 2 }; b.ToString();", "{ Id = 2, Name = x }" )]
    [DataRow( "var a = new { Id = 1, Name = \"x\" }; var b = a with { Id = 2 }; a.Id;", 1 )]
    [DataRow( "var a = new { Id = 1, Name = \"x\" }; ( a with { Name = \"y\", Id = 3 } ).ToString();", "{ Id = 3, Name = y }" )]
    [DataRow( "var a = new { Id = 1 }; var b = a with { }; b.Equals( a ) && b != a;", true )]
    [DataRow( "var a = new { Id = 1 }; var b = a with { Id = 2, }; b.Id;", 2 )]
    [DataRow( "var a = new { Id = 1 }; var b = a with { Id = a.Id + 1 } with { Id = 7 }; b.Id;", 7 )]
    [DataRow( "var a = new { Id = 1L }; var b = a with { Id = 2 }; b.Id;", 2L )]
    [DataRow( "var a = new { Name = \"x\" }; var b = a with { Name = null }; b.Name == null;", true )]
    [DataRow( "var a = new { Id = 1 }; var b = a with { Id = default }; b.Id;", 0 )]
    [DataRow( "var a = new { Id = 1 }; a = a with { Id = 2 }; a.Id;", 2 )]
    [DataRow( "var n = 0; var f = () => { n++; return new { A = 1, B = 2 }; }; var b = f() with { A = 5 }; n * 100 + b.A * 10 + b.B;", 152 )]
    [DataRow( "var s = \"\"; var g = ( string x ) => { s += x; return x; }; var a = new { A = \"\", B = \"\" }; var b = a with { B = g( \"1\" ), A = g( \"2\" ) }; s + b.A + b.B;", "1221" )]
    [DataRow( "new[] { 1, 2 }.Select( x => new { x, y = 0 } ).Select( o => o with { y = o.x * 2 } ).Sum( o => o.y );", 6 )]
    [DataRow( "var a = new { P = ( x: 1, y: 2 ) }; var b = a with { P = ( 3, 4 ) }; b.P.x;", 3 )]
    [DataRow( "var a = new { F = new { X = 1 } }; var b = a with { F = a.F with { X = 9 } }; b.F.X;", 9 )]
    [DataRow( "var with = 3; with + 1;", 4 )]
    [DataRow( "var a = new { Id = 1 }; true ? a with { Id = 2 } : a; ( true ? a with { Id = 2 } : a ).Id;", 2 )]
    [DataRow( "async { var a = new { Id = 1, B = 2 }; var b = a with { Id = await Task.FromResult( 5 ) }; return b.Id + b.B; }.Result;", 7 )]
    public void With_ShouldCopyTheObject( string script, object expected ) => AssertResult( script, expected );

    [TestMethod]
    [DataRow( "var a = new { Name = 1 }; a with { Nmae = 2 };", "Member 'Nmae' not found on type '<anonymous type: int Name>'. Did you mean 'Name'?" )]
    [DataRow( "var a = new { Id = 1 }; a with { Id = \"x\" };", "'Id' is an 'int', and can't be set to a 'string'." )]
    [DataRow( "var a = new { Id = 1 }; a with { Id = null };", "'Id' is an 'int', and can't be set to null." )]
    [DataRow( "var a = new { Id = 1 }; a with { Id = 2, Id = 3 };", "'Id' has a value already." )]
    [DataRow( "var a = new { Id = 1 }; a with { 2 };", "Invalid syntax: expected 'Name = value' after 'with {'." )]
    [DataRow( "var a = 5; a with { Id = 2 };", "'with' copies an anonymous object, but this is an 'int'." )]
    [DataRow( "null with { Id = 2 };", "'with' copies an anonymous object, but this is null." )]
    public void With_ShouldBeRefused( string script, string expected ) => AssertError( script, expected );

    [TestMethod]
    public void With_ShouldBeWritten_AsItIs()
    {
        var text = Xs.Parse( "var a = new { Id = 1, B = 2 }; var b = a with { Id = 2 }; b.Id;" ).ToXS();
        Assert.Contains( "var b = a with { Id = 2 };", text );
    }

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
