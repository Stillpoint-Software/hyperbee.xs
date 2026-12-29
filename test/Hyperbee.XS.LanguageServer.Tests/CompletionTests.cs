using Hyperbee.XS.LanguageServer.Analysis;
using Hyperbee.XS.LanguageServer.Completion;

namespace Hyperbee.XS.LanguageServer.Tests;

[TestClass]
public class CompletionTests
{
    // Variables

    [TestMethod]
    [DataRow( "var order = 1; |", "order" )]
    [DataRow( "var order = 1; ord|", "order" )]
    [DataRow( "var order = 1;\nvar b = 2 + or|", "order" )]
    [DataRow( "var order = 1; f( 1, |", "order" )]
    [DataRow( "var order = 1; new List<int> { 1, or|", "order" )]
    [DataRow( "var order = 1; if ( or|", "order" )]
    [DataRow( "var order = 1; if ( true ) or|", "order" )]
    [DataRow( "var order = 1; if ( true ) { or|", "order" )]
    [DataRow( "var order = 1; if ( true ) { 1; } else { or|", "order" )]
    [DataRow( "var order = 1; { { or|", "order" )]
    [DataRow( "var order = 1; $\"a {or|", "order" )]
    [DataRow( "var order = 1; `a {or|", "order" )]
    [DataRow( "var order = 1; $\"a {( or|", "order" )]
    [DataRow( "var order = 1; return or|", "order" )]
    [DataRow( "var order = 1; order switch { 1 => or|", "order" )]
    [DataRow( "var order = 1; switch ( order ) { case 1: or|", "order" )]
    [DataRow( "var order = 1; try { or|", "order" )]
    [DataRow( "var order = 1; true ? or|", "order" )]
    [DataRow( "var order = 1; !or|", "order" )]
    [DataRow( "var f = ( int order ) => or|", "order" )]
    [DataRow( "var f = ( int order ) => { var b = 1; or|", "order" )]
    [DataRow( "foreach ( var order in new List<string>() ) { or|", "order" )]
    [DataRow( "for ( var order = 0; or|", "order" )]
    [DataRow( "for ( var order = 0; order < 1; or|", "order" )]
    [DataRow( "for ( var order = 0; order < 1; order++ ) or|", "order" )]
    [DataRow( "using var order = new System.IO.MemoryStream(); or|", "order" )]
    [DataRow( "using ( var order = new System.IO.MemoryStream() ) { or|", "order" )]
    [DataRow( "try { 1; } catch ( Exception order ) { or|", "order" )]
    [DataRow( "object a = 1; if ( a is int order ) { or|", "order" )]
    [DataRow( "int.TryParse( \"1\", out var order ); or|", "order" )]
    [DataRow( "async { var order = 1; or|", "order" )]
    [DataRow( "enumerable { var order = 1; yield or|", "order" )]
    [DataRow( "var list = new List<int>(); list.Where( order => or|", "order" )]
    [DataRow( "var list = new List<int>(); list.Where( order => { or|", "order" )]
    [DataRow( "var list = new List<int>(); list.Aggregate( 0, ( order, b ) => or|", "order" )]
    public void Complete_ShouldOfferVariables( string marked, string name )
    {
        CollectionAssert.Contains( Script.Complete( marked ), name );
    }

    [TestMethod]
    [DataRow( "{ var order = 1; } |" )]
    [DataRow( "if ( true ) { var order = 1; } else { |" )]
    [DataRow( "for ( var order = 0; order < 1; order++ ) { 1; } |" )]
    [DataRow( "var f = ( int order ) => 1; |" )]
    [DataRow( "| var order = 1;" )]
    [DataRow( "x.|; var order = 1;" )]
    [DataRow( "var order = |" )]
    public void Complete_ShouldNotOfferVariablesOfOtherPlaces( string marked )
    {
        CollectionAssert.DoesNotContain( Script.Complete( marked ), "order" );
    }

    [TestMethod]
    public void Complete_ShouldUseTheNearestVariable()
    {
        var items = Complete( "var x = 1; { var x = \"a\"; |" ).Where( item => item.Name == "x" ).ToArray();

        Assert.HasCount( 1, items );
        Assert.AreEqual( "string x", items[0].Detail );
    }

