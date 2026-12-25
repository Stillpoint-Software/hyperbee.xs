namespace Hyperbee.XS.Tests;

[TestClass]
public class AlwaysFailsTests
{
    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    private const string DividesByZero = "This always divides by zero.";

    [TestMethod]
    [DataRow( "1 / 0;", 3 )]
    [DataRow( "1 % 0;", 3 )]
    [DataRow( "1M / 0;", 4 )]
    [DataRow( "1M % 0M;", 4 )]
    [DataRow( "1L / 0;", 4 )]
    [DataRow( "1 / ( 2 - 2 );", 3 )]
    [DataRow( "1 / default( int );", 3 )]
    [DataRow( "1 / -0;", 3 )]
    [DataRow( "1 / '\\0';", 3 )]
    [DataRow( "const int z = 0; 5 / z;", 20 )]
    [DataRow( "const decimal z = 0; 5 % z;", 24 )]
    [DataRow( "( int? ) 1 / 0;", 12 )]
    [DataRow( "1 / ( int? ) 0;", 3 )]
    public void Parse_ShouldRefuse_DivisionByAConstantZero( string script, int column )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        Assert.AreEqual( DividesByZero, error.Text );
        Assert.AreEqual( column, error.Column );
    }

    [TestMethod]
    [DataRow( "int.MinValue / -1;", "System.Int32" )]
    [DataRow( "long.MinValue / -1;", "System.Int64" )]
    [DataRow( "decimal.MaxValue + 1;", "System.Decimal" )]
    [DataRow( "decimal.MaxValue * 2;", "System.Decimal" )]
    [DataRow( "decimal.MinValue - 1;", "System.Decimal" )]
    [DataRow( "decimal.MaxValue / 0.1M;", "System.Decimal" )]
    public void Parse_ShouldRefuse_AResultThatNeverFits( string script, string type )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        Assert.AreEqual( $"The result is always too large for a '{type}'.", error.Text );
    }

    [TestMethod]
    [DataRow( "1.0 / 0;", double.PositiveInfinity )]
    [DataRow( "1 / 0.0;", double.PositiveInfinity )]
    [DataRow( "-1.0 / 0;", double.NegativeInfinity )]
    [DataRow( "1f / 0;", float.PositiveInfinity )]
    [DataRow( "1.0 % 0;", double.NaN )]
    [DataRow( "var x = 1.0; x /= 0; x;", double.PositiveInfinity )]
    [DataRow( "0 / 1;", 0 )]
    [DataRow( "7 % 2;", 1 )]
    [DataRow( "1 / ( int? ) null;", null )]
    [DataRow( "( int? ) null / 0;", null )]
    [DataRow( "int? x = null; x / 0;", null )]
    [DataRow( "int? x = null; x /= 0; x;", null )]
    [DataRow( "int.MaxValue + 1;", int.MinValue )]
    public void Run_ShouldAccept_WhatCanSucceed( string script, object expected )
    {
        Assert.AreEqual( expected, Xs.Compile<Func<object>>( $"object result = {{ {script} }}; result;" )() );
    }

    [TestMethod]
    [DataRow( "var zero = 0; 1 / zero;" )]
    [DataRow( "int? x = 1; x / 0;" )]
    [DataRow( "var x = 1; x / 0;" )]
    [DataRow( "var x = 1; x %= 0; x;" )]
    [DataRow( "var one = 1; var zero = 0; one %= zero; one;" )]
    public void Run_ShouldThrow_WhenOnlyTheValuesShowIt( string script )
    {
        Assert.ThrowsExactly<DivideByZeroException>( () => Xs.Compile<Func<object>>( $"object result = {{ {script} }}; result;" )() );
    }

    [TestMethod]
    [DataRow( "new int[-1];" )]
    [DataRow( "new int[2, -1];" )]
    [DataRow( "new int[1 - 2];" )]
    [DataRow( "const int size = -3; new int[size];" )]
    [DataRow( "const sbyte size = -3; new string[size];" )]
    public void Parse_ShouldRefuse_AnArrayWithANegativeSize( string script )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        Assert.AreEqual( "The size of an array can't be negative.", error.Text );
        Assert.AreEqual( script.IndexOf( "new" ) + 1, error.Column );
    }

    [TestMethod]
    [DataRow( "new int[0].Length;", 0 )]
    [DataRow( "const int size = 3; new int[size].Length;", 3 )]
    [DataRow( "new int['\\u0002'].Length;", 2 )]
    public void Run_ShouldMakeAnArray_WithAnotherConstantSize( string script, int expected )
    {
        Assert.AreEqual( expected, Xs.Compile<Func<int>>( script )() );
    }

    [TestMethod]
    public void Run_ShouldThrow_WhenAVariableSizeIsNegative()
    {
        Assert.ThrowsExactly<OverflowException>( () => Xs.Compile<Func<int[]>>( "var size = -1; new int[size];" )() );
    }
}
