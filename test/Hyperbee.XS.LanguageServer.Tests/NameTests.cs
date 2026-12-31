using Hyperbee.XS.LanguageServer.Analysis;
using Hyperbee.XS.LanguageServer.Names;

namespace Hyperbee.XS.LanguageServer.Tests;

[TestClass]
public class NameTests
{
    // Each name gets the number of its declaration, in the order of the script. A 0 is a name of the host.

    [TestMethod]
    [DataRow( "var x¹ = 1;\nx¹ + x¹;" )]
    [DataRow( "int x¹ = 1, y² = x¹;\ny²;" )]
    [DataRow( "const int k¹ = 1;\nk¹;" )]
    [DataRow( "var x¹ = 1;\n{ var x² = 2; x²; }\nx¹;", DisplayName = "a block that hides a name" )]
    [DataRow( "var x¹ = 1;\nvar f² = () => { var x³ = x¹; return x³; };\nf²();", DisplayName = "a declaration that uses the name it hides" )]
    [DataRow( "Func<int, int> f¹ = null;\nf¹ = ( int n² ) => n² > 0 ? f¹( n² - 1 ) : 0;\nf¹( 1 );" )]
    [DataRow( "var k¹ = 1;\n[1, 2].Select( n² => n² + k¹ ).Sum();" )]
    [DataRow( "[1, 2].Aggregate( ( a¹, b² ) => a¹ + b² );" )]
    [DataRow( "[1, 2].Select( n¹ => new[] { 3 }.Select( m² => m² + n¹ ).Sum() ).Sum( n³ => n³ );" )]
    [DataRow( "[1, 2].Select( ( n¹, _ ) => { var d² = n¹ * 2; return d²; } ).Sum();" )]
    [DataRow( "F¹( 1 );\nint F¹( int a² ) => a² + G³( a² );\nint G³( int b⁴ ) => b⁴;", DisplayName = "functions below" )]
    [DataRow( "int F¹( int a², int b³ = 2 ) => a² + b³;\nvar b⁴ = 1;\nF¹( b³: b⁴, a²: 2 );", DisplayName = "named arguments" )]
    [DataRow( "void F¹( ref int a² ) { a²++; }\nvar x³ = 1;\nF¹( ref x³ );" )]
    [DataRow( "if ( int.TryParse( \"1\", out var n¹ ) ) n¹;" )]
    [DataRow( "if ( int.TryParse( \"1\", out int n¹ ) && n¹ > 0 ) n¹;" )]
    [DataRow( "object o¹ = 1;\nif ( o¹ is int n² && n² > 0 ) n²;" )]
    [DataRow( "object o¹ = \"a\";\no¹ is string { Length: var n² } s³ ? n² + s³.Length : 0;" )]
    [DataRow( "var t¹ = ( 1, 2 );\nt¹ is ( var a², { } b³ ) ? a² + b³ : 0;" )]
    [DataRow( "var t¹ = ( 1, 2 );\nt¹ is var ( a², b³ ) ? a² + b³ : 0;" )]
    [DataRow( "var l¹ = [1, 2, 3];\nl¹ is [var a², .. var r³] all⁴ ? a² + r³.Count + all⁴.Count : 0;" )]
    [DataRow( "object o¹ = 1;\nswitch ( o¹ ) { case int n² when n² > 1: n²; break; case string s³: s³; break; }" )]
    [DataRow( "object o¹ = 1;\no¹ switch { int n² => n², string s³ when s³.Length > 0 => 1, _ => 0 };" )]
    [DataRow( "var ( a¹, ( b², _ ) ) = ( 1, ( 2, 3 ) );\na¹ + b²;" )]
    [DataRow( "( int a¹, var b² ) = ( 1, 2 );\n( a¹, b² ) = ( b², a¹ );\na¹;" )]
    [DataRow( "var a¹ = 1;\n( a¹, var b² ) = ( 2, a¹ );\nb²;" )]
    [DataRow( "foreach ( var i¹ in [1, 2] ) i¹;" )]
    [DataRow( "foreach ( long i¹ in [1, 2] ) i¹;" )]
    [DataRow( "foreach ( var ( a¹, b² ) in [( 1, 2 )] ) a¹ + b²;" )]
    [DataRow( "var i¹ = [1];\nforeach ( var x² in i¹ ) { x²; }\nforeach ( var x³ in i¹ ) x³;" )]
    [DataRow( "for ( var i¹ = 0; i¹ < 3; i¹++ ) i¹;\nfor ( var i² = 0; i² < 3; i²++ ) i²;" )]
    [DataRow( "var n¹ = 0;\nwhile ( ( var i² = n¹++ ) < 3 ) i²;" )]
    [DataRow( "var n¹ = 0;\ndo { n¹++; } while ( ( var i² = n¹ ) < 3 && i² > 0 );" )]
    [DataRow( "using ( var m¹ = new System.IO.MemoryStream() ) { m¹.Length; }" )]
    [DataRow( "using var m¹ = new System.IO.MemoryStream();\nm¹.Length;" )]
    [DataRow( "using System.IO.MemoryStream m¹ = new System.IO.MemoryStream();\nm¹.Length;" )]
    [DataRow( "try { 1; } catch ( ArgumentException e¹ ) when ( e¹.Message == \"a\" ) { e¹; } catch ( Exception e² ) { e²; }" )]
    [DataRow( "var n¹ = 1;\n$\"n is {n¹} and {n¹:D2}\" + `{n¹}`;" )]
    [DataRow( "var x¹ = 1;\nnameof( x¹ ) + nameof( x¹.CompareTo );" )]
    [DataRow( "var i¹ = 0;\nagain²:\ni¹++;\nif ( i¹ < 3 ) goto again²;\ngoto end³;\nend³: i¹;", DisplayName = "labels" )]
    [DataRow( "var x¹ = 1;\nx²: x¹++;\nif ( x¹ < 3 ) goto x²;", DisplayName = "a label with the name of a variable" )]
    [DataRow( "var Length¹ = 1;\n\"a\".Length + Length¹;", DisplayName = "a member with the name of a variable" )]
    [DataRow( "var x¹ = 1;\nvar o² = new { x¹, y = x¹ };\no².x;" )]
    [DataRow( "var x¹ = 1;\nvar t² = ( x¹, y: 2 );\nt².x + t².y;" )]
    [DataRow( "var Capacity¹ = 1;\nnew List<int> { Capacity = Capacity¹ };" )]
    [DataRow( "var x¹ /* x */ = 1;\nx¹; // x" )]
    [DataRow( "int x¹ /* x */ = 1;\nx¹;" )]
    [DataRow( "[1].Select( ( x¹ /* x */ ) => x¹ ).Sum();" )]
    [DataRow( "foreach ( var x¹ /* x */ in /* x */ [1] ) x¹;" )]
    [DataRow( "object o¹ = 1;\no¹ is int n² /* n */ && n² > 0;" )]
    [DataRow( "if ( int.TryParse( \"1\", out var n¹ /* n */ ) ) n¹;" )]
    [DataRow( "async { var a¹ = await Task.FromResult( 1 ); a¹; };" )]
    [DataRow( "enumerable { foreach ( var a¹ in [1] ) yield a¹; };" )]
    [DataRow( "var g¹ = new object();\nlock ( g¹ ) { g¹; }" )]
    [DataRow( "var a¹ = new[] { 1, 2 };\nvar i² = 0;\na¹[i²] += a¹[^1];\na¹[i²..].Length;" )]
    [DataRow( "var x¹ = 1;\nx¹ > 0 ? x¹ : -x¹;" )]
    [DataRow( "var x¹ = 1;\n(x¹) + (int) x¹;" )]
    public void Names_ShouldKnowTheirDeclaration( string marked )
    {
        var text = string.Concat( marked.Where( letter => !Numbers.Contains( letter ) ) );
        var table = new ScriptDocument().ReadNames( text );

        Assert.IsNull( table.Error, table.Error?.Message );
        Assert.AreEqual( marked, Mark( text, table ) );
    }

    private const string Numbers = "⁰¹²³⁴⁵⁶⁷⁸⁹";

    private static string Mark( string text, NameTable table )
    {
        var declarations = table.Names.Where( name => name.Declaration == name.Offset ).Select( name => name.Offset ).ToList();
        var order = new List<int>();

        foreach ( var name in table.Names.Where( name => name.Declaration >= 0 ) )
        {
            if ( !order.Contains( name.Declaration ) )
                order.Add( name.Declaration );
        }

        foreach ( var name in Enumerable.Reverse( table.Names ) )
        {
            Assert.AreEqual( name.Name, text.Substring( name.Offset, name.Name.Length ) );
            Assert.IsTrue( name.Declaration < 0 || declarations.Contains( name.Declaration ) );
            text = text.Insert( name.Offset + name.Name.Length, Numbers[order.IndexOf( name.Declaration ) + 1].ToString() );
        }

        return text;
    }
}
