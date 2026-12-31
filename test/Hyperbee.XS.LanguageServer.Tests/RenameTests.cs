using Hyperbee.XS.LanguageServer.Analysis;
using Hyperbee.XS.LanguageServer.Names;

namespace Hyperbee.XS.LanguageServer.Tests;

[TestClass]
public class RenameTests
{
    [TestMethod]
    [DataRow( "var «x» = 1;\nx + x;", "var y = 1;\ny + y;" )]
    [DataRow( "var x = 1;\n{ var «x» = 2; x; }\nx;", "var x = 1;\n{ var y = 2; y; }\nx;" )]
    [DataRow( "var «x» = 1;\n{ var x = 2; x; }\nx;", "var y = 1;\n{ var x = 2; x; }\ny;" )]
    [DataRow( "var «x» = 1;\n$\"x {x} {x:D2}\" + `x {x}` + \"x\"; // x", "var y = 1;\n$\"x {y} {y:D2}\" + `x {y}` + \"x\"; // x" )]
    [DataRow( "[1].Select( «x» => x + 1 ).Sum( x => x );", "[1].Select( y => y + 1 ).Sum( x => x );" )]
    [DataRow( "int F( int «a», int b = 1 ) => a + b;\nF( b: 2, a: 1 );", "int F( int y, int b = 1 ) => y + b;\nF( b: 2, y: 1 );" )]
    [DataRow( "var «x» = 1;\nint F( int x ) => x;\nF( x: x );", "var y = 1;\nint F( int x ) => x;\nF( x: y );" )]
    [DataRow( "F();\nint «F»() => 1;", "y();\nint y() => 1;" )]
    [DataRow( "«x»: 1;\nvar x = 1;\nif ( x > 1 ) goto x;", "y: 1;\nvar x = 1;\nif ( x > 1 ) goto y;" )]
    [DataRow( "var x = 1;\nnameof( «x» );", "var y = 1;\nnameof( y );" )]
    [DataRow( "var «Length» = 1;\n\"a\".Length + Length;", "var y = 1;\n\"a\".Length + y;" )]
    [DataRow( "var «x» = 1;\nvar o = new { x };\no.x;", "var y = 1;\nvar o = new { x = y };\no.x;" )]
    [DataRow( "var «x» = 1;\nnew { x, z = x };", "var y = 1;\nnew { x = y, z = y };" )]
    [DataRow( "var «x» = 1;\nvar t = ( x, 2 );\nt.x;", "var y = 1;\nvar t = ( x: y, 2 );\nt.x;" )]
    [DataRow( "var «x» = 1;\nvar t = ( x, 2 );\nt.Item1;", "var y = 1;\nvar t = ( y, 2 );\nt.Item1;" )]
    [DataRow( "{ var y = 1; y; }\n{ var «x» = 2; x; }", "{ var y = 1; y; }\n{ var y = 2; y; }" )]
    [DataRow( "var ( «x», z ) = ( 1, 2 );\n( x, z ) = ( z, x );\nx;", "var ( y, z ) = ( 1, 2 );\n( y, z ) = ( z, y );\ny;" )]
    [DataRow( "object o = 1;\no is int «x» && x > 0;", "object o = 1;\no is int y && y > 0;" )]
    public void Rename_ShouldChangeEachUse( string marked, string expected )
    {
        var (text, start, _) = Script.Read( marked );
        var renaming = new ScriptDocument().Rename( text, start, "y" );

        Assert.IsNull( renaming.Refusal );
        Assert.AreEqual( expected, Renamer.Apply( text, renaming.Edits ) );
    }

    [TestMethod]
    [DataRow( "var «x» = 1;", "", "'' can't be a name." )]
    [DataRow( "var «x» = 1;", "1a", "'1a' can't be a name." )]
    [DataRow( "var «x» = 1;", "a b", "'a b' can't be a name." )]
    [DataRow( "var «x» = 1;", "a;b", "'a;b' can't be a name." )]
    [DataRow( "var «x» = 1;", "_", "'_' can't be a name." )]
    [DataRow( "var «x» = 1;", "if", "'if' can't be a name." )]
    [DataRow( "var «x» = 1;", "int", "'int' can't be a name." )]
    [DataRow( "var «x» = 1;", "true", "'true' can't be a name." )]
    [DataRow( "var «x» = 1;", "null", "'null' can't be a name." )]
    [DataRow( "var «x» = 1;", "foreach", "'foreach' can't be a name." )]
    [DataRow( "var «x» = 1;", "await", "'await' can't be a name." )]
    [DataRow( "var «x» = 1;\nvar y = 2;", "y", "The script already has the name 'y' in line 2, and one of the two would then stand for the other." )]
    [DataRow( "var «x» = 1;\n[1].Select( y => x + y );", "y", "The script already has the name 'y' in line 2, and one of the two would then stand for the other.", DisplayName = "a use would get to another variable" )]
    [DataRow( "var y = 1;\n[1].Select( «x» => x + y );", "y", "The script already has the name 'y' in line 1, and one of the two would then stand for the other.", DisplayName = "another use would get to this variable" )]
    [DataRow( "a: 1;\n«b»: 2;\ngoto a;", "a", "The script already has the name 'a' in line 1, and one of the two would then stand for the other." )]
    [DataRow( "var x = 1;\n«x»;\nnope;", "y", "The script has an error, so not all uses of the name are known. The name 'nope' does not exist." )]
    [DataRow( "Math.«PI»;", "y", "Only a variable, a function, a parameter or a label of the script can get another name." )]
    public void Rename_ShouldBeRefused( string marked, string newName, string refusal )
    {
        var (text, start, _) = Script.Read( marked );
        var renaming = new ScriptDocument().Rename( text, start, newName );

        Assert.AreEqual( refusal, renaming.Refusal );
        Assert.IsEmpty( renaming.Edits );
    }

    [TestMethod]
    public void Rename_ShouldBeRefused_WhenATypeWouldBecomeAVariable()
    {
        var renaming = new ScriptDocument().Rename( "var x = 1;\nMath.Abs( x );", 4, "Math" );

        Assert.StartsWith( "With the name 'Math', the script would mean something else.", renaming.Refusal );
        Assert.IsEmpty( renaming.Edits );
    }
}
