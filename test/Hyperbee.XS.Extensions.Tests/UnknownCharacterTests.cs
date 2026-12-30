using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A name has ASCII letters only. The error for any other letter says so, and marks the letter.
/// </summary>
[TestClass]
public class UnknownCharacterTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    // "^" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    [DataRow( "var ^\u00e9 = 5; \u00e9;", "\u00e9" )]
    [DataRow( "var caf^\u00e9 = 5;", "\u00e9" )]
    [DataRow( "var na^\u00efve = 5;", "\u00ef" )]
    [DataRow( "var ^\u65e5\u672c = 5;", "\u65e5" )]
    [DataRow( "int ^\u00e9 = 5;", "\u00e9" )]
    [DataRow( "int na^\u00efve = 5;", "\u00ef" )]
    [DataRow( "const int ^\u00e9 = 5;", "\u00e9" )]
    [DataRow( "^\u00e9 + 1;", "\u00e9" )]
    [DataRow( "1 + ^\u00e9;", "\u00e9" )]
    [DataRow( "^\u00e9;", "\u00e9" )]
    [DataRow( "^\u00e9 = 5;", "\u00e9" )]
    [DataRow( "Console.WriteLine( ^\u00e9 );", "\u00e9" )]
    [DataRow( "\"a\".^\u00e9;", "\u00e9" )]
    [DataRow( "\"a\".Length^\u00e9;", "\u00e9" )]
    [DataRow( "int F( int ^\u00e9 ) => 1;", "\u00e9" )]
    [DataRow( "int ^\u00e9( int a ) => 1;", "\u00e9" )]
    [DataRow( "( int ^\u00e9 ) => 1;", "\u00e9" )]
    [DataRow( "^\u00e9 => 1;", "\u00e9" )]
    [DataRow( "( ^\u00e9, b ) => 1;", "\u00e9" )]
    [DataRow( "var ( ^\u00e9, b ) = ( 1, 2 );", "\u00e9" )]
    [DataRow( "( int ^\u00e9, int b ) t = ( 1, 2 );", "\u00e9" )]
    [DataRow( "new { ^\u00e9 = 1 };", "\u00e9" )]
    [DataRow( "( ^\u00e9: 1, b: 2 );", "\u00e9" )]
    [DataRow( "foreach ( var ^\u00e9 in new[] { 1 } ) { }", "\u00e9" )]
    [DataRow( "for ( var ^\u00e9 = 0; ; ) { }", "\u00e9" )]
    [DataRow( "using var ^\u00e9 = new System.IO.MemoryStream();", "\u00e9" )]
    [DataRow( "5 is int ^\u00e9;", "\u00e9" )]
    [DataRow( "\"a\" is { ^\u00e9: 1 };", "\u00e9" )]
    [DataRow( "int.TryParse( \"1\", out var ^\u00e9 );", "\u00e9" )]
    [DataRow( "goto ^\u00e9;", "\u00e9" )]
    [DataRow( "^\u00e9: 5;", "\u00e9" )]
    [DataRow( "nameof( ^\u00e9 );", "\u00e9" )]
    [DataRow( "new ^\u00c9();", "\u00c9" )]
    [DataRow( "^\u00c9.Parse();", "\u00c9" )]
    [DataRow( "List<^\u00c9> l = null;", "\u00c9" )]
    [DataRow( "try { } catch ( Exception ^\u00e9 ) { }", "\u00e9" )]
    [DataRow( "new System.Text.StringBuilder { ^\u00e9 = 1 };", "\u00e9" )]
    [DataRow( "\"abc\".Substring( ^\u00e9: 1 );", "\u00e9" )]
    [DataRow( "var x = 5; x^\u00e9;", "\u00e9" )]
    [DataRow( "var x = 5^\u00e9;", "\u00e9" )]
    [DataRow( "var a = 1; a^\u00e9 + 1;", "\u00e9" )]
    [DataRow( "var ^\ud835\udcb3 = 5;", "\ud835\udcb3" )]
    [DataRow( "var caf^e\u0301 = 5;", "e\u0301" )]
    [DataRow( "var x = 1;\nvar y = $\"{x} {^\u00e9}\";", "\u00e9" )]
    [DataRow( "if ( true ) { var a = \"\u00e9\"; /* \u00e9 */ var b = ^\u00e9; }", "\u00e9" )]
    public void Letter_ShouldBeMarked_InAName( string marked, string letter ) =>
        AssertMistake( marked, $"'{letter}' can't be in a name. A name has the letters a to z and A to Z, digits and '_'." );

    [TestMethod]
    [DataRow( "var x = ^\u201ca\u201d;", "\u201c" )]
    [DataRow( "var x = 5 ^\u2013 3;", "\u2013" )]
    [DataRow( "var x = 5 ^\u00d7 3;", "\u00d7" )]
    [DataRow( "5 ^\u2260 3;", "\u2260" )]
    public void Character_ShouldBeMarked_WhenXsDoesNotKnowIt( string marked, string character ) =>
        AssertMistake( marked, $"XS has no '{character}'." );

    // Another mistake before the letter, or a letter that is in text or in a comment

    [TestMethod]
    [DataRow( "^nosuch + \u00e9;", "The name 'nosuch' does not exist." )]
    [DataRow( "^class \u00c9 { }", "XS has no 'class'." )]
    [DataRow( "^int x = \"a\"; var \u00e9 = 5;", "can't be set to" )]
    [DataRow( "\"a\" ^- 1 + \u00e9;", "The operator '-' can't be used" )]
    [DataRow( "var a = \"^\\\u00e9\";", "is not an escape" )]
    [DataRow( "var a = ^\"\u00e9;", "has no closing quote" )]
    [DataRow( "var a = ^'\u00e9a';", "Single quotes hold one character" )]
    [DataRow( "$\"{^nosuch} \u00e9\";", "The name 'nosuch' does not exist." )]
    [DataRow( "$\"{1 ^+} \u00e9\";", "has no closing '}'" )]
    [DataRow( "var x = 5^ 6 /* \u00e9 */;", "missing ';'" )]
    [DataRow( "var x = 5^ \"\u00e9\";", "missing ';'" )]
    [DataRow( "var x = 5^\n// \u00e9\nvar y = 6;", "missing ';'" )]
    public void AnotherMistake_ShouldKeepItsError( string marked, string message ) => AssertMistake( marked, message );

    [TestMethod]
    [DataRow( "\"\u00e9 \u65e5\";" )]
    [DataRow( "$\"\u00e9 {1} \u65e5\";" )]
    [DataRow( "'\u00e9';" )]
    [DataRow( "/* \u00e9 */ 1; // \u00e9" )]
    [DataRow( "`\u00e9 {1}`;" )]
    public void Text_ShouldTakeAnyCharacter( string script ) => Assert.IsNotNull( Xs.Parse( script ) );

    private static void AssertMistake( string marked, string message )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( marked.Replace( "^", "" ) ) );

        Assert.Contains( message, error.Message );
        Assert.AreEqual( marked.IndexOf( '^' ), error.Offset, error.Message );
    }
}
