using Hyperbee.XS.LanguageServer.Analysis;
using Hyperbee.XS.LanguageServer.Completion;

namespace Hyperbee.XS.LanguageServer.Tests;

/// <summary>
/// Tuples, lists, functions, anonymous objects and the other syntax that came with them.
/// </summary>
[TestClass]
public class NewSyntaxTests
{
    private const string Rows = "var rows = new List<( int id, string name )> { ( 1, \"a\" ) }; ";
    private const string Order = "var order = new { Id = 7, Total = 12.5, Customer = new { City = \"a\" } }; ";
    private const string Functions = "var width = 1; int Area( int width, int height = 2 ) => width * height; string Title() => \"a\"; void Swap( ref int first, out int second ) { second = first; } ";

    // Tuples

    [TestMethod]
    [DataRow( "var t = ( name: \"Ada\", age: 36 ); t.|", "age" )]
    [DataRow( "var t = ( name: \"Ada\", age: 36 ); t.a|", "age" )]
    [DataRow( "var t = ( name: \"Ada\", age: 36 ); t.name.|", "Length" )]
    [DataRow( "var t = ( name: \"Ada\", age: 36 ); t.|", "Item2" )]
    [DataRow( "var word = \"a\"; var t = ( word, word.Length ); t.|", "Length" )]
    [DataRow( "var word = \"a\"; var t = ( word, word.Length ); t.|", "word" )]
    [DataRow( "( int x, int y ) p = ( 1, 2 ); p.|", "y" )]
    [DataRow( "( int x, int y )? p = null; p.Value.|", "y" )]
    [DataRow( "( int x, int y )? p = null; p?.|", "y" )]
    [DataRow( "( int x, int y )[] p = [( 1, 2 )]; p[0].|", "y" )]
    [DataRow( "var t = ( a: ( b: 1, c: \"x\" ), d: 2 ); t.a.|", "c" )]
    [DataRow( "var t = ( a: ( b: 1, c: \"x\" ), d: 2 ); t.a.c.|", "Length" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, 8, nine: 9 ); t.|", "nine" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, 8, nine: 9 ); t.|", "Item8" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, 8, nine: 9 ); t.|", "Item9" )]
    [DataRow( Rows + "rows.First().|", "name" )]
    [DataRow( Rows + "rows[0].|", "name" )]
    [DataRow( Rows + "rows[^1].|", "name" )]
    [DataRow( Rows + "rows.Where( r => r.|", "name" )]
    [DataRow( Rows + "rows.Where( r => r.id > 1 ).Select( r => r.name.|", "Length" )]
    [DataRow( Rows + "rows.GroupBy( r => r.name ).First().First().|", "id" )]
    [DataRow( Rows + "foreach ( var r in rows ) { r.|", "name" )]
    [DataRow( Rows + "foreach ( var ( id, name ) in rows ) { name.|", "Length" )]
    [DataRow( Rows + "foreach ( var ( id, name ) in rows ) na|", "name" )]
    [DataRow( "( int count, int sum ) Stats( List<int> n ) => ( n.Count, n.Sum() ); Stats( [1] ).|", "sum" )]
    [DataRow( "async { var t = await Task.FromResult( ( a: 1, b: 2 ) ); t.|", "b" )]
    [DataRow( "object o = 1; ( o as ( int id, string name ) ).|", "name" )]
    [DataRow( "var ( min, max ) = ( 1, 9 ); m|", "max" )]
    [DataRow( "var ( min, ( mid, max ) ) = ( 1, ( 5, \"a\" ) ); max.|", "Length" )]
    [DataRow( "( long c, _ ) = ( 5, 1 ); |", "c" )]
    [DataRow( "int a = 1, bee = 2; ( a, b|", "bee" )]
    [DataRow( "int a = 1, bee = 2; ( a, bee ) = ( bee, |", "a" )]
    [DataRow( "int a = 1, bee = 2; var t = ( x: |", "bee" )]
    [DataRow( "int a = 1, bee = 2; var t = ( x: a, y: b|", "bee" )]
    [DataRow( "var t = ( ok: true, value: \"a\" ); if ( t is ( true, var found ) ) found.|", "Length" )]
    [DataRow( "var t = ( ok: true, value: \"a\" ); if ( t is ( ok: true, value: var found ) ) found.|", "Length" )]
    [DataRow( "var t = ( ok: true, value: \"a\" ); t switch { ( true, var found ) => found.|", "Length" )]
    [DataRow( "var t = ( ok: true, value: \"a\" ); t switch { var ( ok, found ) => fo|", "found" )]
    [DataRow( "var s = \"a\"; ( s, 1 ).|", "Item1" )]
    [DataRow( "var word = \"a\"; string.Concat( config::first, w|", "word" )]
    [DataRow( "var t = ( config::first, port: config<int>::port ); t.|", "port" )]
    [DataRow( "var t = ( config::first, 1 ); t.Item1.|", "Length" )]
    [DataRow( "var word = \"a\"; if ( true ) return 1; wo|", "word" )]
    [DataRow( "var s = \"a\"; ( s: s, n: 1 ).|", "n" )]
    [DataRow( "var x = 1; if ( true ) { x = 2; } ( s: \"a\", n: 1 ).|", "n" )]
    [DataRow( "nint n = 5; n.|", "ToInt64" )]
    [DataRow( "ni|", "nint" )]
    [DataRow( "nu|", "nuint" )]
    [DataRow( "nint n = 5; var m = n * 2; m.|", "ToInt64" )]
    [DataRow( "nint n = 5; ( n % 2 == 1 ).|", "CompareTo" )]
    // Spans
    [DataRow( "var s = \"abc\".AsSpan(); s.|", "Length" )]
    [DataRow( "ReadOnlySpan<char> s = \"abc\"; s.|", "ToArray" )]
    [DataRow( "ReadOnlySpan<char> s = \"abc\"; s[0].|", "CompareTo" )]
    [DataRow( "var s = new[] { \"a\" }.AsSpan(); s[^1].|", "Length" )]
    [DataRow( "var s = new[] { \"a\" }.AsSpan(); s[1..].|", "Length" )]
    [DataRow( "foreach ( var word in new[] { \"a\" }.AsSpan() ) { word.|", "Substring" )]
    [DataRow( "foreach ( var word in new[] { \"a\" }.AsSpan() ) { wo|", "word" )]
    [DataRow( "var s = new[] { ( id: 1, name: \"a\" ) }.AsSpan(); s[0].|", "name" )]
    [DataRow( "var s = new[] { ( id: 1, name: \"a\" ) }.AsSpan(); foreach ( var r in s ) { r.|", "name" )]
    [DataRow( "var s = new[] { \"a\" }.AsSpan(); if ( s is [var first, ..] ) first.|", "Length" )]
    // Lists
    [DataRow( "var l = [1, 2]; l.|", "Add" )]
    [DataRow( "[1, 2].|", "Sum" )]
    [DataRow( "var l = [\"a\"]; l[0].|", "Length" )]
    [DataRow( "int[] l = [1, 2]; l.|", "Length" )]
    [DataRow( "var one = 1; var l = [1, o|", "one" )]
    [DataRow( "var one = 1; var l = [|", "one" )]
    [DataRow( "var some = [1]; var l = [0, ..so|", "some" )]
    [DataRow( "var some = [1]; var l = [0, .. |", "some" )]
    [DataRow( "var some = [1]; var l = [0, ..some.|", "Count" )]
    [DataRow( "var s = \"a\"; if ( true ) { 1; } [s.|", "Length" )]
    [DataRow( "foreach ( var n in [\"a\", \"b\"] ) { n.|", "Length" )]
    [DataRow( "var l = [\"a\"]; if ( l is [var first, ..] ) first.|", "Length" )]
    [DataRow( "var l = [\"a\"]; if ( l is [_, .. var rest] ) rest.|", "Count" )]
    [DataRow( "\"a/b\".Split( '/' ) switch { [\"users\", var id] => i|", "id" )]
    [DataRow( "Span<int> s = [1, 2]; s.|", "ToArray" )]
    [DataRow( "ReadOnlySpan<int> s = [1, 2]; s.|", "Length" )]
    // Functions
    [DataRow( Functions + "|", "Area" )]
    [DataRow( Functions + "Ar|", "Area" )]
    [DataRow( "A| ; int Area( int x ) => x;", "Area" )]
    [DataRow( "var y = 1; | int Area( int x ) { return x; }", "Area" )]
    [DataRow( "var y = 1; if ( true ) { A| } int Area( int x ) { return x; }", "Area" )]
    [DataRow( "int One() => 1; int Two() => O|", "One" )]
    [DataRow( "int One() => Tw|; int Two() => 2;", "Two" )]
    [DataRow( "int One() { return One|", "One" )]
    [DataRow( "int Twice( int value ) => val|", "value" )]
    [DataRow( "int Twice( int value ) { val|", "value" )]
    [DataRow( "int Twice( string value ) { value.|", "Length" )]
    [DataRow( "int Twice( string value ) => value.|", "Length" )]
    [DataRow( "int Twice( string value ) { var a = 1; return value.|", "Length" )]
    [DataRow( "int Twice( string value ) { var a = 1; return value.| }\nTwice( \"a\" );", "Length" )]
    [DataRow( "int Twice( string value ) => value.|;\nTwice( \"a\" );", "Length" )]
    [DataRow( "void Set( out string value ) { value = \"a\"; value.|", "Length" )]
    [DataRow( "void Set( ref string value ) => value.|", "Length" )]
    [DataRow( "void Set( in string value ) => value.|", "Length" )]
    [DataRow( "void Set( string value = \"a\" ) => value.|", "Length" )]
    [DataRow( "var l = [\"a\"]; bool Is( ( int id, string name ) r ) => r.|", "name" )]
    [DataRow( Functions + "Title().|", "Length" )]
    [DataRow( Functions + "Area( wid|", "width" )]
    [DataRow( Functions + "Swap( ref wid|", "width" )]
    [DataRow( Functions + "Swap( in wid|", "width" )]
    [DataRow( "var y = 1;\n|\nint Area( int x ) { return x; }", "Area" )]
    [DataRow( "var y = 1;\nA|\nint Area( int x ) { return x; }", "Area" )]
    [DataRow( "var y = 1;\nif ( y > 0 ) {\n    f( A|\n}\nint Area( int x ) => x;", "Area" )]
    [DataRow( "Math.Max( 1, A|\n( int a, int b ) Area( List<int> x ) => ( 1, 2 );", "Area" )]
    [DataRow( "Area().|\n( int a, int b ) Area() => ( 1, 2 );", "b" )]
    [DataRow( "[1].Select( x => { A|; return 1; } ); int Area( int x ) => x;", "Area" )]
    [DataRow( "{ A|; int Area( int x ) => x; } int Other() => 1;", "Area" )]
    [DataRow( "{ O|; int Area( int x ) => x; } int Other() => 1;", "Other" )]
    [DataRow( "A|; int Area( Nope x ) => x;\nvar order = 1;", "ArgumentException" )] // the function is wrong
    [DataRow( "switch ( 1 ) { case 1: int One( string s ) => s.|", "Length" )]
    [DataRow( "switch ( 1 ) { case 1: int One() => 1; O|", "One" )]
    [DataRow( "var f = ( ref string x ) => x.|", "Length" )]
    [DataRow( "var s = \"a\"; Task<int> Load( int id ) => async { await Task.Delay( 1 ); s.|", "Length" )]
    [DataRow( "var f = ( int x ) => { int One() => 1; O|", "One" )]
    // Anonymous objects
    [DataRow( Order + "order.|", "Total" )]
    [DataRow( Order + "order.Customer.|", "City" )]
    [DataRow( Order + "order.Customer.City.|", "Length" )]
    [DataRow( Order + "var next = order with { Id = 8 }; next.|", "Total" )]
    [DataRow( Order + "( order with { Id = 8 } ).|", "Total" )]
    [DataRow( Order + "var next = order with { Id = o|", "order" )]
    [DataRow( Order + "var next = order with { Id = order.|", "Total" )]
    [DataRow( "var one = \"a\"; var a = new { o|", "one" )]
    [DataRow( "var one = \"a\"; var a = new { one.|", "Length" )]
    [DataRow( "var one = \"a\"; var a = new { One = one.|", "Length" )]
    [DataRow( "var one = \"a\"; var a = new { one, one.|", "Length" )]
    [DataRow( "[1, 2].Select( x => new { x, IsOdd = x % 2 == 1 } ).Where( r => r.|", "IsOdd" )]
    [DataRow( "[1, 2].Select( x => new { x, IsOdd = x % 2 == 1 } ).GroupBy( n => n.IsOdd ).Select( g => new { g.Key, g.|", "Key" )]
    [DataRow( "new[] { new { A = \"a\" } }[0].A.|", "Length" )]
    // From the end, and parts
    [DataRow( "var a = [\"a\"]; a[^1].|", "Length" )]
    [DataRow( "var a = [\"a\"]; a[0..1].|", "Count" )]
    [DataRow( "var a = [\"a\"]; a[..].|", "Count" )]
    [DataRow( "var one = 1; var a = [1]; a[^o|", "one" )]
    [DataRow( "var one = 1; var a = [1]; a[o|", "one" )]
    [DataRow( "var one = 1; var a = [1]; a[0..o|", "one" )]
    [DataRow( "var one = 1; var a = [1]; a[..^o|", "one" )]
    [DataRow( "var s = \"a\"; var a = [1]; a[0..s.|", "Length" )]
    [DataRow( "var s = \"a\"; var a = [1]; a[..s.|", "Length" )]
    [DataRow( "var end = ^1; end.|", "IsFromEnd" )]
    [DataRow( "var part = 1..3; part.|", "Start" )]
    // Initializers
    [DataRow( "var one = \"a\"; var c = new System.Globalization.CultureInfo( \"en-US\" ) { NumberFormat = { CurrencySymbol = one.|", "Length" )]
    [DataRow( "var one = \"a\"; var c = new System.Globalization.CultureInfo( \"en-US\" ) { NumberFormat = { CurrencySymbol = o|", "one" )]
    [DataRow( "var one = \"a\"; var d = new Dictionary<string, List<string>> { [\"a\"] = [one.|", "Length" )]
    // checked, unchecked, lock, sizeof, default, >>>, + and !
    [DataRow( "var one = \"a\"; checked( one.|", "Length" )]
    [DataRow( "var one = \"a\"; checked { one.|", "Length" )]
    [DataRow( "var one = \"a\"; unchecked( o|", "one" )]
    [DataRow( "var one = \"a\"; unchecked { o|", "one" )]
    [DataRow( "checked( 1 + 2 ).|", "CompareTo" )]
    [DataRow( "var gate = new object(); lock ( g|", "gate" )]
    [DataRow( "var gate = new object(); lock ( gate ) { gate.|", "ToString" )]
    [DataRow( "var gate = new object(); lock ( gate ) g|", "gate" )]
    [DataRow( "sizeof( in|", "int" )]
    [DataRow( "sizeof( int ).|", "CompareTo" )]
    [DataRow( "var one = 1; var b = 8 >>> o|", "one" )]
    [DataRow( "var one = 1; one >>>= o|", "one" )]
    [DataRow( "var one = \"a\"; one!.|", "Length" )]
    [DataRow( "var one = \"a\"; one!.Trim()!.|", "Length" )]
    [DataRow( "var one = 1; var b = +o|", "one" )]
    [DataRow( "string one = default; one.|", "Length" )]
    // Statements that end at their brace
    [DataRow( "var one = \"a\"; if ( true ) { 1; } -one.|", "Length" )]
    [DataRow( "var one = \"a\"; if ( true ) { 1; } ( one.|", "Length" )]
    [DataRow( "var one = \"a\"; while ( false ) { } o|", "one" )]
    [DataRow( "var one = \"a\"; var x = if ( true ) { 1; } else { 2; } + one.|", "Length" )]
    [DataRow( "{ \"a\"; }.|", "Length" )]
    // Arguments with a name
    [DataRow( Functions + "Area( height: wid|", "width" )]
    [DataRow( Functions + "Title().Substring( length: 1, startIndex: wid|", "width" )]
    [DataRow( "var one = \"a\"; \"a\".Substring( length: one.|", "Length" )]
    // Types
    [DataRow( "using System.IO; var x = 1 as ( int, Memo|", "MemoryStream" )]
    [DataRow( "new List<( int id, Dat|", "DateTime" )]
    public void Complete_ShouldKnowTheNewSyntax( string marked, string name )
    {
        CollectionAssert.Contains( Script.Complete( marked ), name );
    }

