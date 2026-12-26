namespace Hyperbee.XS.Tests;

// The result of a lambda can be a value that takes its type from the delegate, such as x > 0 ? 1 : "a"

[TestClass]
public class UntypedResultTests
{
    private const string NoCommonType = "The two sides of '?:' have no common type: System.Int32 and System.String.";
    private const string NoCommonArm = "The arms of the switch have no common type.";

    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "Func<int, object> f = x => x > 0 ? 1 : \"a\"; f( 1 );", 1 )]
    [DataRow( "Func<int, object> f = x => x > 0 ? 1 : \"a\"; f( 0 );", "a" )]
    [DataRow( "Func<int, object> f = ( int x ) => x > 0 ? 1 : \"a\"; f( 0 );", "a" )]
    [DataRow( "Func<object> f = () => true ? 1 : \"a\"; f();", 1 )]
    [DataRow( "Func<object> f = null; f = () => true ? 1 : \"a\"; f();", 1 )]
    [DataRow( "Func<int, object> f = x => x switch { 1 => 1, _ => \"a\" }; f( 2 );", "a" )]
    [DataRow( "Func<int, Func<int, object>> f = x => y => x > y ? 1 : \"a\"; f( 1 )( 2 );", "a" )]
    [DataRow( "new List<int> { 1 }.Select<int, object>( x => x > 0 ? 1 : \"a\" ).First();", 1 )]
    [DataRow( "Func<object> f = () => { return true ? 1 : \"a\"; }; f();", 1 )]
    public void Lambda_ShouldGiveItsResultTheTypeOfTheDelegate( string script, object expected )
    {
        Assert.AreEqual( expected, Xs.Compile<Func<object>>( script )() );
        Assert.AreEqual( expected, Xs.Compile<Func<CancellationToken, object>>( script, ["cancel"], new XsCompileOptions { Interruptible = true, Debugger = new XsDebugger { Handler = _ => { } } } )( default ) );
    }

    [TestMethod]
    [DataRow( "var f = () => true ? 1 : \"a\"; f();", NoCommonType, 1 )]
    [DataRow( "return true ? 1 : \"a\";", NoCommonType, 1 )]
    [DataRow( "var f = () => { return true ? 1 : \"a\"; }; f();", NoCommonType, 17 )]
    [DataRow( "Func<object> f = () => { true ? 1 : \"a\"; }; f();", NoCommonType, 26 )]
    [DataRow( "Action f = () => true ? 1 : \"a\"; f();", NoCommonType, 1 )]
    [DataRow( "Func<int, int> f = x => x > 0 ? 1 : \"a\"; f( 1 );", NoCommonType, 1 )]
    [DataRow( "() => true ? 1 : \"a\";", NoCommonType, 1 )]
    [DataRow( "new List<int> { 1 }.Select( x => x > 0 ? 1 : \"a\" );", NoCommonType, 21 )]
    [DataRow( "new List<int> { 1 }.Select( ( int x ) => x > 0 ? 1 : \"a\" );", NoCommonType, 21 )]
    [DataRow( "new List<int> { 1 }.ForEach( x => x > 0 ? 1 : \"a\" );", NoCommonType, 21 )]
    [DataRow( "new List<int> { 1 }.Select( x => x switch { 1 => 1, _ => \"a\" } );", NoCommonArm, 21 )]
    [DataRow( "Func<object> f = () => x => 5;", "The types of the parameters of 'x => ...' can't be inferred here. Write them, as in ( int x ) => ...", 1 )]
    [DataRow( "return x => x;", "The types of the parameters of 'x => ...' can't be inferred here. Write them, as in ( int x ) => ...", 1 )]
    [DataRow( "var f = ( int x ) => y => x + y;", "The types of the parameters of 'y => ...' can't be inferred here. Write them, as in ( int y ) => ...", 1 )]
    public void Value_ShouldBeRefusedWithItsPlace_WhenNothingGivesItAType( string script, string message, int column )
    {
        foreach ( var debugger in new[] { null, new XsDebugger { Handler = _ => { } } } )
        {
            var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script, debugger ) );

            Assert.AreEqual( message, error.Text );
            Assert.AreEqual( column, error.Column );
        }
    }
}