    [TestMethod]
    public void Complete_ShouldShowTheTypeOfAVariable()
    {
        var item = Complete( "var ages = new Dictionary<string, int?[]>(); |" ).Single( item => item.Name == "ages" );

        Assert.AreEqual( "Dictionary<string, int?[]> ages", item.Detail );
        Assert.AreEqual( CompletionKind.Variable, item.Kind );
    }

    // Members

    [TestMethod]
    [DataRow( "var s = \"a\"; s.|", "Length" )]
    [DataRow( "var s = \"a\"; s.Len|", "Length" )]
    [DataRow( "var s = \"a\"; s?.|", "Length" )]
    [DataRow( "var s = \"a\"; s\n    .|", "Length" )]
    [DataRow( "var s = \"a\"; s. /* a */ |", "Length" )]
    [DataRow( "\"a\".|", "Length" )]
    [DataRow( "\"a\".ToUpper().Trim().|", "Length" )]
    [DataRow( "( 1 + 2 ).|", "CompareTo" )]
    [DataRow( "5.|", "CompareTo" )]
    [DataRow( "var a = new int[] { 1 }; a[0].|", "CompareTo" )]
    [DataRow( "var a = new int[] { 1 }; a.|", "Length" )]
    [DataRow( "new List<int>().|", "Add" )]
    [DataRow( "new List<int> { 1 }.|", "Add" )]
    [DataRow( "var s = \"a\"; var b = s.|", "Length" )]
    [DataRow( "var s = \"a\"; if ( s.|", "Length" )]
    [DataRow( "var s = \"a\"; while ( s.|", "Length" )]
    [DataRow( "var s = \"a\"; for ( var i = 0; i < s.|", "Length" )]
    [DataRow( "var s = \"a\"; foreach ( var c in s.|", "Length" )]
    [DataRow( "foreach ( var s in new List<string>() ) { s.|", "Length" )]
    [DataRow( "var s = \"a\"; Math.Max( 1, s.|", "Length" )]
    [DataRow( "var s = \"a\"; $\"{s.|", "Length" )]
    [DataRow( "var s = \"a\"; `{s.|", "Length" )]
    [DataRow( "var s = \"a\"; var f = ( int x ) => { return s.|", "Length" )]
    [DataRow( "var l = new List<string>(); l.Where( s => s.|", "Length" )]
    [DataRow( "var l = new List<string>(); l.Where( s => s.Len| ).ToList();", "Length" )]
    [DataRow( "var l = new List<string>(); l.Where( s => { var t = s; return t.|", "Length" )]
    [DataRow( "var l = new List<string>(); l.Where( s => s.Length > 1 ).Select( s => s.Trim() ).First().|", "Length" )]
    [DataRow( "var l = new List<string>(); l.Aggregate( \"\", ( a, b ) => a + b.|", "Length" )]
    [DataRow( "object o = 1; if ( o is string s ) s.|", "Length" )]
    [DataRow( "object o = 1; var b = o is string s ? s.|", "Length" )]
    [DataRow( "try { 1; } catch ( Exception ex ) { ex.|", "Message" )]
    [DataRow( "async { var s = await Task.FromResult( \"a\" ); s.|", "Length" )]
    [DataRow( "Func<string, int> f = s => s.|", "Length" )]
    public void Complete_ShouldOfferMembers( string marked, string name )
    {
        var items = Script.Complete( marked );

        CollectionAssert.Contains( items, name );
        CollectionAssert.DoesNotContain( items, "while", "Only members can follow a dot." );
    }

    [TestMethod]
    [DataRow( "var l = new List<int>(); l.|", "Where", "Aggregate" )]
    [DataRow( "\"a\".|", "Where", "Any" )]
    [DataRow( "new int[] { 1 }.|", "Select", "Sum" )]
    [DataRow( "IEnumerable<int> l = new List<int>(); l.|", "Select", "Sum" )]
    public void Complete_ShouldOfferExtensionMethods( string marked, string first, string second )
    {
        var items = Script.Complete( marked );

        CollectionAssert.Contains( items, first );
        CollectionAssert.Contains( items, second );
    }

    [TestMethod]
    [DataRow( "5.|", "Where" )]
    [DataRow( "\"a\".|", "ThenBy" )] // only for what is sorted
    [DataRow( "\"a\".|", "get_Length" )]
    [DataRow( "\"a\".|", "op_Equality" )]
    [DataRow( "\"a\".|", "Empty" )] // static
    [DataRow( "\"a\".|", "Item" )]
    [DataRow( "\"a\".|", ".ctor" )]
    [DataRow( "string.|", "Length" )]
    [DataRow( "Math.|", "Where" )]
    public void Complete_ShouldNotOfferWhatDoesNotFit( string marked, string name )
    {
        CollectionAssert.DoesNotContain( Script.Complete( marked ), name );
    }

