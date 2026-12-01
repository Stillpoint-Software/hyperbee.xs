namespace Hyperbee.XS.Tests;

// A choice whose alternatives all skip white space lets Parlot skip it once,
// before it picks an alternative from the next char. XS's white space is
// WhitespaceOrNewLineOrComment, so that one skip takes line comments with it,
// where each alternative skipping for itself took only spaces and new lines.
//
// That makes the position a custom parser is invoked at depend on the hints it
// declares, and a comment is the only input that tells the two apart. The suite
// had one comment test, at the end of a line, so none of this was covered.
//
// Each script below puts a comment where a different choice has to pick an
// alternative after it: a statement, a variable, a literal, a block, a lambda.

[TestClass]
public class XsParserCommentTests
{
    public static XsParser Xs { get; } = new();

    [DataTestMethod]
    [DataRow( "// leading\nvar x = 5;\nx;", 5 )]
    [DataRow( "var x = 5;\n// before a variable\nx;", 5 )]
    [DataRow( "var x = // before a literal\n  7;\nx;", 7 )]
    [DataRow( "var x = 5; // trailing\nx;", 5 )]
    [DataRow( "// before a keyword statement\nvar x = if ( true ) 1; else 2;\nx;", 1 )]
    [DataRow( "var x = 5;\n// before a block\n{ x = 9; }\nx;", 9 )]
    [DataRow( "var f = // before a lambda\n  (int n) => n * 3;\nf(4);", 12 )]
    [DataRow( "var x = 1;\n// two\n// in a row\nx = 4;\nx;", 4 )]
    [DataRow( "var x = 1;\n//no space after the slashes\nx = 6;\nx;", 6 )]
    [DataRow( "var x = -// between a unary operator and its operand\n  3;\nx;", -3 )]
    [DataRow( "var x = 0;\n{\n// inside a block, before a statement\nx = 2;\n}\nx;", 2 )]
    [DataRow( "var x = 0;\n{\nx = 3;\n// inside a block, before the closing brace\n}\nx;", 3 )]
    [DataRow( "var x = 1;\nif ( true )\n// before a branch\nx = 5;\nx;", 5 )]
    [DataRow( "var x = 0;\nloop\n{\n// in a loop body\nx++;\nif ( x == 2 ) { break; }\n}\nx;", 2 )]
    [DataRow( "var x = 8;\n// before a member access\nx.ToString().Length;", 1 )]
    public void Compile_ShouldSucceed_WithCommentBefore( string script, int expected )
    {
        var expression = Xs.Parse( script );
        var function = System.Linq.Expressions.Expression.Lambda<Func<int>>( expression ).Compile();

        Assert.AreEqual( expected, function() );
    }

    // A comment is not a terminator: the statement after one still needs its
    // semicolon, and a comment inside a string is text, not a comment.
    [TestMethod]
    public void Compile_ShouldSucceed_WithCommentMarkerInsideString()
    {
        var expression = Xs.Parse( "var s = \"a // b\";\ns;" );
        var function = System.Linq.Expressions.Expression.Lambda<Func<string>>( expression ).Compile();

        Assert.AreEqual( "a // b", function() );
    }
}
