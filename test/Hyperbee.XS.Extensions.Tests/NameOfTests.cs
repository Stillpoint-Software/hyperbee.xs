using System.Linq.Expressions;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class NameOfTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "var total = 5; nameof( total );", "total" )]
    [DataRow( "var s = \"a\"; nameof( s.Length );", "Length" )]
    [DataRow( "nameof( Math.Max );", "Max" )]
    [DataRow( "nameof( DayOfWeek.Friday );", "Friday" )]
    [DataRow( "int Add( int a, int b ) => a + b; nameof( Add );", "Add" )]
    [DataRow( "string F( int count ) => nameof( count ); F( 1 );", "count" )]
    [DataRow( "var o = new { Id = 1 }; nameof( o.Id );", "Id" )]
    [DataRow( "var t = ( id: 1, name: 2 ); nameof( t.id );", "id" )]
    [DataRow( "nameof( List<int> );", "List" )]
    [DataRow( "nameof( System.Collections.Generic.List<int> );", "List" )]
    [DataRow( "nameof( Dictionary<string, List<int>> );", "Dictionary" )]
    [DataRow( "nameof( List<int>.Count );", "Count" )]
    [DataRow( "nameof( List<( int, int )>.Count );", "Count" )]
    public void NameOf_ShouldGiveTheLastName( string script, string expected ) =>
        Assert.AreEqual( expected, Expression.Lambda<Func<string>>( Xs.Parse( script ) ).Compile()() );

    [TestMethod]
    [DataRow( "var total = 5; nameof( totl );", "The name 'totl' does not exist. Did you mean 'total'?" )]
    [DataRow( "nameof( List<int>.Cont );", "Member 'Cont' not found on type 'List<int>'. Did you mean 'Count'?" )]
    [DataRow( "nameof( Lisst<int> );", "The type 'Lisst<int>' does not exist. Did you mean 'List'?" )]
    [DataRow( "nameof( 5 );", "Invalid nameof: expected the name of a variable, a type or a member." )]
    public void NameOf_ShouldRefuse_WhatDoesNotExist( string script, string expected )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.AreEqual( expected, error.Message.Split( '\n' )[0] );
    }
}