    // Names for arguments and members

    [TestMethod]
    [DataRow( Functions + "Area( |", "height" )]
    [DataRow( Functions + "Area( he|", "height" )]
    [DataRow( Functions + "Area( 1, he|", "height" )]
    [DataRow( Functions + "Area( height: 1, |", "width" )]
    [DataRow( "Area( he| ); int Area( int width, int height ) => 1;", "height" )]
    [DataRow( "\"a\".Substring( |", "startIndex" )]
    [DataRow( "\"a\".Substring( len|", "length" )]
    [DataRow( "\"a\".Trim().Substring( 1, len|", "length" )]
    [DataRow( "Math.Max( v|", "val1" )]
    [DataRow( "new DateTime( y|", "year" )]
    [DataRow( "new System.DateTime( day: 1, mo|", "month" )]
    [DataRow( "new List<int>( cap|", "capacity" )]
    [DataRow( "[1].Select( sel|", "selector" )]
    [DataRow( "var x = Math.Round( 1.5, dig|", "digits" )]
    [DataRow( "Comparison<int> c = ( a, b ) => a - b; c( |", "x" )] // a delegate has the names of its type
    [DataRow( "Comparison<int> c = ( a, b ) => a - b; c( y: 1, |", "x" )]
    [DataRow( "Predicate<int> p = i => i > 0; p( o|", "obj" )]
    [DataRow( "var f = ( int first ) => first; f( |", "arg" )]
    [DataRow( "var f = ( int a, int b ) => a - b; f( 1, |", "arg2" )]
    [DataRow( "var o = new { Area = ( int a, int b ) => a * b }; o.Area( |", "arg2" )]
    public void Complete_ShouldOfferTheNamesOfParameters( string marked, string name )
    {
        var item = Complete( marked ).Single( item => item.Kind == CompletionKind.Parameter && item.Name == name );
        Assert.AreEqual( $"{name}: ", item.Text );
    }

