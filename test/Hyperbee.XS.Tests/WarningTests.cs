using Hyperbee.XS.Core;

namespace Hyperbee.XS.Tests;

[TestClass]
public class WarningTests
{
    private const string Unused = "This statement does nothing, because its value isn't used.";
    private const string Unreachable = "This statement never runs, because the one before it always jumps away or throws.";
    private const string DefaultNeverRuns = "This default never runs, because the cases before it take every value.";

    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    private static List<XsWarning> Warnings( string script, XsDebugger debugger = null )
    {
        var warnings = new List<XsWarning>();
        Xs.Parse( script, null, new XsCompileOptions { Warnings = warnings, Debugger = debugger } );
        return warnings;
    }

    private static string Text( string script, XsDebugger debugger = null ) =>
        string.Join( " | ", Warnings( script, debugger ).Select( warning => $"{warning.Line}:{warning.Column} {warning.Message}" ) );

    [TestMethod]
    [DataRow( "return 1; 2;", "1:11" )]
    [DataRow( "return 1;\n  var x = 2;\n  x;", "2:3" )]
    [DataRow( "throw new Exception(); 2;", "1:24" )]
    [DataRow( "if ( true ) { return 1; } else { return 2; } 3;", "1:46" )]
    [DataRow( "loop { break; 1; } 5;", "1:15" )]
    [DataRow( "loop { continue; 1; }", "1:18" )]
    [DataRow( "goto end; 1; end: 2;", "1:11" )]
    [DataRow( "goto end; 1; 3; end: 2;", "1:11" )]
    [DataRow( "{ return 1; } 2;", "1:15" )]
    [DataRow( "loop { 1; } 2;", "1:13" )]
    [DataRow( "try { return 1; } catch { return 2; } 3;", "1:39" )]
    [DataRow( "try { } finally { throw new Exception(); } 3;", "1:44" )]
    [DataRow( "Func<int, int> f = x => { return x; 1; }; f( 1 );", "1:37" )]
    [DataRow( "var f = ( int x ) => { return x; 1; }; f( 1 );", "1:34" )]
    [DataRow( "switch ( 1 ) { case 1: return 1; 2; } 3;", "1:34" )]
    [DataRow( "switch ( 1 ) { case 1: return 1; default: throw new Exception(); } 3;", "1:68" )]
    [DataRow( "var x = 1; { goto a; x = 2; a: x = 3; } x = 4; x;", "1:22" )]
    [DataRow( "var x = 1; loop { x++; if ( x > 5 ) { continue; } } x = 3; x;", "1:53" )]
    [DataRow( "loop { loop { break; } } 2;", "1:26" )]
    [DataRow( "loop { Action a = () => { loop { break; } }; a(); } 2;", "1:53" )]
    public void Parse_ShouldWarn_ForCodeThatNeverRuns( string script, string place )
    {
        Assert.AreEqual( $"{place} {Unreachable}", Text( script ) );
    }

    [TestMethod]
    public void Parse_ShouldWarnAgain_AfterALabel()
    {
        Assert.AreEqual( $"1:20 {Unreachable} | 1:44 {Unused}", Text( "var x = 1; goto a; x = 5; x = 6; a: x = 2; x == 3; x;" ) );
        Assert.AreEqual( $"1:20 {Unreachable} | 1:47 {Unreachable}", Text( "var x = 1; goto a; x = 5; x = 6; a: return 2; x = 3; x;" ) );
        Assert.AreEqual( $"1:24 {Unreachable} | 1:33 {Unreachable}", Text( "var x = 1; { return 1; x = 2; } x = 3; x;" ) );
    }