    [TestMethod]
    [DataRow( "Math.|", "Max" )]
    [DataRow( "Math.|", "PI" )]
    [DataRow( "System.Math.|", "Max" )]
    [DataRow( "int.|", "Parse" )]
    [DataRow( "string.|", "Empty" )]
    [DataRow( "DayOfWeek.|", "Friday" )]
    [DataRow( "Console.|", "WriteLine" )]
    [DataRow( "using System.IO;\nPath.|", "Combine" )]
    public void Complete_ShouldOfferStaticMembers( string marked, string name )
    {
        CollectionAssert.Contains( Script.Complete( marked ), name );
    }

    [TestMethod]
    public void Complete_ShouldOfferMembersOfInheritedInterfaces()
    {
        var items = Script.Complete( "IList<int> l = new List<int>(); l.|" );

        CollectionAssert.IsSubsetOf( new[] { "IndexOf", "Add", "GetEnumerator", "ToString" }, items );
    }

    [TestMethod]
    public void Complete_ShouldDescribeAMethod()
    {
        var items = Complete( "var l = new List<int>(); l.|" );

        Assert.HasCount( 1, items.Where( item => item.Name == "IndexOf" ) );
        Assert.AreEqual( "int List<int>.IndexOf( int item ) (+2 overloads)", items.Single( item => item.Name == "IndexOf" ).Detail );
        Assert.AreEqual( "int List<int>.Count", items.First( item => item.Name == "Count" && item.Kind == CompletionKind.Property ).Detail );
        Assert.AreEqual( CompletionKind.Method, items.Single( item => item.Name == "Where" ).Kind );
    }

    // Types and namespaces

    [TestMethod]
    [DataRow( "new Li|", "List" )]
    [DataRow( "var x = 1 as Stri|", "String" )]
    [DataRow( "Dict|", "Dictionary" )]
    [DataRow( "new List<Dat|", "DateTime" )]
    [DataRow( "using System.IO;\nnew Memo|", "MemoryStream" )]
    [DataRow( "using Sys|", "System" )]
    [DataRow( "using System.|", "Linq" )]
    [DataRow( "using System.Coll|", "Collections" )]
    [DataRow( "System.|", "Math" )]
    [DataRow( "System.|", "Linq" )]
    [DataRow( "new System.Collections.Generic.|", "List" )]
    [DataRow( "in|", "int" )]
    public void Complete_ShouldOfferTypesAndNamespaces( string marked, string name )
    {
        CollectionAssert.Contains( Script.Complete( marked ), name );
    }

    [TestMethod]
    [DataRow( "new |", "while" )]
    [DataRow( "using System.|", "Math" )]
    [DataRow( "using |", "while" )]
    public void Complete_ShouldNotOfferTheWrongKind( string marked, string name )
    {
        CollectionAssert.DoesNotContain( Script.Complete( marked ), name );
    }

    // Keywords

    [TestMethod]
    [DataRow( "|", "foreach" )]
    [DataRow( "var x = 1; |", "return" )]
    [DataRow( "if ( true ) 1; el|", "else" )]
    [DataRow( "var x = 1; x |", "switch" )]
    [DataRow( "var x = 1; x |", "is" )]
    public void Complete_ShouldOfferKeywords( string marked, string name )
    {
        CollectionAssert.Contains( Script.Complete( marked ), name );
    }

    // Places where nothing fits

    [TestMethod]
    [DataRow( "var x = 1; // x|" )]
    [DataRow( "var x = 1; /* x|" )]
    [DataRow( "var x = 1; \"x|" )]
    [DataRow( "var x = 1; \"x.|" )]
    [DataRow( "var x = 1; @\"x|" )]
    [DataRow( "var x = 1; \"\"\"x|" )]
    [DataRow( "var x = 1; $\"x|" )]
    [DataRow( "var x = 1; $\"{x:N|" )]
    [DataRow( "var x = 1; `x|" )]
    [DataRow( "var x = 1; '|" )]
    [DataRow( "var x = 1; 1|" )]
    [DataRow( "var x = 1; 0x|" )]
    [DataRow( "var x|" )]
    [DataRow( "int x|" )]
    [DataRow( "List<int> x|" )]
    [DataRow( "int[] x|" )]
    [DataRow( "goto x|" )]
    [DataRow( "package Humanizer.|" )]
    [DataRow( "nope.|" )]
    public void Complete_ShouldOfferNothing( string marked )
    {
        Assert.AreEqual( "", string.Join( ", ", Script.Complete( marked ) ) );
    }