    [TestMethod]
    [DataRow( "Comparison<int> c = ( a, b ) => a - b; c( y: 1, x: 2 );" )]
    [DataRow( "Predicate<int> p = i => i > 0; p( obj: 1 );" )]
    [DataRow( "var f = ( int a, int b ) => a - b; f( arg2: 1, arg1: 2 );" )]
    [DataRow( "var o = new { Area = ( int a, int b ) => a * b }; o.Area( arg2: 1, arg1: 2 );" )]
    public void NamesOfParameters_ShouldBeTheOnesThatXSTakes( string script )
    {
        Assert.IsEmpty( new ScriptDocument().Analyze( script ) );
    }

    [TestMethod]
    [DataRow( "Comparison<int> c = ( a, b ) => a - b; c( 1, |", "x" )]
    [DataRow( "var n = 5; n( |", "arg" )] // no function
    [DataRow( Functions + "Area( height: 1, |", "height" )] // it is there already
    [DataRow( Functions + "Area( 1, |", "width" )]
    [DataRow( Functions + "Area( 1 + |", "height" )]
    [DataRow( Functions + "Area( height: |", "width" )]
    [DataRow( Functions + "Area( ( |", "height" )]
    [DataRow( Functions + "Area( 1 ); |", "height" )]
    [DataRow( "[1].Select( |", "source" )] // what the method is called on
    [DataRow( "var f = ( int first ) => first; f( |", "first" )] // a delegate doesn't know it
    public void Complete_ShouldNotOfferTheNamesOfParameters( string marked, string name )
    {
        Assert.IsEmpty( Complete( marked ).Where( item => item.Kind == CompletionKind.Parameter && item.Name == name ) );
    }

