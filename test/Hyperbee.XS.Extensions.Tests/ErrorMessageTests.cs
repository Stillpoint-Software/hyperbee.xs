namespace Hyperbee.XS.Extensions.Tests;

// What an error says: types as a script writes them, the name that was probably meant, and what to do instead

[TestClass]
public class ErrorMessageTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "int x = \"a\";", "A variable of type 'int' can't be set to a value of type 'string'." )]
    [DataRow( "int? x = \"a\";", "A variable of type 'int?' can't be set to a value of type 'string'." )]
    [DataRow( "int x = new Dictionary<string, int?>();", "A variable of type 'int' can't be set to a value of type 'Dictionary<string, int?>'." )]
    [DataRow( "int x = new List<int[]>[0];", "A variable of type 'int' can't be set to a value of type 'List<int[]>[]'." )]
    [DataRow( "int x = new int[1, 1];", "A variable of type 'int' can't be set to a value of type 'int[,]'." )]
    [DataRow( "int x = ( 1, \"a\" );", "A variable of type 'int' can't be set to a value of type '( int, string )'." )]
    [DataRow( "int x = ( 1, 2, 3, 4, 5, 6, 7, 8 );", "A variable of type 'int' can't be set to a value of type '( int, int, int, int, int, int, int, int )'." )]
    [DataRow( "int x = ( 1, 2, 3, 4, 5, 6, 7, 8, 9 );", "A variable of type 'int' can't be set to a value of type '( int, int, int, int, int, int, int, int, int )'." )]
    [DataRow( "int x = new Dictionary<string, int>().GetEnumerator();", "A variable of type 'int' can't be set to a value of type 'Dictionary<string, int>.Enumerator'." )]
    [DataRow( "int x = DateTime.Now;", "A variable of type 'int' can't be set to a value of type 'DateTime'." )]
    [DataRow( "if ( 5 ) { 1; }", "A condition needs a 'bool', but this is an 'int'." )]
    [DataRow( "byte b = 300;", "300 doesn't fit in a 'byte'." )]
    [DataRow( "int i = 5000000000;", "5000000000 doesn't fit in an 'int'." )]
    public void AType_ShouldBeWritten_AsInAScript( string script, string expected ) => AssertError( script, expected );

    [TestMethod]
    [DataRow( "\"abc\".Lenght;", "Member 'Lenght' not found on type 'string'. Did you mean 'Length'?" )]
    [DataRow( "\"abc\".length;", "Member 'length' not found on type 'string'. Did you mean 'Length'?" )]
    [DataRow( "var l = new List<int>(); l.add( 1 );", "Method 'add' not found on type 'List<int>'. Did you mean 'Add'?" )]
    [DataRow( "Math.Sqr( 4 );", "Method 'Sqr' not found on type 'Math'. Did you mean 'Sqrt'?" )]
    [DataRow( "Enumerable.Range( 1, 5 ).Wher( x => x > 1 );", "Method 'Wher' not found on type 'IEnumerable<int>'. Did you mean 'Where'?" )]
    [DataRow( "var a = new[] { 1 }; a.Count;", "Member 'Count' not found on type 'int[]'. Did you mean 'Length'?" )]
    [DataRow( "var l = new List<int>(); l.Length;", "Member 'Length' not found on type 'List<int>'. Did you mean 'Count'?" )]
    [DataRow( "new Exception() { HelpLnk = \"a\" };", "Member 'HelpLnk' not found on type 'Exception'. Did you mean 'HelpLink'?" )]
    [DataRow( "var x = 5; x.Foo;", "Member 'Foo' not found on type 'int'." )]
    [DataRow( "var x = 5; x.Wher();", "Method 'Wher' not found on type 'int'." )]
    [DataRow( "var total = 5; totl + 1;", "The name 'totl' does not exist. Did you mean 'total'?" )]
    [DataRow( "var X = 5; x;", "The name 'x' does not exist. Did you mean 'X'?" )]
    [DataRow( "var x = 5; y;", "The name 'y' does not exist." )]
    [DataRow( "Mth.Sqrt( 4 );", "The name 'Mth.Sqrt' does not exist. Did you mean 'Math'?" )]
    [DataRow( "new Lisst<int>();", "The type 'Lisst<int>' does not exist. Did you mean 'List'?" )]
    [DataRow( "new List<strng>();", "The type 'List<strng>' does not exist. Did you mean 'string'?" )]
    [DataRow( "new Joiner();", "The type 'Joiner' does not exist." )]
    [DataRow( "Enumerable.Empty<int>().FirstOrDefalt();", "Method 'FirstOrDefalt' not found on type 'IEnumerable<int>'. Did you mean 'FirstOrDefault'?" )]
    [DataRow( "Enumerable.Empty<int>().FristOrDefalt();", "Method 'FristOrDefalt' not found on type 'IEnumerable<int>'. Did you mean 'FirstOrDefault'?" )]
    [DataRow( "new Foo();", "The type 'Foo' does not exist." )]
    [DataRow( "x.y.z;", "The name 'x.y.z' does not exist." )]
    [DataRow( "System.Timers.Timer t = null;", "The name 'System.Timers.Timer' does not exist." )]
    [DataRow( "nameof( totl );", "The name 'totl' does not exist." )]
    public void AName_ShouldSuggest_TheOneThatComesClose( string script, string expected ) => AssertError( script, expected );

    [TestMethod]
    [DataRow( "Enumerable.Range( 1, 5 ).Where( x => x + 1 );", "The method 'Where' of 'IEnumerable<int>' can't be called with 'x => ...'. 'x => ...' gives an 'int', but it has to give a 'bool'." )]
    [DataRow( "Enumerable.Range( 1, 5 ).Select( ( a, b, c ) => 1 );", "The method 'Select' of 'IEnumerable<int>' can't be called with '( a, b, c ) => ...'." )]
    [DataRow( "Func<int, int> f = ( a, b ) => a;", "The lambda '( a, b ) => ...' can't be a 'Func<int, int>'. It has 2 parameters, and needs 1." )]
    [DataRow( "Func<int, int, int> f = a => a;", "The lambda 'a => ...' can't be a 'Func<int, int, int>'. It has 1 parameter, and needs 2." )]
    [DataRow( "Func<int, int> f = x => \"a\";", "The lambda 'x => ...' can't be a 'Func<int, int>'. It gives a 'string', and has to give an 'int'." )]
    [DataRow( "\"a\".PadLeft( [] );", "The method 'PadLeft' of 'string' can't be called with '[]'." )]
    public void ALambda_ShouldSay_WhatIsWrongWithIt( string script, string expected ) => AssertError( script, expected );

    [TestMethod]
    [DataRow( "class A { }", "XS has no 'class'. A script can't declare a type. It uses the ones that the host has, tuples, and objects such as 'new { Id = 1 }'." )]
    [DataRow( "public int x = 5;", "XS has no 'public'. Leave it out." )]
    [DataRow( "static int F() => 1;", "XS has no 'static'. Leave it out." )]
    [DataRow( "this.X;", "XS has no 'this'." )]
    [DataRow( "var q = from x in new[] { 1 } select x;", "XS has no 'from'. Use methods such as 'Where' and 'Select'." )]
    [DataRow( "from + 1;", "The name 'from' does not exist." )]
    [DataRow( "var x = 1; if ( x = 1 ) { }", "A condition needs a 'bool', but this is an 'int'. Did you mean '=='?" )]
    [DataRow( "var x = 5; x == 5 and true;", "'and' joins patterns, as in 'x is > 1 and < 5'. Use '&&' between conditions." )]
    [DataRow( "if ( 1 == 1 or 2 == 2 ) 1;", "'or' joins patterns, as in 'x is 1 or 2'. Use '||' between conditions." )]
    [DataRow( "var x;", "A variable declared with 'var' needs a value, as in 'var x = 1;'." )]
    [DataRow( "var a = { 1, 2 };", "'var' needs a list in brackets, as in 'var a = [1, 2];'." )]
    public void AWordOfCSharp_ShouldSay_WhatToDoInstead( string script, string expected ) => AssertError( script, expected );

    // None of these words is taken from a script that uses it as a name

    [TestMethod]
    [DataRow( "var from = 2; from + 1;", 3 )]
    [DataRow( "var record = 3; record;", 3 )]
    [DataRow( "var and = 3; and;", 3 )]
    [DataRow( "var x = { int a = 1, b = 2; a + b; }; x;", 3 )]
    [DataRow( "int[] a = { 1, 2 }; a.Length + 1;", 3 )]
    public void AWordOfCSharp_CanStillBeAName( string script, int expected ) =>
        Assert.AreEqual( expected, System.Linq.Expressions.Expression.Lambda<Func<int>>( Xs.Parse( script ) ).Compile()() );

    [TestMethod]
    public void TwoTypesWithOneName_ShouldKeepTheirNamespaces()
    {
        var error = new SyntaxException( $"A '{typeof( System.Timers.Timer )}' is no '{typeof( System.Threading.Timer )}'." );
        Assert.StartsWith( "A 'System.Timers.Timer' is no 'System.Threading.Timer'.", error.Message );
    }

    private static void AssertError( string script, string expected )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        Assert.AreEqual( expected, error.Message.Split( '\n' )[0] );
    }
}
