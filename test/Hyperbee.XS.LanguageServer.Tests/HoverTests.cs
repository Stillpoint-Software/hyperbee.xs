using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Tests;

[TestClass]
public class HoverTests
{
    private const string Function = "int Area( int width, int height = 2 ) { return width * height; }\n";

    // The pointer is on the word between the marks

    [TestMethod]
    [DataRow( "var x = 1;\n«x» + 1;", "int x" )]
    [DataRow( "var «x» = 1;\nx;", "int x" )]
    [DataRow( "«var» x = new List<int>();", "List<int> x" )]
    [DataRow( "List<string> «names» = null;", "List<string> names" )]
    [DataRow( "int[] «n» = [1];", "int[] n" )]
    [DataRow( "int? «n» = 1;", "int? n" )]
    [DataRow( "nint n = 5;\nvar «m» = n * 2;", "nint m" )]
    [DataRow( "nuint n = 5;\nvar «m» = n >> 1;", "nuint m" )]
    [DataRow( "nint n = 5;\nlong «m» = -n;", "long m" )]
    [DataRow( "nint? «n» = null;", "nint? n" )]
    [DataRow( "var p = new KeyValuePair<int, int>( 1, 2 );\nvar «same» = p == p;", "bool same" )]
    [DataRow( "var p = ( id: 1, name: \"a\" );\n«p»;", "( int id, string name ) p" )]
    [DataRow( "var p = ( id: 1, name: \"a\" );\np.«name»;", "string name (Item2)" )]
    [DataRow( "var o = new { Count = 1 };\no.«Count»;", "int Count" )]
    [DataRow( "foreach ( var «i» in new[] { 1L } ) { i; }", "long i" )]
    [DataRow( "for ( var «i» = 0; i < 3; i++ ) { }", "int i" )]
    [DataRow( "try { 1; } catch ( Exception «e» ) { e.Message; }", "Exception e" )]
    [DataRow( "var ( «a», b ) = ( 1, \"x\" );\na;", "int a" )]
    [DataRow( "[1, 2].Select( «n» => n + 1 );", "int n" )]
    [DataRow( "[1, 2].Select( n => «n» + 1 );", "int n" )]
    [DataRow( "var f = ( int «n» ) => n + 1;", "int n" )]
    [DataRow( "var f = ( int n ) => n + 1;\n«f»( 1 );", "Func<int, int> f" )]
    [DataRow( Function + "«Area»( 1 );", "int Area( int width, int height = 2 )" )]
    [DataRow( "int «Area»( int width ) { return width; }\nArea( 1 );", "int Area( int width )" )]
    [DataRow( "int Area( int «width» ) { return width; }\nArea( 1 );", "int width" )]
    [DataRow( "«Area»( 1 );\nint Area( int width ) => width;", "int Area( int width )" )]
    [DataRow( Function + "var height = \"a\";\nArea( «height»: 1, width: 1 );", "int height = 2" )]
    [DataRow( Function + "var height = 5L;\nArea( 1, (int) «height» );", "long height" )]
    [DataRow( "\"a\".«Length»;", "int string.Length" )]
    [DataRow( "\"a\".«Substring»( 1 );", "string string.Substring( int startIndex ) (+1 overload)" )]
    [DataRow( "Math.«PI»;", "double Math.PI" )]
    [DataRow( "«Math».PI;", "System.Math" )]
    [DataRow( "«System».Math.PI;", "namespace System" )]
    [DataRow( "new «List»<int>();", "System.Collections.Generic.List<T>" )]
    [DataRow( "DayOfWeek.«Friday»;", "DayOfWeek DayOfWeek.Friday" )]
    [DataRow( "new System.Globalization.NumberFormatInfo { «CurrencySymbol» = \"a\" };", "string NumberFormatInfo.CurrencySymbol" )]
    [DataRow( "var n = 1;\n$\"n is {«n»}\";", "int n" )]
    [DataRow( "var x = 1;\nnope;\n«x»;", "int x" )] // an error above
    [DataRow( "var x = 1;\n«x»;\nnope nope;", "int x" )] // and below
    public void Hover_ShouldDescribeAWord( string marked, string expected )
    {
        var (text, start, end) = Script.Read( marked );
        var document = new ScriptDocument();

        for ( var offset = start; offset <= end; offset += end - start )
        {
            var hover = document.Describe( text, offset );

            Assert.AreEqual( expected, hover?.Text );

            if ( !marked.Contains( "«var»" ) )
                Assert.AreEqual( (start, end), (hover!.Start, hover.End) );
        }
    }

    [TestMethod]
    [DataRow( "«nope»;" )]
    [DataRow( "\"a\".«Nope»;" )]
    [DataRow( "var x = 1;\n\"«x»\";" )]
    [DataRow( "var x = 1;\n// «x»" )]
    [DataRow( "«if» ( true ) { 1; }" )]
    [DataRow( "var x = «12»;" )]
    [DataRow( "1 «+» 2;" )]
    [DataRow( "«»" )]
    [DataRow( "package «Humanizer.Core»;" )]
    public void Hover_ShouldSayNothing( string marked )
    {
        var (text, start, _) = Script.Read( marked );
        Assert.IsNull( new ScriptDocument().Describe( text, start ) );
    }

    [TestMethod]
    public void Hover_ShouldAnswerAnywhere()
    {
        var text = DocSamples.All().MaxBy( sample => sample.Text.Length ).Text;
        var document = new ScriptDocument();

        for ( var offset = -1; offset <= text.Length + 1; offset += 7 )
            document.Describe( text, offset );
    }
}
