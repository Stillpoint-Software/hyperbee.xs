using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

[TestClass]
public class IncrementTests
{
    // Test discovery reads this class before the config exists
    private static XsParser Xs => new( TestInitializer.XsConfig );

    // Each script sets a target to 5. The answer is the value of the step, then the target.

    private static readonly Dictionary<string, (string Setup, string Target)> Targets = new()
    {
        ["variable"] = ("var x = 5;", "x"),
        ["array"] = ("var a = new int[] { 1, 5 };", "a[1]"),
        ["array, two dimensions"] = ("var a = new int[2,2]; a[0,1] = 5;", "a[0,1]"),
        ["array in an array"] = ("var h = new StepHolder(); h.Rows[0][1] = 5;", "h.Rows[0][1]"),
        ["list"] = ("var l = new List<int>() { 5 };", "l[0]"),
        ["dictionary"] = ("var d = new Dictionary<string,int>(); d[\"a\"] = 5;", "d[\"a\"]"),
        ["field"] = ("var h = new StepHolder(); h.Field = 5;", "h.Field"),
        ["property"] = ("var h = new StepHolder(); h.Number = 5;", "h.Number"),
        ["nested member"] = ("var h = new StepHolder(); h.Self.Number = 5;", "h.Self.Number"),
        ["static field"] = ("StepHolder.Shared = 5;", "StepHolder.Shared"),
        ["member of a call"] = ("var h = new StepHolder(); h.Number = 5;", "h.Same().Number"),
        ["struct"] = ("var p = new Pair(); p.Value = 5;", "p.Value"),
        ["struct property"] = ("var p = new Pair(); p.Number = 5;", "p.Number"),
        ["struct in an array"] = ("var a = new Pair[1]; a[0].Value = 5;", "a[0].Value"),
        ["struct in a field"] = ("var h = new PairHolder(); h.Pair.Value = 5;", "h.Pair.Value")
    };

    public static IEnumerable<object[]> Steps =>
        from name in Targets.Keys
        from step in new[] { "x++", "x--", "++x", "--x" }
        select new object[] { name, step };

    [TestMethod]
    [DynamicData( nameof( Steps ) )]
    public void Step_ShouldChangeTheTarget( string name, string step )
    {
        var (setup, target) = Targets[name];
        var after = step.Contains( "++" ) ? 6 : 4;
        var expected = $"{(step.StartsWith( 'x' ) ? 5 : after)} {after}";

        Check( $"{setup} var r = {step.Replace( "x", target )}; r.ToString() + \" \" + {target};", expected, name.Contains( "struct in" ) );
        Check( $"{setup} {step.Replace( "x", target )}; \"\" + {target};", $"{after}", name.Contains( "struct in" ) );
    }

    [TestMethod]
    [DataRow( "var n = 0; var a = new int[] { 5, 7 }; a[n++]++; \"\" + n + a[0] + a[1];", "167" )]
    [DataRow( "var n = 0; var a = new int[] { 5, 7 }; ++a[n++]; \"\" + n + a[0] + a[1];", "167" )]
    [DataRow( "var n = 0; var a = new Pair[2]; a[n++].Value++; \"\" + n + a[0].Value + a[1].Value;", "110" )]
    [DataRow( "var h = new StepHolder(); h.Same().Number++; \"\" + h.Calls + h.Number;", "11" )]
    [DataRow( "var h = new StepHolder(); h.Rows[0][h.Number++]++; \"\" + h.Number + h.Rows[0][0];", "11" )]
    public void Step_ShouldFindItsTargetOnce( string script, string expected )
    {
        Check( script, expected, script.Contains( "Pair[" ) );
    }

    [TestMethod]
    [DataRow( "var x = 1; if ( true ) { 1; } ++x; \"\" + x;", "2" )] // a new statement, not a postfix of the last one
    [DataRow( "var x = 1; var a = new int[] { 5 }; if ( true ) { 1; } ++a[0]; \"\" + a[0];", "6" )]
    [DataRow( "var x = 1; var a = new int[] { 5 }; if ( true ) { 1; } --a[0]; \"\" + a[0];", "4" )]
    [DataRow( "var x = 1; x++.ToString();", "1" )]
    [DataRow( "var x = 1; ( x++ + 1 ) + \"\" + x;", "22" )]
    [DataRow( "var x = 1; var y = 2; ( x+++y ) + \"\" + x;", "32" )]
    [DataRow( "var x = 1; ( 5 - --x ) + \"\";", "5" )]
    [DataRow( "var x = 1; - --x + \"\" + x;", "00" )]
    [DataRow( "var x = 1; - -x + \"\";", "1" )]
    [DataRow( "var x = 1; -(-x) + \"\";", "1" )]
    [DataRow( "var x = 1; ~--x + \"\";", "-1" )]
    [DataRow( "var x = 1; -x++ + \"\" + x;", "-12" )]
    [DataRow( "var x = 1; ( x++ as long ).GetType().Name + x;", "Int642" )]
    [DataRow( "var a = new int[] { 0 }; var f = () => { a[0]++; }; f(); f(); \"\" + a[0];", "2" )]
    [DataRow( "var a = new long[] { 1L }; a[0]++; \"\" + a[0];", "2" )]
    [DataRow( "var a = new decimal[] { 1.5M }; a[0]++; \"\" + a[0];", "2.5" )]
    public void Step_ShouldWork_InALargerScript( string script, string expected )
    {
        Check( script, expected );
    }

    [TestMethod]
    [DataRow( "5++;" )]
    [DataRow( "++5;" )]
    [DataRow( "--5;" )]
    [DataRow( "var h = new StepHolder(); h.Same()++;" )]
    [DataRow( "var h = new StepHolder(); h.ReadOnly++;" )]
    [DataRow( "var h = new StepHolder(); ++h.ReadOnly;" )]
    [DataRow( "var x = 1; x++++;" )]
    [DataRow( "var a = new string[1]; a[0]++;" )]
    public void Step_ShouldBeRefused_WhenTheTargetCantTakeIt( string script )
    {
        Assert.Throws<Exception>( () => Xs.Parse( script ) );
    }

    private static void Check( string script, string expected, bool copiesInInterpreter = false )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS();

        foreach ( var compiler in Enum.GetValues<CompilerType>() )
        {
            // .NET's interpreter can only change a struct that is a variable
            if ( compiler != CompilerType.Interpret || !copiesInInterpreter )
                Assert.AreEqual( expected, Lambda<Func<string>>( tree ).Compile( compiler )(), $"{compiler}: {script}" );
        }

        Assert.AreEqual( expected, Lambda<Func<string>>( Xs.Parse( text ) ).Compile( CompilerType.System )(), $"As XS:\n{text}" );
    }
}

public class StepHolder
{
    public static int Shared;

    public int Field;
    public int[][] Rows = [[0, 0]];
    public int Calls { get; private set; }
    public int Number { get; set; }
    public int ReadOnly => 5;
    public StepHolder Self => this;

    public StepHolder Same()
    {
        Calls++;
        return this;
    }
}
