using System.Linq;
using Parlot.Analysis;
using Parlot.Fluent;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS.Tests;

// Parlot's GrammarAnalyzer walks a composed grammar and reports findings in two
// categories. Correctness findings say some input cannot parse, or parses as the
// wrong thing: left recursion, alternatives after one that never fails, and an
// alternative shadowed by an earlier one. That last rule is what six broken
// binary operators were, so this guard fails the build on any new one.
//
// Performance findings are advisory and are not asserted on. XS has eight of
// them, all about missing lookup tables, and that is a separate question.

[TestClass]
public class XsParserGrammarTests
{
    [TestMethod]
    public void Analyze_ShouldReportNoCorrectnessFindings()
    {
        var findings = GrammarAnalyzer.Analyze( new XsParser().Grammar )
            .Where( finding => finding.Rule.Category == GrammarRuleCategory.Correctness )
            .ToArray();

        Assert.AreEqual( 0, findings.Length,
            "Correctness findings in the XS grammar:\n  " +
            string.Join( "\n  ", findings.Select( finding => $"{finding.Rule.Id}: {finding.Message}" ) ) );
    }

    // PARLOT101 and PARLOT102 both mean a choice dispatches no lookup table and
    // tries every alternative in order: 101 when its alternatives disagree about
    // skipping white space, 102 when one of them cannot say what it starts with.
    // XS had four of the first and two of the second, which cost it every
    // alternative of every choice on every token. Making the custom parsers
    // declare their ISeekable hints cleared all six, so this pins them at zero.
    //
    // Only these two rules are asserted. PARLOT104 is still reported twice and is
    // not XS's to fix: it needs ILoopAnalyzable, which is internal to Parlot.
    [TestMethod]
    public void Analyze_ShouldReportNoChoiceWithoutLookupTable()
    {
        var findings = GrammarAnalyzer.Analyze( new XsParser().Grammar )
            .Where( finding => finding.Rule.Id == GrammarRule.MixedWhiteSpaceChoice.Id
                            || finding.Rule.Id == GrammarRule.UnseekableAlternative.Id )
            .ToArray();

        Assert.AreEqual( 0, findings.Length,
            "Choices without a lookup table:\n  " +
            string.Join( "\n  ", findings.Select( finding => $"{finding.Rule.Id}: {finding.Message}" ) ) );
    }

    // A parser that wraps another asks it what it starts with. When each level of operators asks the
    // next one several times, a parser takes seconds to make instead of milliseconds.
    [TestMethod]
    public void Constructor_ShouldNotAskEachLevelAgainAndAgain()
    {
        _ = new XsParser();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        new XsParser().Parse( "1 + 2;" );

        Assert.IsLessThan( 2000, watch.ElapsedMilliseconds );
    }

    // Without this, Analyze_ShouldReportNoCorrectnessFindings would also pass if
    // the analyzer stopped detecting anything. This is the operator bug in three
    // lines: "<" is declared first, so the "<=" alternative is never reached.
    [TestMethod]
    public void Analyze_ShouldReportShadowedAlternative_ForAKnownBadGrammar()
    {
        var shadowed = Terms.Text( "<" ).Or( Terms.Text( "<=" ) );

        var findings = GrammarAnalyzer.Analyze( shadowed );

        Assert.IsTrue(
            findings.Any( finding => finding.Rule.Id == GrammarRule.ShadowedAlternative.Id ),
            "Expected PARLOT113, got: " +
            string.Join( ", ", findings.Select( finding => finding.Rule.Id ).DefaultIfEmpty( "none" ) ) );
    }
}
