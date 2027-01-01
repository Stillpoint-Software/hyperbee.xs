using System.Diagnostics;
using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Tests;

[TestClass]
public class DiagnosticTests
{
    // The part of the script between « and » is what the problem has to mark

    [TestMethod]
    [DataRow( "var x = «nope»;", "The name 'nope' does not exist." )]
    [DataRow( "var x = 1;\nvar y = «nope» + x;\ny;", "The name 'nope' does not exist." )]
    [DataRow( "var x = 1;\r\nvar y = «nope»;", "The name 'nope' does not exist." )]
    [DataRow( "/* é 😀 */ var y = «nope»;", "The name 'nope' does not exist." )]
    [DataRow( "var x = 1; var «x» = 2;", "The name 'x' is already declared." )]
    [DataRow( "var s = «\"abc;»", "This text has no closing quote." )]
    [DataRow( "«int» x = \"a\";", "A variable of type 'int' can't be set to a value of type 'string'." )]
    [DataRow( "throw\r\n    // why\r\n    «1.5m»;", "Invalid throw argument: Expected an exception type, but found decimal." )]
    [DataRow( "«int»[] a = [1, \"b\"];", "An 'int[]' can't hold a 'string'." )]
    [DataRow( "int F( int a ) => a;\nF( 1, «2» );", "This function takes 'int', but was given 'int', 'int'." )]
    [DataRow( "int F( int a ) => a;\nF( «b»: 1 );", "'F' has no parameter 'b'." )]
    [DataRow( "int F() { return «\"a\"»; }\nF();", "The function 'F' gives an 'int', but this is a 'string'." )]
    [DataRow( "foreach ( var x in «1» ) { }", "Invalid use of 'foreach': int is not a collection." )]
    [DataRow( "1 is «\"a\"»;", "A value of type 'int' can't be compared with a 'string'." )]
    [DataRow( "\"a\" is { «Foo»: 1 };", "Member 'Foo' not found on type 'string'." )]
    [DataRow( "new List<«Foo»>();", "The type 'List<Foo>' does not exist." )]
    [DataRow( "var a = new int[2];\na[«\"x\"»];", "The index of an array has to be a whole number, but this is 'string'." )]
    [DataRow( "«1» ? 2 : 3;", "A condition needs a 'bool', but this is an 'int'." )]
    [DataRow( "1«+»+;", "The operand of ++ or -- must be a variable, a member or an indexer." )]
    [DataRow( "goto «done»;", "The label 'done' does not exist." )]
    [DataRow( "var x = 3;\nif ( x > 1 ) { x = 3; } «-»x;", "Ambiguous statement: the '-' can go on after the '}', or start a new statement. Put the whole statement in parentheses for the first, or a ';' after the '}' for the second." )]
    [DataRow( "var x = 3;\r\nwhile ( x > 5 ) { x--; }\r\n\r\n   «+» x;", "Ambiguous statement: the '+' can go on after the '}', or start a new statement. Put the whole statement in parentheses for the first, or a ';' after the '}' for the second." )]
    [DataRow( "var x = 3;\n{ x; } «-» ", "Ambiguous statement: the '-' can go on after the '}', or start a new statement. Put the whole statement in parentheses for the first, or a ';' after the '}' for the second." )]
    [DataRow( "var x = 3;\nforeach ( var y in [1] ) { x--; } // note\n«*» 2;", "Ambiguous statement: the '}' can end it, but '*' needs a value before it. Put the whole statement in parentheses to use the value." )]
    [DataRow( "var x = 3;\n{ x; } «is» int;", "Ambiguous statement: the '}' can end it, but 'is' needs a value before it. Put the whole statement in parentheses to use the value." )]
    [DataRow( "var x = 3;\n{ x; } «switch» { _ => 1 };", "Ambiguous statement: the '}' can end it, but 'switch' needs a value before it. Put the whole statement in parentheses to use the value." )]
    [DataRow( "var s = new[] { 1 }.AsSpan(); var f = () => «s»[0];", "'s' is a 'Span<int>', so a lambda, a function or an 'async' or 'enumerable' block can't use it. Copy its items to a variable first, as in 'ToArray()'." )]
    public void Analyze_ShouldMarkTheMistake( string marked, string message )
    {
        var (text, start, end) = Script.Read( marked );

        var problem = Script.Analyze( text ).Single();

        Assert.AreEqual( message, problem.Message );
        Assert.AreEqual( ProblemSeverity.Error, problem.Severity );
        Assert.AreEqual( start, problem.Start, "start" );
        Assert.AreEqual( end, problem.End, "end" );
    }

    [TestMethod]
    [DataRow( "" )]
    [DataRow( "   \n  " )]
    [DataRow( "// only a comment" )]
    [DataRow( "var x = 1;\nx + 1;" )]
    [DataRow( "using System.Linq;\nvar list = new List<int> { 1 };\nlist.Where( x => x > 1 ).Count();" )]
    [DataRow( "debug();" )]
    [DataRow( "config<bool>::a.b;" )]
    [DataRow( "async { await Task.Delay( 1 ); 1; };" )]
    public void Analyze_ShouldAcceptGoodCode( string text )
    {
        Assert.AreEqual( "", string.Join( "\n", Script.Analyze( text ).Select( problem => problem.Message ) ) );
    }