    // Mistakes in other places

    [TestMethod]
    [DataRow( "var y = nope; var s = \"a\"; s.|" )]
    [DataRow( "var s = \"a\"; var y = nope; var z = nope + 1; s.|" )]
    [DataRow( "var s = \"a\"; if ( nope ) { s.|" )]
    [DataRow( "var s = \"a\"; if ( nope ) { 1; } s.|" )]
    [DataRow( "var s = \"a\"; foreach ( var x in nope ) { s.|" )]
    [DataRow( "var s = \"a\"; { nope; s.|" )]
    [DataRow( "var s = \"a\"; nope( s.|" )]
    [DataRow( "var s = \"a\"; var x = nope + s.|" )]
    [DataRow( "var s = \"a\"; nope.Where( x => s.|" )]
    [DataRow( "var s = \"a\"; var x = 1; var x = 2; s.|" )]
    [DataRow( "var s = \"a\"; s.| var x = nope; }}}" )]
    [DataRow( "var s = \"a\"; s.|\nvar x = 1;" )]
    [DataRow( "var s = \"a\"; s.Whe re; s.|" )]
    [DataRow( "var s = \"a\"; s.\nvar t = 1; s.|" )]
    public void Complete_ShouldWork_WhenThereIsAMistakeElsewhere( string marked )
    {
        CollectionAssert.Contains( Script.Complete( marked ), "Length" );
    }

    [TestMethod]
    [DataRow( "var order = 1; nope( or|" )]
    [DataRow( "var y = nope; var order = 1; |" )]
    [DataRow( "var order = 1; foreach ( var x in nope ) { var b = 1; |" )]
    public void Complete_ShouldOfferVariables_WhenThereIsAMistakeElsewhere( string marked )
    {
        CollectionAssert.Contains( Script.Complete( marked ), "order" );
    }

    [TestMethod]
    public void Complete_ShouldHandleEveryPlace()
    {
        const string text = """
            using System.Linq;
            var list = new List<int> { 1, 2 };
            var f = ( int q ) => { return `a {q:N2}` + $"{q}"; };
            foreach ( var x in list.Where( y => y > 1 ) ) {
                if ( x is int n and > 1 ) { f( n ); } else { continue; }
            }
            switch ( list.Count ) { case 1: "a"; default: 'b'; }
            """;

        var document = new ScriptDocument();

        for ( var at = 0; at <= text.Length; at++ )
            Assert.IsNotNull( document.Complete( text, at ) );
    }

    // What the names after a dot are has to stay right for every sample: the member that a sample
    // uses there is one that is offered.

    [TestMethod]
    public void Complete_ShouldOfferTheMembersThatTheDocumentationUses()
    {
        var missing = new List<string>();
        var count = 0;

        foreach ( var (name, text) in DocSamples.All().Where( sample => sample.Name.StartsWith( "language/" ) && !sample.Name.Contains( "directive" ) && !sample.Name.Contains( "config" ) ) ) // the names of a setting are in a file of the host
        {
            var document = new ScriptDocument();
            var tokens = ScriptLexer.Read( text ).Tokens;

            for ( var i = 1; i < tokens.Count; i++ )
            {
                if ( tokens[i].Kind != TokenKind.Word || text[tokens[i - 1].Start..tokens[i - 1].End] != "." )
                    continue;

                count++;
                var word = text[tokens[i].Start..tokens[i].End];

                if ( document.Complete( text, tokens[i].Start ).Items.All( item => item.Name != word ) )
                    missing.Add( $"{name}: {word}" );
            }
        }

        Assert.IsGreaterThan( 70, count );
        Assert.AreEqual( "", string.Join( "\n", missing ) );
    }

    private static IReadOnlyList<CompletionItem> Complete( string marked )
    {
        var at = marked.IndexOf( '|' );
        return new ScriptDocument().Complete( marked.Remove( at, 1 ), at ).Items;
    }
}
