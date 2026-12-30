using System.Linq.Expressions;

namespace Hyperbee.XS.Extensions.Tests;

// Where a mistake is: the part of the script that a person has to change. The marked part starts at the
// place that the exception has, that "xs run" prints, and that an editor underlines.

[TestClass]
public class ErrorPlaceTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "int F( int a ) => a;\n«F»( \"x\" );" )]
    [DataRow( "int F( int a ) => a;\n«F»();" )]
    [DataRow( "int F( int a ) => a;\nF( 1, «2» );" )]
    [DataRow( "int F( int a ) => a;\nF( «b»: 1 );" )]
    [DataRow( "int F( int a, int b ) => a;\nF( a: 1, «a»: 2 );" )]
    [DataRow( "var f = ( int a ) => a;\n«f»( \"x\" );" )]
    [DataRow( "var f = ( int a ) => a;\n«f»();" )]
    [DataRow( "var x = 1;\n«x»( 2 );" )]
    [DataRow( "int.TryParse( \"1\", out «1» );" )]
    public void ACall_ShouldBeMarked_WhereItIs( string marked ) => AssertPlace( marked );

    [TestMethod]
    [DataRow( "int F() { return «\"a\"»; }\nF();" )]
    [DataRow( "throw «1»;" )]
    [DataRow( "foreach ( var x in «1» ) { }" )]
    [DataRow( "using ( var x = «1» ) { }" )]
    [DataRow( "switch ( 1 ) { case «\"a\"»: 1; break; }" )]
    [DataRow( "new int[«-1»];" )]
    public void AStatement_ShouldBeMarked_WhereItIs( string marked ) => AssertPlace( marked );

    // A host can read it

    [TestMethod]
    [DataRow( "throw «1»;" )]
    [DataRow( "object o = null;\no ?? throw «1»;" )]
    [DataRow( "foreach ( var x in «1» ) { }" )]
    [DataRow( "var a = new int[2];\na[«\"x\"»];" )]
    [DataRow( "var d = new Dictionary<string, int>();\nd[«1»];" )]
    [DataRow( "int F( int a ) => a;\n«F»( \"x\" );" )]
    public void AMistake_ShouldKeepItsInnerException( string marked ) => Assert.IsInstanceOfType<InvalidOperationException>( AssertPlace( marked ).InnerException );

    [TestMethod]
    [DataRow( "1 is «\"a\"»;" )]
    [DataRow( "1 is «null»;" )]
    [DataRow( "1 switch { «\"a\"» => 1, _ => 2 };" )]
    [DataRow( "var x = 2;\n1 is «x»;" )]
    [DataRow( "1 is > «\"a\"»;" )]
    [DataRow( "var l = new List<int>();\nl.Add( 1 ).«Foo»;" )]
    public void APattern_ShouldBeMarked_WhereItIs( string marked ) => AssertPlace( marked );

    [TestMethod]
    [DataRow( "new List<«Foo»>();" )]
    [DataRow( "\"a\" is { «Foo»: 1 };" )]
    public void AnUnknownNameInside_ShouldBeMarked_WhereItIs( string marked ) => AssertPlace( marked );

    [TestMethod]
    [DataRow( "var a = new int[2];\na[«\"x\"»];" )]
    [DataRow( "var d = new Dictionary<string, int>();\nd[«1»];" )]
    public void AnIndex_ShouldBeMarked_WhereItIs( string marked ) => AssertPlace( marked );

    [TestMethod]
    [DataRow( "«1» ? 2 : 3;" )]
    public void AnOperand_ShouldBeMarked_WhereItIs( string marked ) => AssertPlace( marked );

    // More than one place can be the mistake: in int x = "a", it can be the int or the "a"

    [TestMethod]
    [DataRow( "«int» x = \"a\";" )]
    [DataRow( "«string» s = 1;" )]
    [DataRow( "«int» x = 1 + 2 + 1.5m;" )]
    [DataRow( "«bool» b = 1;" )]
    [DataRow( "«List»<int> l = \"a\";" )]
    [DataRow( "«byte» b = 300;" )]
    [DataRow( "«int»[] a = [1, \"b\"];" )]
    [DataRow( "int x = 1;\n«x» = \"a\";" )]
    [DataRow( "var x = 1;\n«x» += \"a\";" )]
    [DataRow( "«var» a = [];" )]
    [DataRow( "«var» x = default;" )]
    [DataRow( "«var» f = x => x;" )]
    [DataRow( "«var» ( a, b ) = 1;" )]
    [DataRow( "«var» ( a, b ) = ( 1, 2, 3 );" )]
    [DataRow( "void F() { «return» 1; }\nF();" )]
    [DataRow( "switch ( 1 ) { case 1: 1; break; «case» 1: 2; break; }" )]
    [DataRow( "try { 1; } catch ( Exception ) { 2; } «catch» ( ArgumentException ) { 3; }" )]
    [DataRow( "\"a\".«Substring»( start: 1 );" )]
    [DataRow( "1«+»+;" )]
    [DataRow( "switch ( 1 ) { case > 1: 1; break; «case» null: 2; break; }" )]
    public void AMistakeWithTwoPlaces_ShouldStay_WhereItWas( string marked ) => AssertPlace( marked );

    [TestMethod]
    [DataRow( "«\"abc\"».Length = 1;" )]
    [DataRow( "«\"a»\n;" )]
    [DataRow( "( 1, 2 ) is «(» 1, 2, 3 );" )]
    [DataRow( "«(»DateTime) 1;" )]
    [DataRow( "1 is «[»1];" )]
    [DataRow( "«1» switch { 1 => 1, _ => \"a\" };" )]
    [DataRow( "[1].«Where»( x => x );" )]
    [DataRow( "async {\n    var a = «await» 1;\n    a;\n};" )]
    [DataRow( "«await» 1;" )]
    [DataRow( "«true» ? 1 : \"a\";" )]
    [DataRow( "var a = [1];\na[«^»\"x\"];" )]
    [DataRow( "var x = 1 «+»;" )]
    [DataRow( "var x = 1«»\nvar y = 2;" )]
    [DataRow( "var x = new «Uri»( \"http://a\" ) { Foo = 1 };" )]
    [DataRow( "/* a«»" )]
    [DataRow( "1 «+» * 2;" )]
    [DataRow( "1; «}»" )]
    [DataRow( "[1, 2«;»" )]
    [DataRow( "«f»( 1, );" )]
    [DataRow( "for«» ( var i = 0; i < 3 ) { }" )]
    [DataRow( "if«» true { 1; }" )]
    [DataRow( "int F( int «)» => 1;" )]
    [DataRow( "new int[«;»" )]
    [DataRow( "switch ( 1 ) { «1»; }" )]
    [DataRow( "try «{» 1; }" )]
    [DataRow( "var«» 1x = 2;" )]
    [DataRow( "var«» = 1;" )]
    [DataRow( "x =>«»" )]
    [DataRow( "{ 1;«» " )]
    [DataRow( "\"a\" «-» 1;" )]
    [DataRow( "\"a\".«Substring»( \"b\" );" )]
    [DataRow( "\"a\".«Substring»();" )]
    [DataRow( "$\"a {1«\";»" )]
    [DataRow( "$\"{«nope»}\";" )]
    [DataRow( "( 1, 2 ) «=»= ( 1, 2, 3 );" )]
    [DataRow( "1 «&»& true;" )]
    [DataRow( "1 «/» 0;" )]
    [DataRow( "1 «=»= \"a\";" )]
    [DataRow( "1 «?»? 2;" )]
    [DataRow( "1 «with» { a = 2 };" )]
    [DataRow( "Math.«Foo»( 1 );" )]
    [DataRow( "Math.«Max»( 1, \"a\" );" )]
    [DataRow( "[1, ..«2»];" )]
    [DataRow( "[1].Select( x => x.«Foo» );" )]
    [DataRow( "const int c = 1;\n«c» = 2;" )]
    [DataRow( "do { 1; } while ( «1» );" )]
    [DataRow( "for ( var i = 0; «i»; i++ ) { }" )]
    [DataRow( "goto «nope»;" )]
    [DataRow( "if ( true )\n{\n    var a = 1;\n    a.«Foo»;\n}" )]
    [DataRow( "if ( «1» ) { 2; }" )]
    [DataRow( "int F() { «return»; }\nF();" )]
    [DataRow( "lock ( «1» ) { }" )]
    [DataRow( "new { a = 1, «a» = 2 };" )]
    [DataRow( "new { «1» };" )]
    [DataRow( "new «Foo»();" )]
    [DataRow( "new «Uri»( 1, 2, 3 );" )]
    [DataRow( "true «&»& 1;" )]
    [DataRow( "try { 1; } catch ( «int» e ) { }" )]
    [DataRow( "var a = 1;\nvar b = \"x\";\nvar c = 5;\nc + a «*» b;" )]
    [DataRow( "var a = 1;\nvar b = a + «c» + a;" )]
    [DataRow( "var a = 1;\nvar r = Math.Max(\n    a,\n    «nope» );" )]
    [DataRow( "var a = 1;\nvar r = Math.«Max»(\n    a,\n    \"x\" );" )]
    [DataRow( "var a = [1];\na[«\"x\"»..];" )]
    [DataRow( "var a = true;\na «+» 1;" )]
    [DataRow( "var f = ( int x ) =>\n{\n    var a = x;\n    return a + «nope»;\n};" )]
    [DataRow( "var l = [1, 2, 3];\nl\n    .Where( x => x > 1 )\n    .Select( x => x.«Foo» )\n    .ToArray();" )]
    [DataRow( "var l = new List<int>();\nl.«Add»( \"a\" );" )]
    [DataRow( "var n = 0;\nint.«TryParse»( \"1\", n );" )]
    [DataRow( "var o = new object();\no «<» o;" )]
    [DataRow( "var o = new { a = 1 };\no with { a = «\"x\"» };" )]
    [DataRow( "var o = new { a = 1 };\no with { «b» = 2 };" )]
    [DataRow( "var p = ( a: 1, b: 2 );\np.«c»;" )]
    [DataRow( "var s = \"a\";\ns.Trim().«Foo»;" )]
    [DataRow( "var x = («1»;" )]
    [DataRow( "var x = 1;\n$\"{x:«Q9»}\";" )]
    [DataRow( "var x = 1;\nif ( «x» = 2 ) { 1; }" )]
    [DataRow( "var x = 1;\nvar «x» = 2;" )]
    [DataRow( "var x = 1;\nx.ToString().Length.«Foo».Bar;" )]
    [DataRow( "var x = 1;\nx.«Foo»();" )]
    [DataRow( "var x = 1;\nx.«Foo»;" )]
    [DataRow( "var x = 1;\nx«[»0];" )]
    [DataRow( "var x = 1;\n«y» + 1;" )]
    [DataRow( "while ( «\"a\"» ) { 1; }" )]
    [DataRow( "«!»1;" )]
    [DataRow( "«'ab'»;" )]
    [DataRow( "«-»\"a\";" )]
    [DataRow( "«1» = 2;" )]
    [DataRow( "«Foo» x = null;" )]
    [DataRow( "«Foo».Bar();" )]
    [DataRow( "«break»;" )]
    [DataRow( "«continue»;" )]
    [DataRow( "«foo»( 1 );" )]
    [DataRow( "«yield» 1;" )]
    public void AnotherMistake_ShouldStay_WhereItWas( string marked ) => AssertPlace( marked );

    // White space, comments and lines before it, and code inside other code

    [TestMethod]
    [DataRow( "foreach ( var x in\n    «1» ) { }" )]
    [DataRow( "int F()\n{\n    return\n        «\"a\"»;\n}\nF();" )]
    [DataRow( "int F( int a ) => a;\nF( 1, /* why */ «\"a\"», 3 );" )]
    [DataRow( "int F( int a ) => a;\nvar x = 1 + «F»( \"x\" );" )]
    [DataRow( "int F( int a ) => a;\nvar x = -«F»( \"x\" );" )]
    [DataRow( "int F( int a, int b = 2 ) => a;\nF( 1, 2, «3» );" )]
    [DataRow( "var l = [1];\nl.Select( x => { throw «1»; } );" )]
    [DataRow( "var l = [1];\nl.Where( x => { return x.«Foo»( \"a\" ); } );" )]
    [DataRow( "int.TryParse( \"1\", out   «1» );" )]
    [DataRow( "throw\n    «1»;" )]
    [DataRow( "object o = null;\no ?? throw «1»;" )]
    [DataRow( "new int[2, «-1»];" )]
    [DataRow( "new int[ «1.5» ];" )]
    [DataRow( "new int[2, «\"a\"», 1.5];" )]
    [DataRow( "int? n = 2;\nnew int[n, «\"a\"»];" )]
    [DataRow( "using var x = «1»;" )]
    [DataRow( "1 is not «\"a\"»;" )]
    [DataRow( "1 is 1 or «\"a\"»;" )]
    [DataRow( "1 is > 0 and < «\"a\"»;" )]
    [DataRow( "\"a\" is { Length: «\"b\"» };" )]
    [DataRow( "\"a\" is { Length.«Foo»: 1 };" )]
    [DataRow( "( 1, 2 ) is ( 1, «\"a\"» );" )]
    [DataRow( "1 is «string s»;" )]
    [DataRow( "new Dictionary<int, «Foo»>();" )]
    [DataRow( "new List<List<«Foo»>>();" )]
    [DataRow( "var a = new int[2];\na[ /* why */ «\"x\"» ];" )]
    [DataRow( "var a = new int[2, 2];\na«[»\"x\", 0];" )]
    [DataRow( "var a = new int[2];\na«[»1, 2];" )]
    [DataRow( "«1 + 2» ? 3 : 4;" )]
    [DataRow( "true && (\n    «1» ? 2 : 3 );" )]
    public void AMistake_ShouldBeMarked_InsideOtherCode( string marked ) => AssertPlace( marked );

    internal static SyntaxException AssertPlace( string marked )
    {
        var offset = marked.IndexOf( '«' );
        var script = marked.Replace( "«", "" ).Replace( "»", "" );

        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ), script );
        var before = script[..Math.Min( offset, script.Length )];
        var line = before.Count( character => character == '\n' ) + 1;
        var column = offset - (before.LastIndexOf( '\n' ) + 1) + 1;

        Assert.AreEqual( offset, error.Offset, $"{marked}\n{error.Message}" );
        Assert.AreEqual( (line, column), (error.Line, error.Column), marked );
        Assert.AreEqual( script, error.Buffer, marked );

        // The message ends with the line of the script, and a ^ under the place

        var printed = error.Message.Split( '\n' );

        Assert.AreEqual( $"({line} {column})", printed[^3], marked );

        if ( offset < script.Length && script[offset] != '\n' )
            Assert.AreEqual( column - 1, printed[^1].IndexOf( '^' ), marked );

        return error;
    }
}
