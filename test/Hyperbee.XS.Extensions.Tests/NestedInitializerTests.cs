using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class NestedInitializerTests
{
    // The braces of a block with a value meant this before there were nested initializers

    [TestMethod]
    [DataRow( "new NestHost { Extra = { 5; } }.Extra;", 5 )]
    [DataRow( "new NestHost { Extra = { var t = 2; t * 3; } }.Extra;", 6 )]
    [DataRow( "new NestHost { Extra = { if ( true ) { 1; } else { 2; } } }.Extra;", 1 )]
    [DataRow( "new NestHost { Extra = { { 5; } } }.Extra;", 5 )]
    [DataRow( "new NestHost { Extra = { if ( true ) 1; else 2; } }.Extra;", 1 )]
    [DataRow( "new NestHost { Extra = { switch ( 1 ) { case 1: 4; default: 5; } } }.Extra;", 4 )]
    [DataRow( "new NestHost { Items = { new List<int> { 1, 2 }; } }.Items.Count;", 2 )]
    [DataRow( "var x = 1; new NestHost { Extra = { x = 7; x; } }.Extra + x;", 14 )]
    [DataRow( "new NestHost { Items = { ( if ( true ) { 1; } else { 2; } ) } }.Items.Count;", 2 )]
    public void ABlock_ShouldStayAValue( string script, int expected )
    {
        Assert.AreEqual( expected, Compile<Func<int>>( script )() );
    }

    [TestMethod]
    [DataRow( "new NestHost { Point = { X = 1 } };", "'Point' gives a copy of a" )]
    [DataRow( "new NestHost { Part = { Missing = 1 } };", "Member 'Missing' not found" )]
    [DataRow( "new NestHost { Part = { 1 } };", "has no Add method" )]
    [DataRow( "new NestHost { Items = { \"a\" } };", "has no Add method" )]
    [DataRow( "new NestHost { Number = { 1 } };", "gives a copy" )]
    [DataRow( "new NestHost { Part = { Inner = new NestPart() } };", "can't be written" )]
    [DataRow( "new NestHost { Map = { [\"a\"] = { X = 1 } } };", "is a copy of a" )]
    [DataRow( "new NestHost { Part = { Size = \"a\" } };", "can't be set to a" )]
    [DataRow( "new NestHost { Part = { Name = \"a\", 5 } };", "cannot mix" )]
    [DataRow( "new NestHost { Part = { Size = 1, Name = \"a\" ;", "brace" )]
    public void AMistake_ShouldBeExplained( string script, string expected )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Compile<Action>( script ) );
        Assert.Contains( expected, error.Message );
    }

    [TestMethod]
    public void AMemberWithoutAValue_ShouldThrow()
    {
        Assert.ThrowsExactly<NullReferenceException>( Compile<Action>( "new NestHost { Nothing = { Size = 1 } };" ) );
    }

    private static T Compile<T>( string script ) where T : Delegate
    {
        var config = new XsConfig( TypeResolver.Create( typeof( NestHost ).Assembly, typeof( Enumerable ).Assembly, typeof( object ).Assembly ) );
        return System.Linq.Expressions.Expression.Lambda<T>( new XsParser( config ).Parse( script ) ).Compile();
    }
}
