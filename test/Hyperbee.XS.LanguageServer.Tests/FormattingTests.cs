using Hyperbee.XS.LanguageServer.Formatting;

namespace Hyperbee.XS.LanguageServer.Tests;

[TestClass]
public class FormattingTests
{
    private static string Format( string text, int size = 4, bool usesSpaces = true )
    {
        var result = ScriptFormatter.Apply( text, ScriptFormatter.Format( text, size, usesSpaces ) );

        Assert.AreEqual( result, ScriptFormatter.Apply( result, ScriptFormatter.Format( result, size, usesSpaces ) ), "The second time changes nothing." );
        return result;
    }

    [TestMethod]
    [DataRow( "if ( a )\n{\nb;\n  c;\n      }\nd;", "if ( a )\n{\n    b;\n    c;\n}\nd;" )]
    [DataRow( "if ( a ) {\nb;\n} else {\nc;\n}", "if ( a ) {\n    b;\n} else {\n    c;\n}" )]
    [DataRow( "if ( a )\n{\nb;\n}\n  else\n{\nc;\n}", "if ( a )\n{\n    b;\n}\nelse\n{\n    c;\n}" )]
    [DataRow( "if ( a )\nb;\nelse\nc;\nd;", "if ( a )\n    b;\nelse\n    c;\nd;" )]
    [DataRow( "while ( a )\n    if ( b )\n    {\n  c;\n    }", "while ( a )\n    if ( b )\n    {\n        c;\n    }" )]
    [DataRow( "var f = ( int x ) =>\n{\nx;\n};", "var f = ( int x ) =>\n{\n    x;\n};" )]
    [DataRow( "F( () => {\na;\n} );", "F( () => {\n    a;\n} );" )]
    [DataRow( "F( G( [\n1,\n2\n] ) );", "F( G( [\n    1,\n    2\n] ) );" )]
    [DataRow( "try {\na;\n}\ncatch ( Exception e ) {\nb;\n}\nfinally {\nc;\n}", "try {\n    a;\n}\ncatch ( Exception e ) {\n    b;\n}\nfinally {\n    c;\n}" )]
    [DataRow( "var a = [\n( x: 1, y: 2 ),\n( x: 3, y: 4 )\n];", "var a = [\n    ( x: 1, y: 2 ),\n    ( x: 3, y: 4 )\n];" )]
    [DataRow( "async {\nawait a;\n};", "async {\n    await a;\n};" )]
    public void Format_ShouldIndentByBrackets( string text, string expected ) => Assert.AreEqual( expected, Format( text ) );

    [TestMethod]
    [DataRow( "switch ( x ) {\ncase 1:\ncase 2:\na;\nbreak;\ndefault:\nb;\n}", "switch ( x ) {\n    case 1:\n    case 2:\n        a;\n        break;\n    default:\n        b;\n}" )]
    [DataRow( "switch ( x )\n{\ncase 1: {\na;\n}\ncase int n when n > 1: b;\n// end\n}", "switch ( x )\n{\n    case 1: {\n        a;\n    }\n    case int n when n > 1: b;\n        // end\n}" )]
    [DataRow( "var a = x switch {\n1 => 2,\n_ => 3\n};", "var a = x switch {\n    1 => 2,\n    _ => 3\n};" )]
    [DataRow( "{\nagain:\na = b ? 1 :\n2;\n}", "{\n    again:\n    a = b ? 1 :\n        2;\n}" )]
    [DataRow( "{\ndefault( int );\na;\n}", "{\n    default( int );\n    a;\n}" )]
    public void Format_ShouldKnowCasesAndLabels( string text, string expected ) => Assert.AreEqual( expected, Format( text ) );

