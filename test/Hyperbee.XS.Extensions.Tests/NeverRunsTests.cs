namespace Hyperbee.XS.Extensions.Tests;

// Random switches, checked against what each pattern matches on its own. A case that some value
// reaches is never refused. Where every value can be tried, a case that none reaches always is.

[TestClass]
public class NeverRunsTests
{
    private const int Switches = 400;

    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( 1 )]
    [DataRow( 2 )]
    [DataRow( 3 )]
    public void Case_ShouldBeRefused_OnlyWhenNoNumberReachesIt( int seed ) =>
        AssertCases( seed, "byte", [.. Enumerable.Range( 0, 256 ).Select( value => (byte) value )], Number, isComplete: true );

    [TestMethod]
    [DataRow( 1 )]
    [DataRow( 2 )]
    public void Case_ShouldBeRefused_OnlyWhenNoBoolReachesIt( int seed ) =>
        AssertCases( seed, "bool?", new bool?[] { null, true, false }, random => Pick( random, "true", "false", "null", "bool", "{ }", "_" ), isComplete: true );

    [TestMethod]
    [DataRow( 1 )]
    [DataRow( 2 )]
    public void Case_ShouldNotBeRefused_WhenADoubleReachesIt( int seed ) =>
        AssertCases( seed, "double", new[] { double.NegativeInfinity, -1, 0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5, 5, 5.5, 6, double.PositiveInfinity, double.NaN },
            random => Pick( random, "double.NaN", "_", Range( random ), Range( random ), Range( random ) ), isComplete: true );

    [TestMethod]
    [DataRow( 1 )]
    [DataRow( 2 )]
    public void Case_ShouldBeRefused_OnlyWhenNoTextReachesIt( int seed ) =>
        AssertCases( seed, "string", [null, "", "a", "b", "ab", "abc", "abcd", "abcde", "abcdef", "abcdefg", "abcdefgh"],
            random => Pick( random, "null", "{ }", "_", "string", $"{{ Length: {Number( random )} }}", $"{{ Length: {Range( random )} }}", $"{{ Length: not {Number( random )} }}" ), isComplete: true );

    [TestMethod]
    [DataRow( 1 )]
    [DataRow( 2 )]
    [DataRow( 3 )]
    public void Case_ShouldNotBeRefused_WhenAnObjectReachesIt( int seed ) =>
        AssertCases( seed, "object",
            new object[]
            {
                null, 1, 2, 3, 4, 5, 9, 2L, "", "a", "abc", true, 'c', 1.5, DayOfWeek.Monday, new int[2], new string[1], new List<int> { 1 }, new List<string>(),
                new Version( 1, 2 ), new Version( 2, 2 ), new ArgumentException( "a" ), new ArgumentNullException( "a" ), new Exception( "a" ), typeof( string )
            },
            random => Pick( random, "null", "{ }", "_", "string", "int", "long", "\"a\"", "2", "2L", "true", "object[]", "IEnumerable<int>", "System.Collections.IList", "IComparable", "ValueType", "Enum", "Array",
                "Exception", "ArgumentException", "Type", $"int and {Range( random )}", $"string {{ Length: {Range( random )} }}", $"Version {{ Major: {Number( random )} }}",
                $"Version {{ Major: {Range( random )}, Minor: {Range( random )} }}", $"Exception {{ Message.Length: {Range( random )} }}", "Exception { InnerException: null }" ), isComplete: false );

    [TestMethod]
    [Timeout( 10_000 )]
    [DataRow( "int", "{0}" )]
    [DataRow( "int", "> {0} and < 9000" )]
    [DataRow( "string", "\"{0}\"" )]
    [DataRow( "string", "{{ Length: {0} }}" )]
    [DataRow( "Version", "{{ Major: {0}, Minor: {0} }}" )]
    [DataRow( "Version", "{{ Major: {0} }} or {{ Minor: {0} }}" )]
    public void LongSwitch_ShouldParseInTime( string type, string pattern )
    {
        var arms = Enumerable.Range( 0, 300 ).Reverse().Select( i => string.Format( pattern, i ) + $" => {i}" );

        Assert.IsNotNull( Xs.Parse( $"( {type} v ) => v switch {{ {string.Join( ", ", arms )}, _ => -1 }};" ) );
    }

    private static string Pick( Random random, params string[] patterns ) => patterns[random.Next( patterns.Length )];

    private static string Number( Random random ) => random.Next( 3 ) == 0 ? Range( random ) : random.Next( 7 ).ToString();

    private static string Range( Random random ) => $"{Pick( random, "<", "<=", ">", ">=" )} {random.Next( 6 )}";

    private static string Combine( Random random, Func<Random, string> simple, int depth ) => random.Next( depth > 0 ? 6 : 1 ) switch
    {
        3 => $"not ({Combine( random, simple, depth - 1 )})",
        4 => $"({Combine( random, simple, depth - 1 )}) and ({Combine( random, simple, depth - 1 )})",
        5 => $"({Combine( random, simple, depth - 1 )}) or ({Combine( random, simple, depth - 1 )})",
        _ => simple( random )
    };

    private static void AssertCases<T>( int seed, string type, T[] values, Func<Random, string> simple, bool isComplete )
    {
        var random = new Random( seed );
        var known = new Dictionary<string, bool[]>();
        var refused = 0;
        var accepted = 0;

        for ( var i = 0; i < Switches; i++ )
        {
            var patterns = new List<string>();

            for ( var count = random.Next( 1, 6 ); patterns.Count < count; )
            {
                var pattern = Combine( random, simple, 2 );

                // One that is not valid for the type on its own, such as "string and int", says nothing

                if ( Matches( pattern ) != null )
                    patterns.Add( pattern );
            }

            var open = Enumerable.Repeat( true, values.Length ).ToArray();
            var never = -1;

            for ( var j = 0; j < patterns.Count && never < 0; j++ )
            {
                var matches = Matches( patterns[j] );

                if ( !open.Where( ( isOpen, k ) => isOpen && matches[k] ).Any() )
                    never = j;

                open = [.. open.Select( ( isOpen, k ) => isOpen && !matches[k] )];
            }

            var script = $"( {type} v ) => v switch {{ ";
            var starts = new List<int>();

            foreach ( var pattern in patterns )
            {
                starts.Add( script.Length );
                script += $"{pattern} => {starts.Count}, ";
            }

            script += "};";

            SyntaxException error = null;

            try
            {
                Xs.Parse( script );
            }
            catch ( SyntaxException exception )
            {
                error = exception;
            }

            if ( error == null )
            {
                accepted++;
                Assert.IsTrue( !isComplete || never < 0, $"Case {never + 1} never runs: {script}" );
                continue;
            }

            refused++;
            Assert.Contains( "This case never runs", error.Message, script );
            Assert.AreNotEqual( -1, never, $"Every case runs: {script}\n{error.Message}" );
            Assert.IsGreaterThanOrEqualTo( starts[never], error.Offset, $"Case {never + 1} is the first that never runs: {script}\n{error.Message}" );
        }

        Assert.IsGreaterThan( 20, refused );
        Assert.IsGreaterThan( 20, accepted );

        bool[] Matches( string pattern )
        {
            if ( known.TryGetValue( pattern, out var matches ) )
                return matches;

            try
            {
                var test = Xs.Parse( $"( {type} v ) => v is ({pattern});" ) is System.Linq.Expressions.LambdaExpression lambda
                    ? lambda
                    : throw new InvalidOperationException( pattern );

                var match = (Func<T, bool>) test.Compile( preferInterpretation: true );
                matches = [.. values.Select( match )];
            }
            catch ( SyntaxException )
            {
                matches = null;
            }

            return known[pattern] = matches;
        }
    }
}