    // While someone types, a script is cut off anywhere. Every start of a script has to give a
    // problem that lies in the text, or none, and never fail.

    [TestMethod]
    public void Analyze_ShouldHandleEveryUnfinishedScript()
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

        for ( var size = 0; size <= text.Length; size++ )
        {
            foreach ( var problem in document.Analyze( text[..size] ) )
            {
                Assert.IsTrue( 0 <= problem.Start && problem.Start <= problem.End && problem.End <= size, $"{problem} in the first {size} characters" );
                Assert.IsTrue( problem.End > problem.Start || size == 0, $"{problem} marks nothing in the first {size} characters" );
                Assert.IsFalse( problem.Message.Contains( '\n' ), problem.Message );
                Assert.AreNotEqual( "", problem.Message );
            }
        }
    }

    [TestMethod]
    public void Analyze_ShouldMarkTheLastWord_WhenTheScriptStopsTooEarly()
    {
        var problem = Script.Analyze( "var x =   \n\n" ).Single();

        Assert.AreEqual( "=", "var x =   \n\n"[problem.Start..problem.End] );
    }

    // Such a script compiles itself, so its tree has one more node

    [TestMethod]
    [DataRow( "var n = 1;\nInterlocked.Increment( ref n );\n«n == 1»;\nn;", "n", "int n" )]
    [DataRow( "var n = 1;\ntry { n++; } catch ( Exception e ) when ( n > 1 ) { n = 0; }\n«n == 1»;\nn;", "n", "int n" )]
    public void Analyze_ShouldWork_WhenAScriptCompilesItself( string marked, string name, string hover )
    {
        var (text, start, _) = Script.Read( marked );
        var plain = Script.Analyze( "var n = 1;\nn == 1;\nn;" ).Single();
        var problem = Script.Analyze( text ).Single();

        Assert.AreEqual( ProblemSeverity.Warning, problem.Severity );
        Assert.AreEqual( plain.Message, problem.Message );

        Assert.AreEqual( hover, new ScriptDocument().Describe( text, start )?.Text );
        Assert.AreEqual( text.IndexOf( name + " =", StringComparison.Ordinal ), new ScriptDocument().FindDeclaration( text, start )?.Offset );
        Assert.IsNotEmpty( new ScriptDocument().FindStops( text )! );
    }

    [TestMethod]
    public void Analyze_ShouldGiveWarnings()
    {
        var (text, start, _) = Script.Read( "var x = 1;\r\n  «x» == 2;\r\nx;" );

        var problem = Script.Analyze( text ).Single();

        Assert.AreEqual( ProblemSeverity.Warning, problem.Severity );
        Assert.AreEqual( start, problem.Start );
    }

    [TestMethod]
    public void Analyze_ShouldStop_WhenCancelled()
    {
        Assert.ThrowsExactly<OperationCanceledException>( () => new ScriptDocument().Analyze( "1;", new CancellationToken( true ) ) );
    }

    [TestMethod]
    public void Analyze_ShouldNotRunTheScript()
    {
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid().ToString() );

        Assert.IsEmpty( Script.Analyze( $"System.IO.File.WriteAllText( @\"{path}\", \"a\" );" ) );
        Assert.IsFalse( File.Exists( path ) );
    }

    [TestMethod]
    [DynamicData( nameof( Samples ) )]
    public void Analyze_ShouldFindNoErrorInTheDocumentation( string name, string text )
    {
        var errors = Script.Analyze( text ).Where( problem => problem.Severity == ProblemSeverity.Error );

        Assert.AreEqual( "", string.Join( "\n", errors.Select( problem => problem.Message ) ), name );
    }

    public static IEnumerable<object[]> Samples() => DocSamples.All()
        .Where( sample => !sample.Name.StartsWith( "extensions.md" ) ) // it has an extension of its own
        .Where( sample => !sample.Name.StartsWith( "interactive.md" ) ) // cells that go on from the ones before
        .Where( sample => !sample.Name.Contains( "source-directive.md" ) ) // not in the standard set
        .Select( sample => new object[] { sample.Name, sample.Text.Replace( "IService", "IDisposable" ) } ); // the type is one of the host

    [TestMethod]
    public void Snippets_ShouldBeGoodCode()
    {
        var snippets = Snippets.All();

        Assert.IsGreaterThan( 10, snippets.Count );

        foreach ( var (name, text) in snippets.Where( snippet => snippet.Name != "package" ) )
        {
            var errors = Script.Analyze( text ).Where( problem => problem.Severity == ProblemSeverity.Error );
            Assert.AreEqual( "", string.Join( "\n", errors.Select( problem => problem.Message ) ), $"{name}: {text}" );
        }
    }
}