    [TestMethod]
    [DataRow( "{\nvar a = b\n    .C()\n      .D();\n}", "{\n    var a = b\n        .C()\n          .D();\n}" )]
    [DataRow( "var a = b\n.C();", "var a = b\n    .C();" )]
    [DataRow( "{\nif ( a &&\n     b ) {\nc;\n}\n}", "{\n    if ( a &&\n         b ) {\n        c;\n    }\n}" )]
    [DataRow( "F( a,\n   b );", "F( a,\n   b );" )]
    [DataRow( "{\nvar a = new[] {\n1\n}\n;\n}", "{\n    var a = new[] {\n        1\n    }\n    ;\n}" )]
    [DataRow( "if ( a &&\n     b )\n{\nc;\n}", "if ( a &&\n     b )\n{\n    c;\n}" )]
    [DataRow( "a\n    .Select( x => {\n  x;\n} )\n    .ToList();", "a\n    .Select( x => {\n        x;\n    } )\n    .ToList();" )]
    public void Format_ShouldKeepTheShapeOfALongStatement( string text, string expected ) => Assert.AreEqual( expected, Format( text ) );

    [TestMethod]
    [DataRow( "{\nvar a = `x  \n  {  b  \n  }  \n y`;  \n}", "{\n    var a = `x  \n  {  b  \n  }  \n y`;\n}" )]
    [DataRow( "{\nvar a = `x\n{b}\n`;\n}", "{\n    var a = `x\n{b}\n`;\n}" )]
    [DataRow( "{\nvar a = @\"x  \n  y\";\n}", "{\n    var a = @\"x  \n  y\";\n}" )]
    [DataRow( "{\nvar a = \"\"\"\n   x  \n   \"\"\";\n}", "{\n    var a = \"\"\"\n   x  \n   \"\"\";\n}" )]
    [DataRow( "{\n/* a  \n  b  \n*/\nc; // d  \n}", "{\n    /* a  \n  b  \n*/\n    c; // d  \n}" )]
    [DataRow( "{\n// a {\nb;\n// c\n}", "{\n    // a {\n    b;\n    // c\n}" )]
    [DataRow( "var a = \"{\";\nb;", "var a = \"{\";\nb;" )]
    public void Format_ShouldLeaveTextAndCommentsAlone( string text, string expected ) => Assert.AreEqual( expected, Format( text ) );

    [TestMethod]
    [DataRow( "a;  \n   \n\t\nb;\t", "a;\n\n\nb;" )]
    [DataRow( "{\r\na;  \r\n}\r\n", "{\r\n    a;\r\n}\r\n" )]
    [DataRow( "  a;", "a;" )]
    [DataRow( "", "" )]
    [DataRow( "   ", "" )]
    public void Format_ShouldRemoveSpacesAtTheEnd_AndKeepLineBreaks( string text, string expected ) => Assert.AreEqual( expected, Format( text ) );

    [TestMethod]
    public void Format_ShouldUseTheSettingsOfTheEditor()
    {
        Assert.AreEqual( "{\n  {\n    a;\n  }\n}", Format( "{\n{\na;\n}\n}", size: 2 ) );
        Assert.AreEqual( "{\n\t{\n\t\ta;\n\t}\n}", Format( "{\n    {\n        a;\n    }\n}", usesSpaces: false ) );
        Assert.AreEqual( "{\n    a;\n}", Format( "{\n\ta;\n}" ) );
    }

    [TestMethod]
    [DataRow( "{\na;" )]
    [DataRow( "a; }\n  b;" )]
    [DataRow( "  var a = \"x;\n b;" )]
    [DataRow( "  /* a" )]
    [DataRow( "  F( [ );" )]
    public void Format_ShouldLeaveAScriptWithOpenBracketsAlone( string text ) => Assert.AreEqual( text, Format( text ) );

    [TestMethod]
    [Timeout( 30_000, CooperativeCancellation = true )]
    public void Format_ShouldTakeALongScript()
    {
        var text = "switch ( x ) {\n" + string.Concat( Enumerable.Range( 0, 10_000 ).Select( i => $"case {i}:\nF( {i}, `a{{x}}` ); // text\n" ) ) + "}\n";

        Assert.HasCount( 20_002, Format( text ).Split( '\n' )[..^1] );
        Assert.Contains( "\n    case 9999:\n        F( 9999,", Format( text ) );
    }

    [TestMethod]
    public void Format_ShouldWork_WithAnotherMistake() => Assert.AreEqual( "{\n    var a = ;\n}", Format( "{\nvar a = ;\n}" ) );
}