    [TestMethod]
    [DataRow( "goto next; next: 1;" )]
    [DataRow( "var x = 0; again: x++; if ( x < 3 ) goto again; x;" )]
    [DataRow( "if ( true ) { return 1; } 2;" )]
    [DataRow( "loop { break; } 2;" )]
    [DataRow( "loop { if ( true ) { break; } } 2;" )]
    [DataRow( "try { return 1; } catch { } 2;" )]
    [DataRow( "return 1;" )]
    [DataRow( "var x = 1; try { x = 1; } finally { x = 2; } x = 3; x;" )]
    [DataRow( "var x = 1; try { return 1; } catch ( ArgumentException ) { return 1; } catch { x = 1; } x = 2; x;" )]
    [DataRow( "var x = 1; if ( x > 1 ) { return 1; } else { x = 2; } x;" )]
    [DataRow( "var x = 1; if ( x > 1 ) { x = 2; } else { return 1; } x;" )]
    [DataRow( "switch ( 1 ) { case 1: return 1; } 3;" )]
    [DataRow( "switch ( 1 ) { case 1: return 1; default: break; } 3;" )]
    [DataRow( "switch ( 1 ) { case 1: return 1; case 2: Console.WriteLine(); default: return 2; } 3;" )]
    [DataRow( "switch ( 1 ) { case 1: break; default: return 1; } 3;" )]
    [DataRow( "var x = 1; if ( x > 1 ) { goto a; } return 1; { a: x = 2; } x;" )]
    [DataRow( "switch ( 1 ) { case 1: return 1; break; } 2;" )]
    [DataRow( "Func<int> f = () => { return 1; }; f();" )]
    public void Parse_ShouldNotWarn_WhenTheNextStatementCanRun( string script )
    {
        Assert.AreEqual( "", Text( script ) );
    }

    [TestMethod]
    [DataRow( "var x = 1; x == 2; x;", "1:12" )]
    [DataRow( "var x = 1; x; x;", "1:12" )]
    [DataRow( "5; 6;", "1:1" )]
    [DataRow( "var x = 1; a: x = 2; x == 3; if ( x > 5 ) { goto a; } x;", "1:22" )]
    [DataRow( "var x = 1; x == 2; { var y = 1; y = 2; } x;", "1:12" )]
    [DataRow( "var x = 1; Func<int, int> f = z => z + 1; x == 2; x;", "1:43" )]
    [DataRow( "var x = 1; Func<int> g = () => 1; Func<int, int> f = z => { z == 2; z; }; x;", "1:61" )]
    [DataRow( "var x = 1; x + 1; x;", "1:12" )]
    [DataRow( "var x = 1; -x; x;", "1:12" )]
    [DataRow( "var s = \"a\"; s + \"b\"; s;", "1:14" )]
    [DataRow( "var s = \"a\"; s.Length; s;", "1:14" )]
    [DataRow( "var x = 1; x is 1; x;", "1:12" )]
    [DataRow( "var x = 2.0; x ** 2; x;", "1:14" )]
    [DataRow( "var x = 1; x > 0 ? 1 : 2; x;", "1:12" )]
    [DataRow( "var x = 1; ( x ); x;", "1:12" )]
    [DataRow( "typeof( int ); 1;", "1:1" )]
    [DataRow( "if ( true ) { 1; } else { 2; } 3;", "1:1" )]
    [DataRow( "var x = 1; { x = 2; x; } x; x;", "1:26" )]
    [DataRow( "var x = 1; if ( x == 1 ) x = 3; x; x;", "1:33" )]
    [DataRow( "switch ( 1 ) { case 1: 5; 6; break; } 1;", "1:24" )]
    [DataRow( "( int x ) => x; 1;", "1:1" )]
    [DataRow( "var x = 1; if ( x == 1 ) { x == 3; x = 2; } x;", "1:28" )]
    public void Parse_ShouldWarn_ForAStatementThatDoesNothing( string script, string place )
    {
        Assert.AreEqual( $"{place} {Unused}", Text( script ) );
    }

    [TestMethod]
    [DataRow( "var x = 1; x = 2; x;" )]
    [DataRow( "var x = 1; x += 2; x;" )]
    [DataRow( "var x = 1; x++; --x; x;" )]
    [DataRow( "var x = 1; ++x; x--; x -= 1; x *= 2; x;" )]
    [DataRow( "Math.Pow( 2.0, 3.0 ); string.Concat( \"a\", \"b\" ); 1;" )]
    [DataRow( "string.IsNullOrEmpty( \"a\" ); Math.Abs( 1 ); 1;" )]
    [DataRow( "var x = 1; x.ToString(); x;" )]
    [DataRow( "new List<int>(); 1;" )]
    [DataRow( "var x = 1; x > 0 && ( x = 2 ) > 0; x;" )]
    [DataRow( "var f = () => 1; f(); 1;" )]
    [DataRow( "var x = 1; x == 2;" )]
    [DataRow( "string s = null; s ?? throw new Exception(); 1;" )]
    [DataRow( "switch ( 1 ) { case 1: break; } 1;" )]
    [DataRow( "var a = new int[1]; a[0] = 1; a[0];" )]
    public void Parse_ShouldNotWarn_WhenAStatementDoesSomething( string script )
    {
        Assert.AreEqual( "", Text( script ) );
    }

