using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Tests;

[TestClass]
public class DefinitionTests
{
    // The caret is in the word between the marks

    [TestMethod]
    [DataRow( "var x = 1;\n«x» + 1;", "var «x» = 1;\nx + 1;" )]
    [DataRow( "var «x» = 1;\nx + 1;", "var «x» = 1;\nx + 1;" )]
    [DataRow( "var x = 1;\n{ var x = 2; «x»; }", "var x = 1;\n{ var «x» = 2; x; }" )]
    [DataRow( "«F»( 1 );\nint F( int a ) => a;", "F( 1 );\nint «F»( int a ) => a;" )]
    [DataRow( "int F( int a ) => a;\nF( «a»: 1 );", "int F( int «a» ) => a;\nF( a: 1 );" )]
    [DataRow( "goto «end»;\nend: 1;", "goto end;\n«end»: 1;" )]
    [DataRow( "var x = 1;\n`{«x»}`;", "var «x» = 1;\n`{x}`;" )]
    [DataRow( "var x = 1;\n«x»;\nnope;", "var «x» = 1;\nx;\nnope;", DisplayName = "above an error" )]
    public void Definition_ShouldBeFound( string marked, string expected )
    {
        var (text, start, end) = Script.Read( marked );
        var (_, declared, declaredEnd) = Script.Read( expected );

        foreach ( var offset in new[] { start, end } )
        {
            var found = new ScriptDocument().FindDeclaration( text, offset );

            Assert.AreEqual( declared, found?.Offset );
            Assert.AreEqual( declaredEnd, declared + found!.Name.Length );
        }
    }

    [TestMethod]
    [DataRow( "«Math».PI;" )]
    [DataRow( "Math.«Abs»( 1 );" )]
    [DataRow( "var Length = 1;\n\"a\".«Length»;" )]
    [DataRow( "«var» x = 1;" )]
    [DataRow( "var x = 1; // «x»" )]
    [DataRow( "var x = 1;\n\"«x»\";" )]
    [DataRow( "new List<int> { «Capacity» = 1 };" )]
    [DataRow( "var x = 1;\nvar o = new { «x» = 2 };" )]
    [DataRow( "var x = 1;\n( «x»: 2, y: 3 );" )]
    [DataRow( "«nope»;" )]
    public void Definition_ShouldBeNothing_ForAnotherName( string marked )
    {
        var (text, start, _) = Script.Read( marked );

        Assert.IsNull( new ScriptDocument().FindDeclaration( text, start + 1 ) );
    }
}