    [TestMethod]
    [DataRow( Order + "order with { |", "Id" )]
    [DataRow( Order + "order with { T|", "Total" )]
    [DataRow( Order + "order with { Id = 1, |", "Total" )]
    [DataRow( Order + "var x = order with { |", "Customer" )]
    [DataRow( Order + "( order ) with { |", "Id" )]
    [DataRow( "new System.Globalization.CultureInfo( \"en-US\" ) { |", "NumberFormat" )]
    [DataRow( "new System.Globalization.CultureInfo( \"en-US\" ) { NumberFormat = { |", "CurrencySymbol" )]
    [DataRow( "new System.Globalization.CultureInfo( \"en-US\" ) { NumberFormat = { CurrencySymbol = \"a\", Cur|", "CurrencyDecimalDigits" )]
    [DataRow( "using System.Globalization;\nnew NumberFormatInfo { |", "CurrencySymbol" )]
    [DataRow( "new List<object> { new System.Globalization.NumberFormatInfo { CurrencySymbol = \"a\", |", "NaNSymbol" )]
    [DataRow( "\"a\" is { |", "Length" )]
    [DataRow( "\"a\" is { Le|", "Length" )]
    [DataRow( "object o = 1; o is string { |", "Length" )]
    [DataRow( "object o = 1; o switch { string { |", "Length" )]
    [DataRow( "\"a\" switch { { |", "Length" )]
    [DataRow( "\"a\" switch { { Length: 1 } => 1, { |", "Length" )]
    [DataRow( "switch ( \"a\" ) { case { |", "Length" )]
    [DataRow( "new System.Globalization.CultureInfo( \"en-US\" ) is { NumberFormat: { |", "CurrencySymbol" )]
    [DataRow( "new System.Globalization.CultureInfo( \"en-US\" ) is { Name: { Length: 1 }, |", "NumberFormat" )]
    [DataRow( "( id: 1, name: \"a\" ) is { |", "name" )]
    [DataRow( "( id: 1, name: \"a\" ) is ( |", "id" )]
    [DataRow( "( id: 1, name: \"a\" ) is ( id: 1, |", "name" )]
    public void Complete_ShouldOfferTheMembersToSetOrTest( string marked, string name )
    {
        CollectionAssert.Contains( Script.Complete( marked ), name );
    }

