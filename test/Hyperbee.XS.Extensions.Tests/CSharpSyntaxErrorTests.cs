using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// The C# syntax of <see cref="CSharpSyntaxTests"/> where it is wrong, and where C# has nothing to
/// compare with: async and enumerable blocks, and a script that a host can interrupt.
/// </summary>
[TestClass]
public class CSharpSyntaxErrorTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "const int x = 5; x = 6;", "cannot be changed" )]
    [DataRow( "const int x = 5; x++;", "cannot be changed" )]
    [DataRow( "const int x = 5; x += 1;", "cannot be changed" )]
    [DataRow( "const int x;", "Invalid constant" )]
    [DataRow( "int x = \"a\";", "String" )]
    [DataRow( "int x = 1.5;", "Double" )]
    [DataRow( "int x = 5000000000;", "Int64" )]
    [DataRow( "int x = 1; int x = 2;", "x" )]
    [DataRow( "void x = 5;", "void" )]
    [DataRow( "99999999999999999999;", "too large" )]
    [DataRow( "0x1FFFFFFFFFFFFFFFF;", "too large" )]
    [DataRow( "5?.ToString();", null )]
    [DataRow( "true ? 1 : \"a\";", null )]
    [DataRow( "1 ? 2 : 3;", null )]
    [DataRow( "true ? 1;", null )]
    [DataRow( "( if ( true ) 1; else \"a\"; ).GetType();", "has no value" )]
    [DataRow( "Console.WriteLine().ToString();", "has no value" )]
    [DataRow( "nameof( missing );", "missing" )]
    [DataRow( "typeof( NoSuchType );", null )]
    [DataRow( "1; /* no end", null )]
    [DataRow( "@\"no end;", null )]
    [DataRow( "$\"a{1\";", null )]
    [DataRow( "do { 1; };", "while" )]
    [DataRow( "do { 1; } while;", null )]
    [DataRow( "break;", "outside of a loop or switch" )]
    [DataRow( "switch ( 1 ) { case 1: continue; }", "outside of a loop" )]
    [DataRow( "loop { var f = () => { break; }; }", null )]
    public void WrongSyntax_ShouldBeRefused( string script, string message )
    {
        Exception error = null;

        try
        {
            Xs.Parse( script );
        }
        catch ( Exception ex )
        {
            error = ex;
        }

        Assert.IsNotNull( error, $"'{script}' was accepted." );
        Assert.IsNotInstanceOfType<NullReferenceException>( error );

        if ( message != null )
            Assert.Contains( message, error.Message );
    }

    [TestMethod]
    [DataRow( "async { int x = 1; long y = x; y += await Task.FromResult( 5 ); y; };", 6L )]
    [DataRow( "async { int? x = null; x ?? await Task.FromResult( 7 ); };", 7 )]
    [DataRow( "async { string s = null; int? n = s?.Length; n == null ? await Task.FromResult( 1 ) : 2; };", 1 )]
    [DataRow( "async { var t = 0; do { t += await Task.FromResult( 5 ); if ( t == 10 ) continue; } while ( t < 20 ); t; };", 20 )]
    [DataRow( "async { var t = 0; for ( int i = 0; i < 4; i++ ) { switch ( i ) { case 1: t += await Task.FromResult( 10 ); break; case 2: continue; default: if ( i == 3 ) break; t += 1; break; } } t; };", 11 )]
    [DataRow( "async { $\"{await Task.FromResult( 5 )}!\"; };", "5!" )]
    [DataRow( "var e = enumerable { for ( int i = 0; i < 3; i++ ) { yield i > 1 ? 10 : i; } }; e.Sum();", 11 )]
    [DataRow( "var e = enumerable { var i = 0; do { yield i; i++; } while ( i < 4 ); }; e.Sum();", 6 )]
    [DataRow( "var e = enumerable { for ( int i = 0; i < 4; i++ ) { switch ( i ) { case 1: break; default: yield i; break; } } }; e.Sum();", 5 )]
    public void Syntax_ShouldWork_InsideAsyncAndEnumerableBlocks( string script, object expected )
    {
        var body = Xs.Parse( script );

        foreach ( var text in new[] { script, body.ToXS( new XsVisitorConfig( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] ) ) } )
        {
            var lambda = Lambda<Func<object>>( Convert( Parse( text ), typeof( object ) ) );

            Assert.AreEqual( expected, Value( HyperbeeCompiler.Compile( lambda )() ), text );
            Assert.AreEqual( expected, Value( lambda.Compile()() ), text );
        }
    }

    private static System.Linq.Expressions.Expression Parse( string text )
    {
        try
        {
            return Xs.Parse( text );
        }
        catch ( Exception ex )
        {
            throw new InvalidOperationException( $"{ex.Message}\n{text}" );
        }
    }

    private static object Value( object result ) => result is Task ? ((dynamic) result).GetAwaiter().GetResult() : result;
}