    [TestMethod]
    [DataRow( "5 is string;", "1:3", "This check is always false, because no value of type 'System.Int32' matches it." )]
    [DataRow( "5 is int;", "1:3", "This check is always true, because every value of type 'System.Int32' matches it." )]
    [DataRow( "IDisposable x = null; x is string;", "1:25", "This check is always false, because no value of type 'System.IDisposable' matches it." )]
    [DataRow( "5 is IDisposable;", "1:3", "This check is always false, because no value of type 'System.Int32' matches it." )]
    [DataRow( "5 is IComparable;", "1:3", "This check is always true, because every value of type 'System.Int32' matches it." )]
    [DataRow( "\"a\" is Version;", "1:5", "This check is always false, because no value of type 'System.String' matches it." )]
    [DataRow( "var x = 5; x is > 3 and < 2;", "1:14", "This check is always false, because no value of type 'System.Int32' matches it." )]
    [DataRow( "var x = 5; x is > 3 or <= 3;", "1:14", "This check is always true, because every value of type 'System.Int32' matches it." )]
    [DataRow( "int? x = 5; x is string;", "1:15", "This check is always false, because no value of type 'System.Nullable`1[System.Int32]' matches it." )]
    [DataRow( "var x = 5; x == null;", "1:14", "This check is always false, because a value of type 'System.Int32' is never null." )]
    [DataRow( "var x = 5; x != null;", "1:14", "This check is always true, because a value of type 'System.Int32' is never null." )]
    [DataRow( "var x = 5; null == x;", "1:17", "This check is always false, because a value of type 'System.Int32' is never null." )]
    public void Parse_ShouldWarn_ForACheckThatIsAlwaysTheSame( string script, string place, string message )
    {
        Assert.AreEqual( $"{place} {message}", Text( script ) );
    }

    [TestMethod]
    [DataRow( "\"a\" is string;" )] // false for null
    [DataRow( "int? x = 5; x is int;" )]
    [DataRow( "int? x = 5; x == null;" )]
    [DataRow( "object x = 5; x is string;" )]
    [DataRow( "IDisposable x = null; x is List<int>;" )]
    [DataRow( "var x = 5; x is > 3 and < 10;" )]
    [DataRow( "var x = 5; x is var y; y;" )]
    [DataRow( "string s = null; s == null;" )]
    public void Parse_ShouldNotWarn_WhenACheckCanGoBothWays( string script )
    {
        Assert.AreEqual( "", Text( script ) );
    }

    [TestMethod]
    [DataRow( "var b = true; switch ( b ) { case true: 1; case false: 2; default: 3; }", "1:59" )]
    [DataRow( "var x = 1; switch ( x ) { case > 0: 1; case <= 0: 2; default: 3; }", "1:54" )]
    [DataRow( "bool? b = true; switch ( b ) { case true: 1; case false: 2; case null: 3; default: 4; }", "1:75" )]
    [DataRow( "byte x = 1; switch ( x ) { case >= 0: 1; default: 3; }", "1:42" )]
    public void Parse_ShouldWarn_ForADefaultThatNeverRuns( string script, string place )
    {
        Assert.AreEqual( $"{place} {DefaultNeverRuns}", Text( script ) );
    }

    [TestMethod]
    [DataRow( "bool? b = true; switch ( b ) { case true: 1; case false: 2; default: 3; }" )]
    [DataRow( "var x = 1; switch ( x ) { case > 0: 1; case < 0: 2; default: 3; }" )]
    [DataRow( "var x = 1; switch ( x ) { case > 0 when x > 5: 1; case <= 0: 2; default: 3; }" )]
    [DataRow( "var x = DayOfWeek.Monday; switch ( x ) { case DayOfWeek.Monday: 1; default: 3; }" )]
    public void Parse_ShouldNotWarn_WhenADefaultCanRun( string script )
    {
        Assert.AreEqual( "", Text( script ) );
    }

    [TestMethod]
    [DataRow( "var x = 5; x / 0;", "1:14" )]
    [DataRow( "var x = 5; x % 0;", "1:14" )]
    [DataRow( "var x = 5; x / 0M;", "1:14" )]
    [DataRow( "var x = 5M; x / 0;", "1:15" )]
    [DataRow( "var x = 5; x / '\\0';", "1:14" )]
    [DataRow( "var x = 5; x / ( int? ) 0;", "1:14" )]
    [DataRow( "var x = 5; x / ( 2 - 2 );", "1:14" )]
    [DataRow( "const int z = 0; var x = 5; x / z;", "1:31" )]
    [DataRow( "var x = 5; x /= 0;", "1:12" )]
    [DataRow( "byte x = 5; x %= 0;", "1:13" )]
    public void Parse_ShouldWarn_ForDividingAVariableByZero( string script, string place )
    {
        Assert.AreEqual( $"{place} This always divides by zero.", Text( script ) );
    }

