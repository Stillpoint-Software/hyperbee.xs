using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A lambda or function can have any number of parameters and variables from outside. Hyperbee.Expressions.Compiler
/// 1.7.11 throws an ArgumentException when they are more than 16 together.
/// </summary>
[TestClass]
public class ManyCapturesTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    // "@vars" declares v1 to v17 with their numbers, "@sum" adds them up, "@16" stands for the parameters
    // a1 to a16, and "@ones" for the arguments of those

    private static string Expand( string script ) => script
        .Replace( "@vars", List( 17, " ", i => $"var v{i} = {i};" ) )
        .Replace( "@sum", List( 17, " + ", i => $"v{i}" ) )
        .Replace( "@16", List( 16, ", ", i => $"int a{i}" ) )
        .Replace( "@ones", List( 16, ", ", _ => "1" ) );

    private static string List( int count, string separator, Func<int, string> item ) =>
        string.Join( separator, Enumerable.Range( 1, count ).Select( item ) );

    [TestMethod]
    [DataRow( "@vars var f = () => @sum; f();", 153 )]
    [DataRow( "@vars Func<int, int> f = a => a + @sum; f( 1 );", 154 )]
    [DataRow( "@vars [1, 2].Select( a => a + @sum ).Sum();", 309 )]
    [DataRow( "@vars int F() => @sum; F();", 153 )]
    [DataRow( "@vars int F( int a ) => a == 0 ? @sum : F( a - 1 ); F( 2 );", 153 )]
    [DataRow( "@vars var t = 0; var f = () => { t = @sum; }; f(); t;", 153 )]
    [DataRow( "@vars var f = () => { var g = () => @sum; g(); }; f();", 153 )]
    [DataRow( "@vars var f = () => { v1 = 2; @sum; }; f() + v1;", 156 )]
    [DataRow( "var n = 5; var f = ( @16 ) => a1 + a16 + n; f( @ones );", 7 )]
    [DataRow( "var n = 5; int F( @16 ) => a1 + a16 + n; F( @ones );", 7 )]
    [DataRow( "var t = 0; for ( var i = 0; i < 2; i++ ) { @vars var f = () => @sum + i; t += f(); } t;", 307 )]
    [DataRow( "var t = 0; foreach ( var i in [1, 2] ) { @vars var f = () => @sum + i; t += f(); } t;", 309 )]
    [DataRow( "@vars ( async { await Task.Yield(); var f = () => @sum; f(); } ).Result;", 153 )]
    [DataRow( "@vars enumerable { var f = () => @sum; yield f(); }.First();", 153 )]
    public void Lambda_ShouldWork_WithManyVariables( string script, int expected )
    {
        var lambda = Expression.Lambda<Func<int>>( Xs.Parse( Expand( script ) ) );

        Assert.AreEqual( expected, lambda.Compile()() );
        Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )() );
    }
}
