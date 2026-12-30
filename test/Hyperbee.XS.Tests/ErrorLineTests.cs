using Hyperbee.XS.Core;

namespace Hyperbee.XS.Tests;

[TestClass]
public class ErrorLineTests
{
    // ^ in the text is the place, and the rest is the line and the ^ under it

    [TestMethod]
    [DataRow( "1 ^+ 2;", "1 + 2;", "  ^" )]
    [DataRow( "^1;", "1;", "^" )]
    [DataRow( "1 +^", "1 +", "   ^" )]
    [DataRow( "1 +^\n2;", "1 +", "   ^" )]
    [DataRow( "1 +^\r\n2;", "1 +", "   ^" )]
    [DataRow( "1 +\r^\n2;", "1 +", "   ^" )]
    [DataRow( "1;\n2 +^\n3;", "2 +", "   ^" )]
    [DataRow( "1;\r\n2 +^\r\n3;", "2 +", "   ^" )]
    [DataRow( "1;\r\n^2;", "2;", "^" )]
    [DataRow( "1;\n2 +^", "2 +", "   ^" )]
    [DataRow( "", "", "^" )]
    [DataRow( "1 +\n^", "", "^" )]
    [DataRow( "1 +\r\n^", "", "^" )]
    [DataRow( "1;\n^\n2;", "", "^" )]
    [DataRow( "1;\r\n^\r\n2;", "", "^" )]
    [DataRow( "^\n1;", "", "^" )]
    [DataRow( "\t1 ^+ 2;", "\t1 + 2;", "\t  ^" )]
    [DataRow( "a\tb\t^c", "a\tb\tc", " \t \t^" )]
    [DataRow( "\t1 +^\r\n2;", "\t1 +", "\t   ^" )]
    public void Message_ShouldShowTheLine_AndThePlaceUnderIt( string marked, string line, string caret )
    {
        var offset = Math.Max( marked.IndexOf( '^' ), 0 );
        var script = marked.Replace( "^", "" );
        var error = new SyntaxException( "Wrong.", new Parlot.Cursor( script ), offset );

        Assert.AreEqual( $"Wrong.\n({error.Line} {error.Column})\n{line}\n{caret}", error.Message );
    }

    [TestMethod]
    [DataRow( 0, "", 0 )]
    [DataRow( 4, "", 0 )]
    [DataRow( -1, "", 0 )]
    [DataRow( 3, "abc", 3 )]
    public void GetLine_ShouldTakeAnyOffset( int offset, string line, int caret )
    {
        Assert.AreEqual( line, BufferHelper.GetLine( offset == 0 ? "" : "abc", offset, out var place ).ToString() );
        Assert.AreEqual( caret, place );
    }
}
