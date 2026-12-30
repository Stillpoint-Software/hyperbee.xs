using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A declaration right after an operator is a line that isn't finished, such as "var x = 1 +" before "var y = 2;".
/// </summary>
[TestClass]
public class DeclarationAfterOperatorTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    // "§" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    [DataRow( "var x = 1 +\n§var y = 2;", "+" )]
    [DataRow( "var x = 1 -\n§int y = 2;", "-" )]
    [DataRow( "var x = 1 +\n§int y;", "+" )]
    [DataRow( "var x = 2 *\n§const int y = 2;", "*" )]
    [DataRow( "var x = 2 ** §var y = 2;", "**" )]
    [DataRow( "var x = 2 << §var y = 2;", "<<" )]
    [DataRow( "var x = 2 >>> §var y = 2;", ">>>" )]
    [DataRow( "var x = 2 > §var y = 2;", ">" )]
    [DataRow( "var x = 2 == §var y = 2;", "==" )]
    [DataRow( "var x = 2 | §var y = 2;", "|" )]
    [DataRow( "var a = true; var x = a && // why\n§var y = true;", "&&" )]
    [DataRow( "var a = true; var x = a || /* why */ §bool y = true;", "||" )]
    [DataRow( "string s = null; var x = s ?? §var y = \"a\";", "??" )]
    [DataRow( "var x =\n§var y = 2;", "=" )]
    [DataRow( "var x = §int y = 2;", "=" )]
    [DataRow( "var x = §( int, int ) y = ( 1, 2 );", "=" )]
    [DataRow( "var x = §var ( a, b ) = ( 1, 2 );", "=" )]
    [DataRow( "int x = §var y = 2;", "=" )]
    [DataRow( "int x = 1, z = §var y = 2;", "=" )]
    [DataRow( "const int x = §const int y = 2;", "=" )]
    [DataRow( "var ( a, b ) = §var y = ( 1, 2 );", "=" )]
    [DataRow( "var x = 1; x = §var y = 2;", "=" )]
    [DataRow( "var x = 1; x += §var y = 2;", "+=" )]
    [DataRow( "var x = 1; ( x, _ ) = §var y = ( 2, 3 );", "=" )]
    [DataRow( "var x = new { A = §var y = 2 };", "=" )]
    [DataRow( "var x = new { A = 1 } with { A = §var y = 2 };", "=" )]
    [DataRow( "var x = true ? §var y = 2 : 3;", "?" )]
    [DataRow( "var x = true ? 2 :\n§var y = 3;", ":" )]
    [DataRow( "var x = -§var y = 3;", "-" )]
    [DataRow( "var x = !\n§var y = true;", "!" )]
    [DataRow( "var x = (long)\n§var y = 3;", ")" )]
    [DataRow( "var x = 1 ..\n§var y = 3;", ".." )]
    public void Declaration_ShouldBeRefused_AfterAnOperator( string marked, string text )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( marked.Replace( "§", "" ) ) );

        Assert.Contains( $"A declaration can't come right after '{text}'. Finish the line before it, or put the declaration in parentheses.", error.Message );
        Assert.AreEqual( marked.IndexOf( '§' ), error.Offset, error.Message );
    }

    [TestMethod]
    [DataRow( "var x = 1 + ( var y = 2 ); x + y;", "5" )]
    [DataRow( "var x = ( var y = 42 ); x + y;", "84" )]
    [DataRow( "var x = 1; x = ( int y = 42 ); x + y;", "84" )]
    [DataRow( "var x = 1; x += ( int y = 42 ); x + y;", "85" )]
    [DataRow( "Math.Max( var y = 2, 1 ) + y;", "4" )]
    [DataRow( "var x = ( var ( a, b ) = ( 1, 2 ) ); x.Item2 + a + b;", "5" )]
    [DataRow( "var x = new { A = ( var y = 2 ) }; x.A + y;", "4" )]
    [DataRow( "var x = true ? ( var y = 2 ) : 3; x + y;", "4" )]
    [DataRow( "if ( var y = true ) 1; else 2;", "1" )]
    [DataRow( "Func<int> f = () => var y = 2; f();", "2" )]
    [DataRow( "return var y = 2;", "2" )]
    [DataRow( "var x = { var y = 2; y + 1; }; x;", "3" )]
    [DataRow( "var x = 1; switch ( x ) { case 1: var y = 5; x = y; break; } x;", "5" )]
    [DataRow( "var i = 3; again: var y = i; if ( --i > 0 ) goto again; y;", "1" )]
    [DataRow( "var x = 5; { x; } var y = 2; x + y;", "7" )]
    [DataRow( "var x = 5; x++;\nvar y = 2; x + y;", "8" )]
    [DataRow( "for ( var i = 0; i < 1; i++ ) var y = i; 1;", "1" )]
    [DataRow( "var var = 2; 1 + var;", "3" )]
    public void Declaration_ShouldWork_InAnyOtherPlace( string script, string expected )
    {
        var tree = Xs.Parse( script );

        foreach ( var parsed in new[] { tree, Xs.Parse( tree.ToXS( WriterConfig ) ) } )
        {
            var lambda = Expression.Lambda<Func<object>>( Expression.Convert( parsed, typeof( object ) ) );
            Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )().ToString() );
        }
    }
}
