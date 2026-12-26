using Hyperbee.Xs.Extensions;
using Hyperbee.Xs.Interactive.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using Microsoft.DotNet.Interactive;
using Microsoft.DotNet.Interactive.Commands;
using Microsoft.DotNet.Interactive.CSharp;
using Microsoft.DotNet.Interactive.Events;

namespace Hyperbee.XS.Interactive.Tests;

[TestClass]
public class SubmitCodeTests
{
    private Kernel _kernel;

    [TestInitialize]
    public async Task InitializeKernel()
    {
        _kernel = new CompositeKernel
        {
            new CSharpKernel()
                .UseWho()
                .UseValueSharing()
        };

        await new XsKernelExtension().OnLoadAsync( _kernel );
    }

    [TestCleanup]
    public void CleanUpKernel()
    {
        _kernel?.Dispose();
    }

    [TestMethod]
    public async Task SubmitCode_WithCommand_ShouldSwitchToXs()
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync( "#!xs" );

        Assert.AreEqual( 1, events.Count );
        Assert.AreEqual( typeof( SubmitCode ), events[0].Command.GetType() );
        Assert.AreEqual( "#!xs", ((SubmitCode) events[0].Command).Code );
    }

    [TestMethod]
    public async Task SubmitCode_WithCommand_ShouldRunXs()
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        var script = "#\u0021xs\n\nvar number = 123;\nnumber;\n";

        await _kernel.SubmitCodeAsync( script );

        AssertSuccess( events );
        Assert.IsTrue( events.OfType<DisplayedValueProduced>().Any( x => (x.Value as string) == "123" ) );
    }

    [TestMethod]
    public async Task SubmitCode_ShouldShowTheItemsOfAList_AfterAReturnOfAnotherType()
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync( "#!xs\n\nreturn 5;" );
        await _kernel.SubmitCodeAsync( "#!xs\n\nnew int[] { 1, 2 };" );

        AssertSuccess( events );
        Assert.IsTrue( events.OfType<DisplayedValueProduced>().Any( x => (x.Value as string) == "[1, 2]" ) );
    }

    [TestMethod]
    [DataRow( "xs", "3" )]
    [DataRow( "xs-show", "var expression = " )]
    public async Task SubmitCode_ShouldAcceptEnumerableAndYield( string kernel, string expected )
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync( $"#!{kernel}\n\nvar t = 0; foreach( var x in enumerable {{ yield 1; yield 2; break; }} ) {{ t += x; }} t;" );

        AssertSuccess( events );
        Assert.IsTrue( events.OfType<DisplayedValueProduced>().Any( x => ((string) x.Value).Contains( expected ) ) );
    }

    [TestMethod]
    [DataRow( "xs", "6" )]
    [DataRow( "xs-show", "var expression = " )]
    public async Task SubmitCode_ShouldShowWarnings_AndTheResult( string kernel, string expected )
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync( $"#!{kernel}\n5; 6;" );

        AssertSuccess( events );

        var shown = events.OfType<DisplayedValueProduced>().Select( x => (string) x.Value ).ToArray();

        Assert.HasCount( 2, shown );
        Assert.EndsWith( "This statement does nothing, because its value isn't used.", shown[0] );
        Assert.StartsWith( "Warning: (", shown[0] );
        Assert.Contains( expected, shown[1] );
    }

    [TestMethod]
    [DataRow( "try { 1; } catch ( int x ) { 2; }", "'System.Int32' is not an exception", "(1 20)" )]
    [DataRow( "int a, a;", "The name 'a' is already declared", "(1 8)" )]
    [DataRow( "for ( ; 5; ) { }", "A condition needs a 'bool'", "(1 9)" )]
    public async Task SubmitCode_ShouldShowTheMistake_AndWhereItIs( string script, string message, string place )
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync( "#!xs\n" + script );

        var error = events.OfType<CommandFailed>().Single().Message;

        Assert.Contains( message, error );
        Assert.Contains( place, error );
    }

    [TestMethod]
    [DataRow( "async { await Task.Delay( 20 ); 7; };", "7" )]
    [DataRow( "async { await Task.Delay( 1 ); };", "null" )]
    public async Task SubmitCode_ShouldWaitForAnAsyncBlock( string script, string expected )
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync( $"#!xs\n\n{script}" );

        AssertSuccess( events );
        Assert.IsTrue( events.OfType<DisplayedValueProduced>().Any( x => (x.Value as string) == expected ) );
    }

    [TestMethod]
    public void DisplayExtension_ShouldLeaveDirectives_ToTheExtensionThatWritesThem()
    {
        const string Directive = "#package Humanizer.Core";

        var config = new XsVisitorConfig( Writers: [new DisplayParseExtension(), new PackageParseExtension()] );
        var text = XsExpressionExtensions.Directive( Directive ).ToXS( config );

        Assert.Contains( Directive, text );
    }

    [TestMethod]
    public async Task SubmitCode_ShouldReportTheErrorThatTheScriptThrows()
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync( "#!xs\n\nthrow new Exception( \"from the script\" );" );

        Assert.AreEqual( "from the script", events.OfType<CommandFailed>().First().Message );
    }

    [TestMethod]
    public async Task SubmitCode_WithCommand_ShouldAddPackage()
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        var script = "#\u0021xs\n\npackage Humanizer.Core;\nusing Humanizer;\n\nvar x = 1+5;\nvar y = x.ToWords();\ndisplay(y);\n";

        await _kernel.SubmitCodeAsync( script );

        AssertSuccess( events );
        Assert.IsTrue( events.OfType<DisplayedValueProduced>().Any( x => (x.Value as string) == "six" ) );
    }

    [TestMethod]
    public async Task SubmitCode_WithCommand_ShouldKeepVariables()
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync(
            "#\u0021xs\n\nvar x = 40;\n#\u0021whos\n" );

        var displayResult = GetDisplayResult( events );

        Assert.HasCount( 1, displayResult );
        Assert.AreEqual( "x:40", displayResult[0] );
        events.Clear();

        await _kernel.SubmitCodeAsync(
            "#\u0021xs\nx++;\nx++;\n\n#\u0021whos\n" );

        displayResult = GetDisplayResult( events );

        Assert.HasCount( 1, displayResult );
        Assert.AreEqual( "x:42", displayResult[0] );
    }

    [TestMethod]
    public async Task SubmitCode_WithCommand_ShouldRedefineVariable()
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync(
            "#\u0021xs\n\nvar x = 123;\nvar y = \"hello\";\n#\u0021whos\n" );

        var displayResult = GetDisplayResult( events );

        Assert.HasCount( 2, displayResult );
        Assert.AreEqual( "y:\"hello\"", displayResult[1] );
        Assert.AreEqual( "x:123", displayResult[0] );
        events.Clear();

        await _kernel.SubmitCodeAsync(
            "#\u0021xs\n\nvar x = \"world\";\n#\u0021whos\n" );

        displayResult = GetDisplayResult( events );

        Assert.HasCount( 2, displayResult );
        Assert.AreEqual( "y:\"hello\"", displayResult[1] );
        Assert.AreEqual( "x:\"world\"", displayResult[0] );
        events.Clear();

    }

    [TestMethod]
    public async Task SubmitCode_WithCommand_ShouldShareVariablesWithKernels()
    {
        using var events = _kernel.KernelEvents.ToSubscribedList();

        await _kernel.SubmitCodeAsync(
            "#\u0021csharp\n\nvar simple = \"test\";\n" );

        events.Clear();

        await _kernel.SubmitCodeAsync(
            "#\u0021xs\n\n#\u0021share --from csharp --name \"simple\" --as \"zSimple\"\n#\u0021whos\n" );

        var displayResult = GetDisplayResult( events );

        Assert.HasCount( 2, displayResult );
        Assert.AreEqual( "simple:\"test\"", displayResult[0] );
        Assert.AreEqual( "zSimple:\"test\"", displayResult[1] );
        events.Clear();

    }

    private static string[] GetDisplayResult( SubscribedList<KernelEvent> events )
    {
        return [.. events
            .OfType<ValueProduced>()
            .Select( x => $"{x.Name}:{x.FormattedValue.Value}" )
        ];
    }

    private static void AssertSuccess( SubscribedList<KernelEvent> events )
    {
        var failures = events.OfType<CommandFailed>().ToArray();

        if ( failures.Length > 0 )
            Assert.Fail( string.Join( '\n', failures.Select( x => x.Message ) ) );
        else
            Assert.IsTrue( events.OfType<CommandSucceeded>().Any() );
    }

}
