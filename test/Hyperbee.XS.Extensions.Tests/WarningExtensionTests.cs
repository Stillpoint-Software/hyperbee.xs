using Hyperbee.XS;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class WarningExtensionTests
{
    private const string Unused = "This statement does nothing, because its value isn't used.";
    private const string Unreachable = "This statement never runs, because the one before it always jumps away or throws.";

    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    private static string Text( string script, XsDebugger debugger = null )
    {
        var warnings = new List<XsWarning>();
        Xs.Parse( script, null, new XsCompileOptions { Warnings = warnings, Debugger = debugger } );
        return string.Join( " | ", warnings.Select( warning => $"{warning.Line}:{warning.Column} {warning.Message}" ) );
    }

    [TestMethod]
    [DataRow( "await async { return 1; 2; };", "1:25" )]
    [DataRow( "while ( true ) { break; 1; } 2;", "1:25" )]
    [DataRow( "for ( var i = 0; i < 3; i++ ) { continue; 1; } 2;", "1:43" )]
    [DataRow( "foreach ( var x in new int[1] ) { return 1; 2; } 3;", "1:45" )]
    [DataRow( "enumerable { yield 1; break; 2; };", "1:30" )]
    [DataRow( "async { Func<int, int> f = x => { return x; 1; }; f( await Task.FromResult( 1 ) ); };", "1:45" )]
    [DataRow( "using var s = new MemoryStream(); return 1; 2;", "1:45" )]
    [DataRow( "while ( true ) { } 2;", "1:20" )]
    [DataRow( "while ( true ) { while ( true ) { break; } } 2;", "1:46" )]
    [DataRow( "for ( ;; ) { } 2;", "1:16" )]
    [DataRow( "for ( var i = 0; true; i++ ) { if ( i > 5 ) { return 1; } } 2;", "1:61" )]
    [DataRow( "using ( var s = new MemoryStream() ) { return 1; } 2;", "1:52" )]
    [DataRow( "{ using var s = new MemoryStream(); return 1; } 2;", "1:49" )]
    [DataRow( "{ using var s = new MemoryStream(); using var t = new MemoryStream(); s.Position = 1; return 1; } 2;", "1:99" )]
    [DataRow( "var f = () => { { using var s = new MemoryStream(); return 1; } 2; }; f();", "1:65" )]
    [DataRow( "int F() { { using var s = new MemoryStream(); using var t = new MemoryStream(); return 1; } 2; } F();", "1:93" )]
    public void Parse_ShouldWarn_ForCodeThatNeverRuns( string script, string place )
    {
        Assert.AreEqual( $"{place} {Unreachable}", Text( script ) );
        Assert.AreEqual( $"{place} {Unreachable}", Text( script, new XsDebugger { Handler = _ => { }, BreakMode = BreakMode.Statements } ) );
    }

    [TestMethod]
    [DataRow( "while ( true ) { break; } 2;" )]
    [DataRow( "while ( true ) { if ( DateTime.Now.Year > 1 ) { break; } } 2;" )]
    [DataRow( "for ( ;; ) { break; } 2;" )]
    [DataRow( "for ( var i = 0; i < 3; i++ ) { } 2;" )]
    [DataRow( "while ( false ) { return 1; } 2;" )]
    [DataRow( "foreach ( var x in new int[1] ) { return 1; } 2;" )]
    [DataRow( "using ( var s = new MemoryStream() ) { s.Position = 1; } 2;" )]
    [DataRow( "{ using var s = new MemoryStream(); s.Position = 1; } 2;" )]
    [DataRow( "{ using var s = new MemoryStream(); } 2;" )]
    [DataRow( "while ( true ) { goto end; } end: 2;" )]
    public void Parse_ShouldNotWarn_WhenTheNextStatementCanRun( string script )
    {
        Assert.AreEqual( "", Text( script ) );
        Assert.AreEqual( "", Text( script, new XsDebugger { Handler = _ => { }, BreakMode = BreakMode.Statements } ) );
    }

    // The stops of the debugger neither add a warning nor take one away

    [TestMethod]
    [DataRow( "{ 1; } 2;", "1:1" )]
    [DataRow( "{ { 1; } } 2;", "1:1" )]
    [DataRow( "if ( true ) 1; 2;", "1:1" )]
    [DataRow( "if ( true ) { 1; } else { 3; } 2;", "1:1" )]
    [DataRow( "var f = ( int a ) => { if ( a > 5 ) { a; } 2; }; f( 9 );", "1:24" )]
    [DataRow( "switch ( 2 ) { case 1: case 2: 5; break; default: 6; break; } 7;", null )]
    [DataRow( "switch ( 2 ) { case 2: 5; 6; break; } 7;", "1:24" )]
    [DataRow( "if ( true ) { \"a\".Trim(); } 2;", null )]
    public void Parse_ShouldWarnTheSame_WithADebugger( string script, string place )
    {
        var expected = place == null ? "" : $"{place} {Unused}";

        Assert.AreEqual( expected, Text( script ) );
        Assert.AreEqual( expected, Text( script, new XsDebugger { Handler = _ => { }, BreakMode = BreakMode.Statements } ) );
    }

    [TestMethod]
    [DataRow( "await async { 1; 2; };", "1:15" )]
    [DataRow( "while ( false ) { 1; 2; } 2;", "1:19" )]
    [DataRow( "foreach ( var x in new int[1] ) { x; x == 1; } 3;", "1:35" )]
    [DataRow( "using ( var s = new MemoryStream() ) { s; s; } 3;", "1:40" )]
    [DataRow( "using var s = new MemoryStream(); s; 1;", "1:35" )]
    [DataRow( "enumerable { 1; yield 1; };", "1:14" )]
    [DataRow( "enumerable { yield 1; 2; };", "1:23" )]
    [DataRow( "async { await Task.Delay( 1 ); var list = new List<int>(); list.Select( x => { x; 1; } ).ToList(); };", "1:80" )]
    public void Parse_ShouldWarn_ForAStatementThatDoesNothing( string script, string place )
    {
        Assert.AreEqual( $"{place} {Unused}", Text( script ) );
        Assert.AreEqual( $"{place} {Unused}", Text( script, new XsDebugger { Handler = _ => { }, BreakMode = BreakMode.Statements } ) );
    }

    [TestMethod]
    [DataRow( "true ? `s` : 1; 2;", 1 )]
    [DataRow( "await async { true ? `s` : 1; 2; };", 15 )]
    [DataRow( "await async { true ? `s` : 1; };", 15 )]
    [DataRow( "await async { x => x; 2; };", 15 )]
    [DataRow( "enumerable { 1 switch { 1 => `s`, _ => 1 }; yield 1; };", 14 )]
    public void Parse_ShouldShowThePlace_OfAValueWithoutAType( string script, int column )
    {
        foreach ( var debugger in new[] { null, new XsDebugger { Handler = _ => { } } } )
        {
            var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script, debugger ) );

            Assert.AreEqual( 1, error.Line );
            Assert.AreEqual( column, error.Column );
        }
    }

    [TestMethod]
    [DataRow( "loop { while ( true ) { break; } break; } 2;" )]
    [DataRow( "loop { foreach ( var x in new int[1] ) { x.ToString(); } break; } 2;" )]
    [DataRow( "await Task.Delay( 1 ); 2;" )]
    [DataRow( "async { await Task.FromResult( 1 ); 2; };" )]
    [DataRow( "enumerable { yield 1; yield 2; };" )]
    [DataRow( "for ( var i = 0; i < 3; i++ ) { if ( i == 1 ) { continue; } i.ToString(); } 2;" )]
    [DataRow( "`a{1}`; " )]
    public void Parse_ShouldNotWarn_ForOtherCode( string script )
    {
        Assert.AreEqual( "", Text( script ) );
        Assert.AreEqual( "", Text( script, new XsDebugger { Handler = _ => { }, BreakMode = BreakMode.Statements } ) );
    }
}
