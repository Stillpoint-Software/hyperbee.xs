using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Runs random expressions with and without await, and expects the same value, and the same calls in
/// the same order.
/// </summary>
[TestClass]
public class AsyncOrderTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "System" )]
    [DataRow( "Interpret" )]
    [DataRow( "Hyperbee" )]
    public async Task Await_ShouldChangeNeitherTheValueNorTheOrder( string compiler )
    {
        var differences = new List<string>();

        for ( var seed = 0; seed < 150; seed++ )
        {
            var random = new Random( seed );
            var expression = random.Next( 3 ) == 0 ? $"if ( {Bool( random, 2 )} ) {{ {Int( random, 2 )}; {Int( random, 3 )}; }} else {{ {Int( random, 3 )}; }}" : Int( random, 4 );

            var expected = await Run( expression.Replace( "#", "c.Get" ), compiler );
            var actual = await Run( Mark( expression, random ), compiler );

            if ( actual != expected )
                differences.Add( $"{seed}: {Mark( expression, new Random( seed ) )}\n   expected {expected}\n   actual   {actual}" );
        }

        Assert.HasCount( 0, differences, string.Join( "\n", differences.Take( 5 ) ) );
    }

    // Some of the calls wait, some of them for a task that is not done yet

    private static string Mark( string expression, Random random )
    {
        var parts = expression.Split( '#' );
        var result = parts[0];

        foreach ( var part in parts[1..] )
        {
            var end = part.IndexOf( ')' ) + 1;

            result += random.Next( 4 ) switch
            {
                0 => $"c.Get{part}",
                1 => $"( await c.Done{part[..end]} ){part[end..]}",
                _ => $"( await c.Later{part[..end]} ){part[end..]}"
            };
        }

        return result;
    }

    private static string Int( Random random, int depth ) => depth == 0 || random.Next( 6 ) == 0
        ? $"#( {random.Next( 5 )} )"
        : random.Next( 9 ) switch
        {
            0 => $"( {Int( random, depth - 1 )} + {Int( random, depth - 1 )} )",
            1 => $"( {Int( random, depth - 1 )} - {Int( random, depth - 1 )} )",
            2 => $"( {Bool( random, depth - 1 )} ? {Int( random, depth - 1 )} : {Int( random, depth - 1 )} )",
            3 => $"Math.Max( {Int( random, depth - 1 )}, {Int( random, depth - 1 )} )",
            4 => $"c.Items[{Int( random, 0 )}]",
            5 => $"{{ {Int( random, depth - 1 )}; {Int( random, depth - 1 )}; }}",
            6 => $"( ( {Bool( random, depth - 1 )} ? ( int? ) null : {Int( random, depth - 1 )} ) ?? {Int( random, depth - 1 )} )",
            7 => $"( c.Last = {Int( random, depth - 1 )} )",
            _ => $"( {Int( random, depth - 1 )} switch {{ > 2 => {Int( random, depth - 1 )}, _ => {Int( random, depth - 1 )} }} )"
        };

    private static string Bool( Random random, int depth ) => depth == 0
        ? $"#( {random.Next( 5 )} ) > 2"
        : random.Next( 4 ) switch
        {
            0 => $"( {Bool( random, depth - 1 )} && {Bool( random, depth - 1 )} )",
            1 => $"( {Bool( random, depth - 1 )} || {Bool( random, depth - 1 )} )",
            2 => $"!( {Bool( random, depth - 1 )} )",
            _ => $"{Int( random, depth - 1 )} >= {Int( random, depth - 1 )}"
        };

    private static async Task<string> Run( string expression, string compiler )
    {
        var calls = new Calls();
        var lambda = Xs.ParseLambda<Func<Calls, Task<int>>>( $"async {{ {expression}; }};", ["c"] );

        var run = compiler == "Hyperbee"
            ? HyperbeeCompiler.Compile( lambda )
            : lambda.Compile( preferInterpretation: compiler == "Interpret" );

        try
        {
            return $"{await run( calls )} last {calls.Last} after {string.Join( " ", calls.Log )}";
        }
        catch ( Exception ex )
        {
            return $"{ex.GetType().Name} after {string.Join( " ", calls.Log )}";
        }
    }

    public class Calls
    {
        public List<int> Log { get; } = [];
        public int[] Items { get; } = [10, 11, 12, 13, 14];
        public int Last { get; set; }

        public int Get( int value )
        {
            Log.Add( value );
            return value;
        }

        public Task<int> Done( int value ) => Task.FromResult( Get( value ) );

        public async Task<int> Later( int value )
        {
            Get( value );
            await Task.Yield();
            return value;
        }
    }
}