    [TestMethod]
    [DataRow( "var x = 5.0; x / 0;" )]
    [DataRow( "var x = 5f; x % 0;" )]
    [DataRow( "var x = 5; x / 0.0;" )]
    [DataRow( "var x = 5; x / 2;" )]
    [DataRow( "var x = 5; x / 0.5M;" )]
    [DataRow( "int? x = null; x / 0;" )]
    [DataRow( "var x = 5; x / ( int? ) null;" )]
    [DataRow( "var x = 5; var zero = 0; x / zero;" )]
    [DataRow( "var x = 5; x - 0;" )]
    [DataRow( "TimeSpan.Zero / 2;" )]
    public void Parse_ShouldNotWarn_ForAnotherDivision( string script )
    {
        Assert.AreEqual( "", Text( script ) );
    }

    [TestMethod]
    public void Parse_ShouldNameTheDefaultOfItsOwnSwitch()
    {
        const string Script = "var b = true;\nswitch ( b )\n{\n    case true: 1;\n    case false: 2;\n    default: switch ( 5 ) { case 5: 1; default: 2; }\n}";

        Assert.AreEqual( $"6:5 {DefaultNeverRuns}", Text( Script ) );
    }

    [TestMethod]
    public void Parse_ShouldWarnOnce_ForALambdaThatIsParsedMoreThanOnce()
    {
        const string Script = "var list = new List<int>();\nlist.Select( x => { x; x + 1; } ).ToList();";

        Assert.AreEqual( $"2:21 {Unused}", Text( Script ) );
    }

    [TestMethod]
    [DataRow( "var x = 1; var f = ( int y ) => { x; y; }; x = f( 2 ); x;", "1:35" )]
    [DataRow( "Func<int> f = () => { 1; 2; }; f();", "1:23" )]
    [DataRow( "var list = new List<int>(); list.Select( x => list.Select( y => { x; y; } ) );", "1:67" )]
    public void Parse_ShouldWarn_InALambda( string script, string place )
    {
        Assert.AreEqual( $"{place} {Unused}", Text( script ) );
    }

    [TestMethod]
    public void Parse_ShouldOrderWarnings_ByPlace()
    {
        Assert.AreEqual( "1:1,2:1,3:3", string.Join( ",", Warnings( "1;\n2;\n5 is string;" ).Select( warning => $"{warning.Line}:{warning.Column}" ) ) );
    }

    [TestMethod]
    [DataRow( "return 1; 2;" )]
    [DataRow( "var x = 1; x == 2; x;" )]
    [DataRow( "loop { break; 1; } 5;" )]
    [DataRow( "goto next; next: 1;" )]
    [DataRow( "list.Select( x => { x; x + 1; } );" )]
    public void Parse_ShouldGiveTheSameWarnings_WithADebugger( string script )
    {
        script = "var list = new List<int>(); " + script;

        Assert.AreEqual( Text( script ), Text( script, new XsDebugger { Handler = _ => { }, BreakMode = BreakMode.Statements } ) );
    }

    [TestMethod]
    public void Compile_ShouldGiveWarnings_AndRunTheScript()
    {
        var warnings = new List<XsWarning>();
        var run = Xs.Compile<Func<int>>( "var x = 1;\n  x == 2;\nx;", [], new XsCompileOptions { Warnings = warnings, Interruptible = false } );

        Assert.AreEqual( 1, run() );
        Assert.AreEqual( new XsWarning( Unused, 2, 3, "  x == 2;" ), warnings.Single() );
        Assert.AreEqual( $"(2 3) {Unused}", warnings.Single().ToString() );
    }

    [TestMethod]
    public void Parse_ShouldRefuseInterruptible()
    {
        Assert.ThrowsExactly<ArgumentException>( () => Xs.Parse( "1;", null, new XsCompileOptions { Interruptible = true } ) );
    }

    [TestMethod]
    public void Parse_ShouldTakeNoOptions()
    {
        Assert.IsNotNull( Xs.Parse( "1; 2;", null, (XsCompileOptions) null ) );
    }
}
