using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Tests;

[TestClass]
public class PromptSessionTests
{
    private static object[] Session( params string[] scripts )
    {
        var parser = new XsParser( TestInitializer.XsConfig );
        var scope = new ParseScope();
        var state = new Dictionary<string, object>();
        scope.EnterScope( FrameType.Method );

        return [.. scripts.Select( Run )];

        object Run( string script )
        {
            try
            {
                return parser.ParseWithState( script, scope, state ).InvokeWithState( scope );
            }
            catch ( Exception ex )
            {
                return (ex.InnerException ?? ex).GetType().Name;
            }
        }
    }

    [TestMethod]
    public void Return_ShouldGiveItsOwnType_InEachScript() =>
        CollectionAssert.AreEqual( new object[] { 5, "a", "b", 2L }, Session( "return 5;", "\"a\";", "return \"b\";", "return 2L;" ) );

    [TestMethod]
    public void AFailedScript_ShouldLeaveNothingBehind()
    {
        var results = Session( "var x = 1;", "{ return \"s\"; nonsense(;", "return x;", "var f = ( int a ) => { return a + ; };", "return \"b\";", "x;" );

        Assert.AreEqual( nameof( SyntaxException ), results[1] );
        Assert.AreEqual( 1, results[2] );
        Assert.AreEqual( nameof( SyntaxException ), results[3] );
        Assert.AreEqual( "b", results[4] );
        Assert.AreEqual( 1, results[5] );
    }

    [TestMethod]
    public void AFunction_ShouldKeepItsDefaults_InALaterCommand()
    {
        var results = Session( "int F( int a, int b = 2 ) => a * 10 + b;", "F( 1 );", "F( a: 4 );", "F( 1, 3 );" );

        CollectionAssert.AreEqual( new object[] { 12, 42, 13 }, results[1..] );
    }

    [TestMethod]
    public void AFunction_ShouldChangeAPartOfAStruct_InAnArrayOrAList()
    {
        var results = Session(
            "void Set( ref int x ) { x = 42; }",
            "var a = new[] { ( 1, 2 ) }; Set( ref a[0].Item2 );",
            "a[0].Item2;",
            "var t = ( 1, ( 2, 3 ) ); Set( ref t.Item2.Item1 ); t.Item2.Item1;",
            "Set( ref a[0].Item1 ); a[0].Item1;" );

        CollectionAssert.AreEqual( new object[] { 42, 42, 42 }, results[2..] );
    }

    public static void Many( Action step ) => Parallel.For( 0, 20000, _ => step() );

    [TestMethod]
    [DataRow( "var r = 0;", "Interlocked.Increment( ref r );", "r;" )]
    [DataRow( "var t = ( 0, 0 );", "Interlocked.Increment( ref t.Item2 );", "t.Item2;" )]
    [DataRow( "var t = ( 0, ( 0, 0 ) );", "Interlocked.Increment( ref t.Item2.Item1 );", "t.Item2.Item1;" )]
    [DataRow( "var a = new ( int, int )[1];", "Interlocked.Increment( ref a[0].Item2 );", "a[0].Item2;" )]
    [DataRow( "var t = ( 0, 0 ); void Add( ref int x ) { Interlocked.Increment( ref x ); }", "Add( ref t.Item2 );", "t.Item2;" )]
    public void Interlocked_ShouldLoseNoChange( string first, string step, string last )
    {
        var results = Session( $"using System.Threading; {first}", $"using System.Threading; using Hyperbee.XS.Tests; PromptSessionTests.Many( () => {{ {step} }} );", last );

        Assert.AreEqual( 20000, results[2], $"{results[1]}" );
    }

    [TestMethod]
    public void AScriptThatThrows_ShouldKeepTheVariables()
    {
        var results = Session( "var x = 1;", "x = 2; int.Parse( \"q\" );", "x;", "var y = 3;", "x + y;" );

        Assert.AreEqual( nameof( FormatException ), results[1] );
        Assert.AreEqual( 2, results[2] );
        Assert.AreEqual( 5, results[4] );
    }

    [TestMethod]
    [DataRow( "!5;" )]
    [DataRow( "!5L;" )]
    [DataRow( "var x = 1; !x;" )]
    [DataRow( "!\"a\";" )]
    [DataRow( "!DayOfWeek.Monday;" )]
    [DataRow( "!null;" )]
    public void Not_ShouldRefuseWhatIsNotABool( string script ) =>
        Assert.ThrowsExactly<SyntaxException>( () => new XsParser( TestInitializer.XsConfig ).Parse( script ) );

    [TestMethod]
    [DataRow( "!true;", false )]
    [DataRow( "!!true;", true )]
    [DataRow( "!(1 > 2);", true )]
    [DataRow( "bool? b = true; !b;", false )]
    [DataRow( "~5;", -6 )]
    public void Not_ShouldTakeABool( string script, object expected ) =>
        Assert.AreEqual( expected, Expression.Lambda( new XsParser( TestInitializer.XsConfig ).Parse( script ) ).Compile().DynamicInvoke() );

    [TestMethod]
    public void Span_ShouldLiveForItsCommand() =>
        CollectionAssert.AreEqual(
            new object[] { 2, 7, 7, 3, nameof( SyntaxException ), 4 },
            Session( "var n = new int[] { 1, 2 }; n.Length;", "Span<int> s = n; s[0] = 7; var first = s[0]; first;", "n[0];", "var s = 3; s;", "ReadOnlySpan<char> t = \"abcd\"; u;", "ReadOnlySpan<char> t = \"abcd\"; t.Length;" ) );

    [TestMethod]
    [DataRow( "Span<int> s = n; s;" )]
    [DataRow( "\"abc\".AsSpan();" )]
    public void SpanResult_ShouldSayWhatToDo_AndLeaveTheSession( string script )
    {
        var parser = new XsParser( TestInitializer.XsConfig );
        var scope = new ParseScope();
        var state = new Dictionary<string, object>();
        scope.EnterScope( FrameType.Method );

        parser.ParseWithState( "var n = new int[] { 1, 2 };", scope, state ).InvokeWithState( scope );

        var error = Assert.ThrowsExactly<NotSupportedException>( () => parser.ParseWithState( script, scope, state ).InvokeWithState( scope ) );

        Assert.AreEqual( "The result of the script is a span, which can't be shown. Copy its items first, as in 'ToArray()'.", error.Message );
        Assert.AreEqual( 2, parser.ParseWithState( "n.Length;", scope, state ).InvokeWithState( scope ) );
    }

    [TestMethod]
    public void ToXS_ShouldWriteNotOnANumberAsAComplement() =>
        Assert.Contains( "~5", Expression.Not( Expression.Constant( 5 ) ).ToXS() );

    [TestMethod]
    public void Describe_ShouldStop_ForAnEndlessOrNestedCollection()
    {
        Assert.EndsWith( "99, ...]", StateExtensions.Describe( Endless() ) );
        Assert.AreEqual( "[[1], [2, 3]]", StateExtensions.Describe( new int[][] { [1], [2, 3] } ) );

        var self = new List<object>();
        self.Add( self );
        Assert.AreEqual( "[[[[[...]]]]]", StateExtensions.Describe( self ) );

        static IEnumerable<int> Endless()
        {
            for ( var i = 0; ; i++ )
                yield return i;
        }
    }
}
