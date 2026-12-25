using System.Linq.Expressions;

namespace Hyperbee.XS.Extensions.Tests;

// Every pair of values with every operator, and every value in every other place. A mistake has to be
// a SyntaxException with a place, whose text is of XS. The text of .NET is about expression trees.

[TestClass]
public class ErrorTextTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    private const string Declarations =
        "int i = 5; double d = 1.5; decimal m = 1.5m; string s = \"a\"; bool b = true; char c = 'c'; int? n = 5; object o = new object(); " +
        "DayOfWeek e = DayOfWeek.Monday; ulong u = (ulong) 5; TimeSpan t = TimeSpan.Zero; int[] a = new int[2]; Func<int> f = () => 1; Version v = new Version( 1, 2 ); ";

    private static readonly string[] Values = ["i", "d", "m", "s", "b", "c", "n", "o", "e", "u", "t", "a", "f", "v", "null"];

    public static IEnumerable<object[]> Operators =>
        "+ - * / % ** << >> & | ^ && || == != < <= > >= ?? = += -= *= /= %= **= <<= >>= &= |= ^= ??=".Split( ' ' ).Select( text => new object[] { text } );

    [TestMethod]
    [DynamicData( nameof( Operators ) )]
    public void MistakeWithAnOperator_ShouldHaveATextOfXs( string text ) =>
        AssertTexts( from left in Values from right in Values select $"{left} {text} {right};" );

    [TestMethod]
    [DataRow( "-@;" )]
    [DataRow( "!@;" )]
    [DataRow( "~@;" )]
    [DataRow( "?@;" )]
    [DataRow( "!?@;" )]
    [DataRow( "@++;" )]
    [DataRow( "--@;" )]
    [DataRow( "@();" )]
    [DataRow( "@( 1 );" )]
    [DataRow( "@[ 0 ];" )]
    [DataRow( "@[ \"a\" ];" )]
    [DataRow( "@[ 0, 0 ];" )]
    [DataRow( "@.Foo;" )]
    [DataRow( "@.Foo();" )]
    [DataRow( "@.ToString( \"a\", 1, 2 );" )]
    [DataRow( "a[ @ ];" )]
    [DataRow( "a[ 0 ] = @;" )]
    [DataRow( "v.Major = @;" )]
    [DataRow( "Math.PI = @;" )]
    [DataRow( "int q = @;" )]
    [DataRow( "string q = @;" )]
    [DataRow( "const int q = @;" )]
    [DataRow( "( int ) @;" )]
    [DataRow( "( string ) @;" )]
    [DataRow( "( DayOfWeek ) @;" )]
    [DataRow( "@ as int;" )]
    [DataRow( "@ as string;" )]
    [DataRow( "@ is string q;" )]
    [DataRow( "@ is > 5;" )]
    [DataRow( "@ is { Length: 5 };" )]
    [DataRow( "@ switch { 5 => 1, _ => 2 };" )]
    [DataRow( "switch ( @ ) { case 5: 1; }" )]
    [DataRow( "@ ? 1 : 2;" )]
    [DataRow( "true ? @ : 1;" )]
    [DataRow( "if ( @ ) 1;" )]
    [DataRow( "throw @;" )]
    [DataRow( "foreach ( var q in @ ) { }" )]
    [DataRow( "using ( var q = @ ) { }" )]
    [DataRow( "async { await @; };" )]
    [DataRow( "enumerable { yield 1; yield @; };" )]
    [DataRow( "new int[ @ ];" )]
    [DataRow( "new int[] { @ };" )]
    [DataRow( "new List<int> { @ };" )]
    [DataRow( "new Version( @ );" )]
    [DataRow( "Math.Abs( @ );" )]
    [DataRow( "Func<int> q = () => @;" )]
    [DataRow( "$\"{@:N2}\";" )]
    public void Mistake_ShouldHaveATextOfXs( string form ) => AssertTexts( Values.Select( value => form.Replace( "@", value ) ) );

    private static void AssertTexts( IEnumerable<string> scripts )
    {
        foreach ( var script in scripts )
        {
            try
            {
                Xs.Parse( Declarations + script );
            }
            catch ( Exception exception )
            {
                Assert.IsInstanceOfType<SyntaxException>( exception, script );

                var syntax = (SyntaxException) exception;

                Assert.IsGreaterThanOrEqualTo( Declarations.Length, syntax.Offset, $"The place of the mistake in: {script}" );
                Assert.DoesNotContain( "Expression", syntax.Message.Split( '\n' )[0], script );

                for ( var inner = syntax.InnerException; inner != null; inner = inner.InnerException )
                {
                    if ( inner.Source == typeof( Expression ).Assembly.GetName().Name )
                        Assert.DoesNotContain( inner.Message.Split( " (" )[0], syntax.Message, script );
                }
            }
        }
    }
}
