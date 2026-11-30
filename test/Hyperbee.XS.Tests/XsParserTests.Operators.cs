using System.Collections.Generic;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

// Operators are tried in declaration order, so an operator that starts another
// one shadows it. "<" declared before "<=" made "a <= b" parse "a", roll the
// operator back and fail on the unparsed "<= b". These tests pin the order for
// every operator that is a prefix of another, and pin which shift is which.

[TestClass]
public class XsParserOperatorTests
{
    public static XsParser Xs { get; } = new();

    [TestMethod]
    [DataRow( "1 < 2;", true )]
    [DataRow( "2 < 1;", false )]
    [DataRow( "2 <= 2;", true )]
    [DataRow( "3 <= 2;", false )]
    [DataRow( "2 > 1;", true )]
    [DataRow( "1 > 2;", false )]
    [DataRow( "2 >= 2;", true )]
    [DataRow( "1 >= 2;", false )]
    public void Compile_ShouldSucceed_Comparison( string script, bool expected )
    {
        var function = Lambda<Func<bool>>( Xs.Parse( script ) ).Compile();

        Assert.AreEqual( expected, function() );
    }

    [TestMethod]
    [DataRow( "1 << 3;", 8 )]
    [DataRow( "16 >> 2;", 4 )]
    public void Compile_ShouldSucceed_Shift( string script, int expected )
    {
        var function = Lambda<Func<int>>( Xs.Parse( script ) ).Compile();

        Assert.AreEqual( expected, function() );
    }

    [TestMethod]
    [DataRow( "var x = 1; x <<= 3; x;", 8 )]
    [DataRow( "var x = 16; x >>= 2; x;", 4 )]
    [DataRow( "var x = 5; x += 2; x;", 7 )]
    [DataRow( "var x = 5; x -= 2; x;", 3 )]
    [DataRow( "var x = 5; x *= 2; x;", 10 )]
    [DataRow( "var x = 6; x /= 2; x;", 3 )]
    [DataRow( "var x = 7; x %= 2; x;", 1 )]
    [DataRow( "var x = 6; x ^= 3; x;", 5 )]
    [DataRow( "var x = 6; x &= 3; x;", 2 )]
    [DataRow( "var x = 6; x |= 3; x;", 7 )]
    public void Compile_ShouldSucceed_CompoundAssignment( string script, int expected )
    {
        var function = Lambda<Func<int>>( Xs.Parse( script ) ).Compile();

        Assert.AreEqual( expected, function() );
    }

    [TestMethod]
    [DataRow( "6 ^ 3;", 5 )]
    [DataRow( "6 & 3;", 2 )]
    [DataRow( "6 | 3;", 7 )]
    public void Compile_ShouldSucceed_Bitwise( string script, int expected )
    {
        var function = Lambda<Func<int>>( Xs.Parse( script ) ).Compile();

        Assert.AreEqual( expected, function() );
    }

    [TestMethod]
    [DataRow( "true && false;", false )]
    [DataRow( "true || false;", true )]
    public void Compile_ShouldSucceed_Logical( string script, bool expected )
    {
        var function = Lambda<Func<bool>>( Xs.Parse( script ) ).Compile();

        Assert.AreEqual( expected, function() );
    }

    // A nested generic argument list ends in ">>", which the operator level now
    // also matches. Type parsing must stay unaffected.
    [TestMethod]
    public void Compile_ShouldSucceed_NestedGenericType()
    {
        var expression = Xs.Parse( "new List<List<int>>();" );

        var function = Lambda<Func<List<List<int>>>>( expression ).Compile();

        Assert.IsNotNull( function() );
    }
}
