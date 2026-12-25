using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

/// <summary>
/// Joining text with "+" and "+=". The expected values are what C# gives.
/// </summary>
[TestClass]
public class StringConcatTests
{
    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create( Assembly.GetExecutingAssembly() ) ) );

    [TestMethod]
    [DataRow( "\"a\" + \"b\";", "ab" )]
    [DataRow( "\"a\" + \"b\" + \"c\";", "abc" )]
    [DataRow( "\"\" + \"\";", "" )]

    // The other side can be any value
    [DataRow( "\"a\" + 1;", "a1" )]
    [DataRow( "1 + \"a\";", "1a" )]
    [DataRow( "\"a\" + 'b';", "ab" )]
    [DataRow( "'b' + \"a\";", "ba" )]
    [DataRow( "\"a\" + true;", "aTrue" )]
    [DataRow( "\"a\" + 5l;", "a5" )]
    [DataRow( "\"a\" + 12.50M;", "a12.50" )]
    [DataRow( "\"a\" + DayOfWeek.Friday;", "aFriday" )]
    [DataRow( "\"a\" + (5 as object);", "a5" )]
    [DataRow( "\"a\" + (5 as? int);", "a5" )]

    // null adds nothing
    [DataRow( "\"a\" + null;", "a" )]
    [DataRow( "null + \"a\";", "a" )]
    [DataRow( "var s = null as string; s + \"a\";", "a" )]
    [DataRow( "var s = null as string; s + s;", "" )]
    [DataRow( "\"a\" + (\"b\" as? int);", "a" )]

    // It groups to the left, and binds as "+" does
    [DataRow( "1 + 2 + \"a\";", "3a" )]
    [DataRow( "\"a\" + 1 + 2;", "a12" )]
    [DataRow( "\"a\" + (1 + 2);", "a3" )]
    [DataRow( "\"a\" + 2 * 3;", "a6" )]
    [DataRow( "\"a\" + -1;", "a-1" )]
    [DataRow( "\"ab\" == \"a\" + \"b\";", true )]
    [DataRow( "(\"a\" + \"bc\").Length;", 3 )]
    [DataRow( "\"a\" + \"bc\".Length;", "a2" )]
    [DataRow( "null as string ?? \"a\" + \"b\";", "ab" )]

    // Assignment
    [DataRow( "var s = \"a\"; s += \"b\"; s;", "ab" )]
    [DataRow( "var s = \"a\"; s += \"b\";", "ab" )]
    [DataRow( "var s = \"a\"; s += 1; s;", "a1" )]
    [DataRow( "var s = \"a\"; s += null; s;", "a" )]
    [DataRow( "var s = null as string; s += \"a\"; s;", "a" )]
    [DataRow( "var s = \"a\"; s += 1 + 2; s;", "a3" )]
    [DataRow( "var s = \"\"; var i = 0; loop { if( i == 3 ) { break; } s += i; i++; } s;", "012" )]
    [DataRow( "var o = 5 as object; o += \"a\"; o;", "5a" )]
    [DataRow( "var n = 0; var a = new object[] { 5 as object, 6 as object }; a[n++] += \"b\"; n + (a[0] as string);", "15b" )]
    [DataRow( "var a = new string[] { \"a\", \"b\" }; a[1] += 2; a[0] + a[1];", "ab2" )]
    [DataRow( "var l = new List<string>(); l.Add( \"a\" ); l[0] += \"b\"; l[0];", "ab" )]
    [DataRow( "var h = new TextHolder(); h.Text += \"b\"; h.Text += 1; h.Text;", "ab1" )]
    [DataRow( "var n = 0; var a = new string[] { \"a\", \"b\" }; a[n++] += \"c\"; n + a[0];", "1ac" )] // the index runs once

    // In other constructs
    [DataRow( "var f = ( string s ) => s + \"!\"; f( \"a\" );", "a!" )]
    [DataRow( "var k = \"a\"; var f = () => k + 1; k += \"b\"; f();", "ab1" )]
    [DataRow( "if( true ) { \"a\" + 1; } else { \"b\"; }", "a1" )]

    // A type's own operator comes first
    [DataRow( "new Joiner() + \"a\";", "joiner:a" )]
    [DataRow( "\"a\" + new Joiner();", "aJoiner" )]
    public void Text_ShouldJoin( string script, object expected )
    {
        var tree = Xs.Parse( script );

        foreach ( var compiler in Enum.GetValues<CompilerType>() )
            Assert.AreEqual( expected, Run( tree, compiler ), compiler.ToString() );

        var text = tree.ToXS();
        Assert.AreEqual( expected, Run( Xs.Parse( text ), CompilerType.System ), $"As XS:\n{text}" );
    }

    [TestMethod]
    [DataRow( "\"a\" + 1;", " + 1" )]
    [DataRow( "1 + 2 + \"a\";", "1 + 2 + " )]
    [DataRow( "\"a\" + (1 + 2);", " + (1 + 2)" )]
    public void ToXS_ShouldLeaveOutTheCastThatPlusAdds( string script, string expected )
    {
        var text = Xs.Parse( script ).ToXS();

        Assert.Contains( expected, text );
        Assert.DoesNotContain( "object", text );
    }

    [TestMethod]
    [DataRow( "var n = 0; var a = new string[] { null as string, \"y\" }; a[n++] ??= \"q\"; a[0] + n;", "q1" )]
    [DataRow( "var n = 0; var a = new int[] { 2, 3 }; a[n++] **= 3; a[0] * 10 + n;", 81 )]
    [DataRow( "var x = null as string; x ??= \"q\"; x;", "q" )]
    [DataRow( "var x = 2; x **= 3; x;", 8 )]
    [DataRow( "var c = new Counted(); c.Next.Text ??= \"q\"; c.Reads;", 1 )]
    [DataRow( "var c = new Counted(); c.Next.Number **= 2; c.Reads;", 1 )]
    public void Assignment_ShouldFindItsTargetOnce( string script, object expected )
    {
        var tree = Xs.Parse( script );

        foreach ( var compiler in Enum.GetValues<CompilerType>() )
            Assert.AreEqual( expected, Run( tree, compiler ), compiler.ToString() );

        var text = tree.ToXS();
        Assert.AreEqual( expected, Run( Xs.Parse( text ), CompilerType.System ), $"As XS:\n{text}" );
    }

    // The expression tree += node changes a copy of a struct

    [TestMethod]
    [DataRow( "+=", 13 )]
    [DataRow( "-=", 7 )]
    [DataRow( "*=", 30 )]
    [DataRow( "/=", 3 )]
    [DataRow( "%=", 1 )]
    [DataRow( "**=", 1000 )]
    [DataRow( "^=", 9 )]
    [DataRow( "&=", 2 )]
    [DataRow( "|=", 11 )]
    [DataRow( "<<=", 80 )]
    [DataRow( ">>=", 1 )]
    public void CompoundAssignment_ShouldChangeAStructInPlace( string op, int expected )
    {
        string[] scripts =
        [
            $"var p = new Pair(); p.Value = 10; p.Value {op} 3; p.Value;",
            $"var p = new Pair(); p.Value = 10; p.Number {op} 3; p.Value;",
            $"var p = new Pair(); p.Value = 10; (p.Value {op} 3);",
            $"var a = new Pair[2]; a[1].Value = 10; a[1].Value {op} 3; a[1].Value;",
            $"var n = 0; var a = new Pair[2]; a[0].Value = 10; a[n++].Value {op} 3; a[0].Value + n - 1;",
            $"var h = new PairHolder(); h.Pair.Value = 10; h.Pair.Value {op} 3; h.Pair.Value;",
            $"var h = new PairHolder[1]; h[0] = new PairHolder(); h[0].Pair.Value = 10; h[0].Pair.Value {op} 3; h[0].Pair.Value;",
            $"var p = new Pair(); p.Value = 10; var f = () => {{ p.Value {op} 3; }}; f(); p.Value;"
        ];

        foreach ( var script in scripts )
        {
            var tree = Xs.Parse( script );
            var text = tree.ToXS();

            Assert.AreEqual( expected, Run( tree, CompilerType.Hyperbee ), script );
            Assert.AreEqual( expected, Run( tree, CompilerType.System ), script );
            Assert.AreEqual( expected, Run( Xs.Parse( text ), CompilerType.Hyperbee ), $"As XS:\n{text}" );
        }
    }

    [TestMethod]
    [DataRow( "var p = new Pair(); p.Text += \"a\"; p.Text += 1; p.Text;", "a1" )]
    [DataRow( "var a = new Pair[1]; a[0].Text += \"a\"; a[0].Text ??= \"b\"; a[0].Text;", "a" )]
    public void ConcatAssignment_ShouldChangeAStructInPlace( string script, string expected )
    {
        foreach ( var compiler in Enum.GetValues<CompilerType>() )
        {
            // .NET's interpreter can only change a struct that is a variable
            if ( compiler == CompilerType.Interpret && script.Contains( "[0]" ) )
                continue;

            Assert.AreEqual( expected, Run( Xs.Parse( script ), compiler ), compiler.ToString() );
        }
    }

    [TestMethod]
    [DataRow( "var p = new Pair(); p.Value;", 0 )]
    [DataRow( "new Guid().ToString();", "00000000-0000-0000-0000-000000000000" )]
    public void New_ShouldCreateAnEmptyStruct( string script, object expected )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS();

        foreach ( var compiler in Enum.GetValues<CompilerType>() )
            Assert.AreEqual( expected, Run( tree, compiler ), compiler.ToString() );

        Assert.AreEqual( expected, Run( Xs.Parse( text ), CompilerType.System ), $"As XS:\n{text}" );
    }

    [TestMethod]
    public void New_ShouldStillFail_WhenAStructHasNoMatchingConstructor()
    {
        Assert.Throws<Exception>( () => Xs.Parse( "new Pair( 1 );" ) );
    }

    [TestMethod]
    public void ToXS_ShouldKeepACast_WhenNeitherSideIsText()
    {
        var concat = typeof( string ).GetMethod( "Concat", [typeof( object ), typeof( object )] );
        var tree = Add( Convert( Constant( 1 ), typeof( object ) ), Convert( Constant( 2 ), typeof( object ) ), concat );

        Assert.AreNotEqual( "1 + 2;", tree.ToXS().Trim(), "That reads back as 3, not 12." );
    }

    [TestMethod]
    [DataRow( "var x = 1; x += \"a\";", "AddAssign" )] // an int can't hold text
    [DataRow( "\"a\" - \"b\";", "Subtract" )]
    [DataRow( "1D + 1M;", "Add" )]
    [DataRow( "\"a\" + Console.WriteLine();", "Add" )]
    public void Operator_ShouldBeRefused_WhenItHasNoMeaning( string script, string name )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        Assert.Contains( $"The binary operator {name} is not defined", error.Message );
        Assert.IsInstanceOfType<InvalidOperationException>( error.InnerException );
    }

    private static object Run( Expression tree, CompilerType compiler ) =>
        Lambda<Func<object>>( Convert( tree, typeof( object ) ) ).Compile( compiler )();
}

public class TextHolder
{
    public string Text { get; set; } = "a";
}

public class Counted
{
    public int Reads { get; private set; }
    public int Number { get; set; } = 3;
    public string Text { get; set; }
    public Counted Next { get { Reads++; return this; } }
}

public struct Pair
{
    public int Value;
    public string Text;
    public int Number { get => Value; set => Value = value; }
}

public class PairHolder
{
    public Pair Pair;
}

public class Joiner
{
    public static string operator +( Joiner left, string right ) => "joiner:" + right;
    public override string ToString() => "Joiner";
}
