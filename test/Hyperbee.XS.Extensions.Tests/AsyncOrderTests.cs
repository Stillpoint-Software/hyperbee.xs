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

    public static IEnumerable<object[]> Scripts =>
        from script in new[]
        {
            // a value from an earlier pass of a loop
            "var s = 0; for ( var i = 1; i < 4; i++ ) { var t = i == 1 ? #( 7 ) : default( int ); s = s * 10 + t; } s;",
            "var s = 0; for ( var i = 1; i < 4; i++ ) { var t = i == 1 ? #( 7 ) : 0; s = s * 10 + t; } s;",
            "var s = 0; for ( var i = 1; i < 4; i++ ) { int? t = i == 1 ? #( 7 ) : null; s = s * 10 + ( t ?? 1 ); } s;",
            "var s = 0; for ( var i = 1; i < 4; i++ ) { var t = i switch { 1 => #( 7 ), _ => default( int ) }; s = s * 10 + t; } s;",
            "var s = 0; for ( var i = 1; i < 4; i++ ) { var t = try { i == 1 ? #( 7 ) : throw new Exception(); } catch { default( int ); }; s = s * 10 + t; } s;",
            "var s = 0; foreach ( var i in new int[] { 1, 2, 3 } ) { if ( i == 2 ) { continue; } s = s * 10 + #( i ); } s;",
            "var s = 0; while ( s < 3 && #( 1 ) > 0 ) { s++; } s;",
            "var s = 0; do { s++; } while ( s < 3 || #( 1 ) > 4 ); s;",
            "var s = 0; for ( var i = 0; i < 3; i++ ) { for ( var j = 0; j < 3; j++ ) { var k = #( j ); if ( k == i ) { break; } s = s * 10 + k + 1; } } s;",

            // a struct changes in its place
            "var p = new HostPair { First = #( 1 ), Second = 2 }; p.First * 10 + p.Second;",
            "var p = new HostPair { First = c.Get( 1 ), Second = #( 2 ) }; p.First * 10 + p.Second;",
            "new HostPair { First = #( 1 ), Second = #( 2 ) }.Sum();",
            "var p = new HostPair( #( 1 ), #( 2 ) ); p.First * 10 + p.Second;",
            "var p = new HostPair(); p.First = #( 5 ); p.First;",
            "var p = new HostPair(); p.First += #( 5 ); p.First += #( 6 ); p.First;",
            "var p = new HostPair(); p.Third = #( 5 ); p.Third;",
            "var p = new HostPair(); p.Add( #( 5 ) ); p.First;",
            "var p = new HostPair(); p.Add( #( 5 ) ); var q = p; q.Add( #( 1 ) ); p.First * 10 + q.First;",
            "var a = new HostPair[ 2 ]; a[ #( 1 ) ].First = #( 5 ); a[ 1 ].First * 10 + a[ 0 ].First;",
            "var a = new HostPair[ 2 ]; a[ c.Get( 1 ) ].Add( #( 5 ) ); a[ 1 ].First * 10 + a[ 0 ].First;",
            "HostPair? p = new HostPair { First = 3 }; ( p ?? new HostPair { First = #( 1 ) } ).First;",
            "HostPair? p = null; ( p ?? new HostPair { First = #( 1 ) } ).First;",

            // "??" asks for null only, and not a "!=" of the type
            "( ( c.Get( 1 ) > 0 ? new HostText( 3 ) : null ) ?? { #( 2 ); new HostText( 4 ); } ).Value;",
            "var t = new HostText( 3 ); ( t ?? { #( 2 ); new HostText( 4 ); } ).Value;",
            "HostText t = null; ( t ?? { #( 2 ); new HostText( 4 ); } ).Value;",
            "HostText t = null; ( t ?? new HostText( #( 4 ) ) ).Value;",
            "HostPair? p = new HostPair { First = 3 }; ( p ?? { #( 2 ); new HostPair { First = 4 }; } ).First;",
            "HostPair? p = null; ( p ?? { #( 2 ); new HostPair { First = 4 }; } ).First;",
            "HostPair? p = null; ( p ?? new HostPair { First = #( 4 ) } ).First;",
            "HostPair? p = null; ( p ?? new HostPair( #( 4 ), 1 ) ).First;",
            "HostPair? p = new HostPair( 3, 1 ); ( p ?? new HostPair( #( 4 ), 1 ) ).First;",
            "HostPair? p = null; HostPair? q = p ?? { #( 2 ); (HostPair?) new HostPair( 4, 1 ); }; q.Value.First;",
            "int? n = null; n ?? #( 4 );",
            "int? n = 3; n ?? #( 4 );",

            // elements and members
            "var a = new int[] { 10, 20 }; a[ #( 1 ) ]++; a[ 1 ];",
            "var a = new int[] { 10, 20 }; a[ c.Get( 1 ) ] += #( 9 ); a[ 1 ];",
            "var a = new int[] { 10, 20 }; var i = 0; a[ i++ ] = i + #( 9 ); a[ 0 ] * 10 + i;",
            "var a = new int[] { 10, 20 }; a[ 0 ] + { a[ 0 ] = 50; #( 1 ); } + a[ 0 ];",
            "var d = new Dictionary<int, int> { [ #( 1 ) ] = #( 2 ), [ 3 ] = #( 4 ) }; d[ 1 ] * 10 + d[ 3 ];",
            "var l = new List<int> { c.Get( 1 ), #( 2 ), c.Get( 3 ) }; l[ 0 ] * 100 + l[ 1 ] * 10 + l[ 2 ];",
            "c.Last = c.Get( 1 ) + #( 2 ); c.Last += #( 3 ); c.Last;",
            "\"abcdef\".Substring( #( 1 ), c.Get( 2 ) ).Length + #( 1 );",

            // variables
            "var x = 1; var y = x + { x = 5; #( 1 ); } + x; y;",
            "var x = 1; var f = () => x = 5; x + f() + #( x );",
            "var x = 1; { var y = #( 5 ); x += y; } { var y = 2; x += #( y ); } x;",
            "var x = 1; Func<int, int> f = y => y + x; x = #( 4 ); f( #( 2 ) );",

            // a switch and a try
            "switch ( c.Get( 2 ) ) { case 1: #( 5 ); case 2: c.Get( 1 ); #( 7 ) + 1; default: 0; }",
            "switch ( #( 3 ) ) { case 1: 5; case 2: 6; default: c.Get( 1 ); 1 + #( 7 ); }",
            "object o = c.Get( 5 ); o switch { string => 1, int n when n > #( 9 ) => 2, int n => n + #( 3 ), _ => 0 };",
            "object o = c.Get( 5 ); o is int n && n > #( 3 ) ? n : 0;",
            "try { #( 1 ) / #( 0 ); } catch ( DivideByZeroException ) { c.Get( 2 ); 1 + #( 3 ); }",
            "c.Get( 9 ) - { try { #( 1 ) / #( 0 ); } catch ( DivideByZeroException ) { 1 + #( 3 ); } };",
            "var x = 0; try { x = #( 1 ); 1 + #( 2 ); } finally { x += #( 5 ); c.Last = x; }",
            "try { throw new HostException( $\"{#( 4 )}\" ); } catch ( HostException e ) { e.Message.Length + #( 1 ); }"
        }
        select new object[] { script };

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public async Task Await_ShouldKeepTheMeaningOfAScript( string script )
    {
        foreach ( var compiler in new[] { "System", "Interpret", "Hyperbee" } )
        {
            var expected = await Run( script.Replace( "#", "c.Get" ), compiler );

            Assert.DoesNotStartWith( "SyntaxException", expected );

            for ( var seed = 0; seed < 4; seed++ )
                Assert.AreEqual( expected, await Run( Mark( script, new Random( seed ) ), compiler ), $"{compiler}: {Mark( script, new Random( seed ) )}" );
        }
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

public struct HostPair( int first, int second )
{
    public int First = first;
    public int Second = second;
    public int Third { get; set; }

    public readonly int Sum() => First + Second;
    public void Add( int value ) => First += value;
}

// Its "!=" says that nothing differs, not even null

public class HostText( int value )
{
    public int Value => value;

    public static bool operator ==( HostText left, HostText right ) => true;
    public static bool operator !=( HostText left, HostText right ) => false;
    public override bool Equals( object other ) => true;
    public override int GetHashCode() => 0;
}