    [TestMethod]
    [DataRow( Order + "order with { Id = 1, |", "Id" )] // it is there already
    [DataRow( Order + "order with { Id = |", "Total" )]
    [DataRow( Order + "order with { Id = 1 }; |", "Total" )]
    [DataRow( "new System.Globalization.NumberFormatInfo { |", "IsReadOnly" )] // it can't be set, or filled
    [DataRow( "new System.Globalization.NumberFormatInfo { |", "ToString" )]
    [DataRow( "if ( \"a\".Length > 0 ) { |", "Length" )]
    [DataRow( "\"a\" switch { |", "Length" )]
    public void Complete_ShouldNotOfferOtherMembers( string marked, string name )
    {
        CollectionAssert.DoesNotContain( Script.Complete( marked ), name );
    }

    // How things are shown

    [TestMethod]
    [DataRow( "var t = ( name: \"Ada\", age: 36 ); |", "t", "( string name, int age ) t" )]
    [DataRow( "var t = ( \"Ada\", 36 ); |", "t", "( string, int ) t" )]
    [DataRow( "var t = ( \"Ada\", age: 36 ); |", "t", "( string, int age ) t" )]
    [DataRow( Rows + "|", "rows", "List<( int id, string name )> rows" )]
    [DataRow( "( int x, int y )?[] p = null; |", "p", "( int x, int y )?[] p" )]
    [DataRow( "var t = ( a: ( b: 1, c: 2 ), d: 3 ); |", "t", "( ( int b, int c ) a, int d ) t" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, 8, nine: 9 ); |", "t", "( int, int, int, int, int, int, int, int, int nine ) t" )]
    [DataRow( Rows + "var d = rows.ToDictionary( r => r.id ); |", "d", "Dictionary<int, ( int id, string name )> d" )]
    [DataRow( "var t = ( name: \"Ada\", age: 36 ); t.|", "age", "int age (Item2)" )]
    [DataRow( "var t = ( name: ( a: 1, b: 2 ), age: 36 ); t.|", "name", "( int a, int b ) name (Item1)" )]
    [DataRow( "var o = new { Id = 1, Name = \"a\" }; |", "o", "{ int Id, string Name } o" )]
    [DataRow( "var o = [new { Id = 1 }]; |", "o", "List<{ int Id }> o" )]
    [DataRow( "var o = new { Id = 1, Name = \"a\" }; o.|", "Name", "string Name" )]
    [DataRow( Functions + "|", "Area", "int Area( int width, int height = 2 )" )]
    [DataRow( Functions + "|", "Title", "string Title()" )]
    [DataRow( Functions + "|", "Swap", "void Swap( ref int first, out int second )" )]
    [DataRow( "void Set( in int a, string s = null, string t = \"x\" ) { } |", "Set", "void Set( in int a, string s = null, string t = \"x\" )" )]
    [DataRow( "( int count, int sum ) Stats( List<( int a, int b )> n ) => ( 1, 2 ); |", "Stats", "( int count, int sum ) Stats( List<( int a, int b )> n )" )]
    [DataRow( "var all = [1, 2]; |", "all", "List<int> all" )]
    [DataRow( "var part = 1..3; |", "part", "Range part" )]
    public void Complete_ShouldShowTypesAsAScriptWritesThem( string marked, string name, string detail )
    {
        Assert.AreEqual( detail, Complete( marked ).First( item => item.Name == name ).Detail );
    }

    [TestMethod]
    public void Complete_ShouldMarkAFunctionAsOne()
    {
        var items = Complete( Functions + "|" );

        Assert.AreEqual( CompletionKind.Function, items.Single( item => item.Name == "Area" ).Kind );
        Assert.AreEqual( CompletionKind.Variable, items.Single( item => item.Name == "width" ).Kind );
    }

    [TestMethod]
    [DataRow( "var t = ( name: \"Ada\", age: 36 ); t.|", "Rest" )]
    [DataRow( "var t = ( 1, 2, 3, 4, 5, 6, 7, 8 ); t.|", "Rest" )]
    [DataRow( "|; { int One() => 1; }", "One" )]
    [DataRow( "|; void Run() { int One() => 1; }", "One" )]
    [DataRow( "switch ( 1 ) { case 1: |; break; case 2: int One() => 1; break; }", "One" )]
    [DataRow( "{ int One() => 1; } |", "One" )]
    [DataRow( "switch ( 1 ) { case 1: int One() => 1; break; case 2: |", "One" )]
    [DataRow( "int Twice( int value ) => 1; |", "value" )]
    [DataRow( "var ( min, max ) = |", "max" )]
    public void Complete_ShouldNotOfferWhatIsNotThere( string marked, string name )
    {
        CollectionAssert.DoesNotContain( Script.Complete( marked ), name );
    }

    // Keywords

    [TestMethod]
    [DataRow( "|", "checked" )]
    [DataRow( "|", "unchecked" )]
    [DataRow( "|", "lock" )]
    [DataRow( "var x = |", "sizeof" )]
    [DataRow( "var x = |", "default" )]
    [DataRow( "int x = |", "default" )]
    [DataRow( "var o = new { A = 1 }; o |", "with" )]
    [DataRow( "f( |", "ref" )]
    [DataRow( "f( |", "out" )]
    [DataRow( "f( 1, |", "in" )]
    [DataRow( "int F( |", "ref" )]
    [DataRow( "int F( |", "out" )]
    [DataRow( "int F( |", "in" )]
    [DataRow( "[1] |", "is" )]
    [DataRow( "( 1, 2 ) |", "is" )]
    [DataRow( "( 1, 2 ) |", "switch" )]
    public void Complete_ShouldOfferTheNewKeywords( string marked, string name )
    {
        CollectionAssert.Contains( Script.Complete( marked ), name );
    }

    // Places for a new name

    [TestMethod]
    [DataRow( "var ( |" )]
    [DataRow( "var ( a, |" )]
    [DataRow( "var ( a, ( b|" )]
    [DataRow( "foreach ( var ( a, |" )]
    [DataRow( "( int |" )]
    [DataRow( "( int a, string |" )]
    [DataRow( "( List<int> |" )]
    [DataRow( "( int, int ) |" )]
    [DataRow( "( int x, int y ) p|" )]
    [DataRow( "( int x, int y )? p|" )]
    [DataRow( "( int x, int y )[] p|" )]
    [DataRow( "List<( int x, int y )> p|" )]
    [DataRow( "int Twice( int |" )]
    [DataRow( "int Twice( ref int |" )]
    [DataRow( "void |" )]
    [DataRow( "using ( var ( |" )]
    [DataRow( "1 is var ( |" )]
    public void Complete_ShouldOfferNothing_WhereANewNameGoes( string marked )
    {
        Assert.AreEqual( "", string.Join( ", ", Script.Complete( marked ).Take( 5 ) ) );
    }

    [TestMethod]
    [DataRow( "var one = 1; if ( true ) |" )]
    [DataRow( "var one = 1; while ( true ) |" )]
    [DataRow( "var one = 1; foreach ( var x in [1] ) |" )]
    [DataRow( "var one = 1; lock ( new object() ) |" )]
    [DataRow( "var one = 1; var x = ( int ) |" )]
    [DataRow( "var one = 1; var x = ( List<int> ) |" )]
    [DataRow( "var one = 1; { 1; } |" )]
    [DataRow( "var one = 1; f( ( |" )]
    [DataRow( "var one = 1; ( |" )]
    [DataRow( "var one = 1; var x = ( 1, |" )]
    public void Complete_ShouldOfferVariables_AfterABracket( string marked )
    {
        CollectionAssert.Contains( Script.Complete( marked ), "one" );
    }

    // A mistake in new syntax costs only its own statement

    [TestMethod]
    [DataRow( "var ( a, b ) = nope; var s = \"a\"; s.|" )]
    [DataRow( "var s = \"a\"; int F( int x ) => nope; s.|" )]
    [DataRow( "var s = \"a\"; int F( int x ) { nope; } s.|" )]
    [DataRow( "var s = \"a\"; int F( int x ) { nope; s.|" )]
    [DataRow( "var s = \"a\"; int F( int x ) { return x; F( nope ); } s.|" )]
    [DataRow( "var s = \"a\"; int F() => 1; int F() => 2; s.|" )]
    [DataRow( "var s = \"a\"; var a = new { A = nope }; s.|" )]
    [DataRow( "var s = \"a\"; var a = [1, nope]; s.|" )]
    [DataRow( "var s = \"a\"; lock ( nope ) { s.|" )]
    [DataRow( "var s = \"a\"; checked { nope; s.|" )]
    [DataRow( "var s = \"a\"; if ( true ) { 1; } * 2; s.|" )]
    [DataRow( "var s = \"a\"; ( s, nope ) = ( 1, 2 ); s.|" )]
    [DataRow( "var s = \"a\"; s.| int F() => nope;" )]
    [DataRow( "var s = \"a\"; s.| int F() { return 1; }" )]
    [DataRow( "int F() => 1; var s = \"a\"; F( s.|" )]
    [DataRow( "var s = \"a\"; var t = ( s.|, 1 );" )]
    [DataRow( "var s = \"a\"; F( s.| ); int F( int x ) => x;" )]
    public void Complete_ShouldWork_WhenThereIsAMistakeElsewhere( string marked )
    {
        CollectionAssert.Contains( Script.Complete( marked ), "Length" );
    }

    // Mistakes and warnings

    [TestMethod]
    [DataRow( "( int x, int y ) p = ( «y»: 1, x: 2 );\np;", true )]
    [DataRow( "var t = ( a: 1, «a»: 2 );", false )]
    [DataRow( "var t = ( a: 1, b: 2 ); t.«c»;", false )]
    [DataRow( "«var» ( a, b ) = 5;", false )]
    [DataRow( "«var» ( a, b, c ) = ( 1, 2 );", false )]
    [DataRow( "«var» x = [];", false )]
    [DataRow( "var l = [1]; var x = l is [.., «..»];", false )]
    [DataRow( "var early = «Next»();\nvar start = 41;\nint Next() => start + 1;", false )]
    [DataRow( "int One() => 1; int «One»() => 2;", false )]
    [DataRow( "int One( int x ) => 1; «One»();", false )]
    [DataRow( "int One( int x ) => 1; One( «y»: 1 );", false )]
    [DataRow( "var a = new { A = 1, «A» = 2 };", false )]
    [DataRow( "var a = new { A = 1 }; «a».A = 2;", false )]
    [DataRow( "var a = new { A = 1 }; a with { «B» = 2 };", false )]
    [DataRow( "var x = 1; if ( x > 0 ) { 1; } «*» 2;", false )]
    [DataRow( "lock ( «5» ) { 1; }", false )]
    [DataRow( "var l = [( 1, 2 )]; «l»[0].Item1 = 3;", false )]
    [DataRow( "«var» x = default;", false )]
    [DataRow( "«sizeof»( string );", false )]
    public void Analyze_ShouldMarkTheMistake( string marked, bool isWarning )
    {
        var (text, start, end) = Script.Read( marked );

        var problem = Script.Analyze( text ).First( problem => (problem.Severity == ProblemSeverity.Warning) == isWarning );

        Assert.AreEqual( text[start..end], text[problem.Start..problem.End], problem.Message );
        Assert.AreEqual( start, problem.Start, problem.Message );
    }

    [TestMethod]
    [DataRow( "int a = 1, b = 2;\n( a, b ) = ( b, a );\na;" )]
    [DataRow( "byte b = 1 + 2;\nb;" )]
    [DataRow( "var x = int.MaxValue;\nchecked { x = unchecked( x + 1 ); }\nx >>>= 2;\nx;" )]
    [DataRow( "var a = [1, 2, 3];\na[^1] + a[0..2].Count + a[..].Count;" )]
    [DataRow( "int Total( int price, int count = 1 ) => price * count;\nTotal( count: 2, price: 4 );" )]
    [DataRow( "var gate = new object();\nlock ( gate ) { 1; }" )]
    [DataRow( "ValueTask<int> Load( int id ) => async { await Task.Delay( 1 ); id * 10; };\nawait Load( 4 );" )]
    [DataRow( "string s = \"a\";\ns!.Length + sizeof( int );" )]
    [DataRow( "var o = new { Id = 1 };\nvar p = o with { Id = 2 };\np.Id;" )]
    [DataRow( "nameof( List<int> );" )]
    [DataRow( "string F( string a, string b ) => a + b;\nF( config::first, b: config::a.b );" )]
    [DataRow( "var t = ( config::first, a: config<int>::port );\nt.a;" )]
    [DataRow( "new[] { 1 }.Select( x => x > 0 ? config::first : \"\" ).First();" )]
    [DataRow( "var c = true;\nc ? null : (object) 3;" )]
    [DataRow( "var c = true;\nvar y = 1;\nif ( c ) return 5;\n-y;" )]
    [DataRow( "var f = ( int x ) =>\n{\n    if ( x > 1 ) return 1;\n    x++;\n    return x;\n};\nf( 1 );" )]
    public void Analyze_ShouldAcceptTheNewSyntax( string text )
    {
        Assert.AreEqual( "", string.Join( "\n", Script.Analyze( text ).Select( problem => problem.Message ) ) );
    }

    [TestMethod]
    public void Document_ShouldTakeEveryPlaceOfAScriptWithNewSyntax()
    {
        const string text = """
            ( int id, string name )? row = ( id: 7, name: "a" );
            var ( a, ( b, _ ) ) = ( 1, ( 2, 3 ) );
            int Total( int price, in int count, int discount = 0 ) => price * count - discount;
            var all = [1, .. new[] { 2 }, Total( count: 2, price: a )];
            var o = new { row.Value.id, Tax = all[^1] } with { Tax = 2 };
            var info = new System.Globalization.CultureInfo( "en-US" ) { NumberFormat = { CurrencySymbol = "x" } };
            var kind = all switch { [1, .. var rest] => rest.Count, { Count: > 2 } => 1, _ => all[0..^1].Count };
            row switch { ( id: > 5, name: var who ) => who!, _ => "" };
            lock ( o ) { checked { a = unchecked( a + 1 ) >>> sizeof( int ); } }
            """;

        var document = new ScriptDocument();

        Assert.IsEmpty( document.Analyze( text ).Where( problem => problem.Severity == ProblemSeverity.Error ) );

        for ( var at = 0; at <= text.Length; at++ )
        {
            Assert.IsNotNull( document.Complete( text, at ) );
            Assert.IsNotNull( document.Complete( text[..at], at ) );
            document.Analyze( text[..at] );
        }
    }

    private static IReadOnlyList<CompletionItem> Complete( string marked )
    {
        var at = marked.IndexOf( '|' );
        return new ScriptDocument().Complete( marked.Remove( at, 1 ), at ).Items;
    }
}
