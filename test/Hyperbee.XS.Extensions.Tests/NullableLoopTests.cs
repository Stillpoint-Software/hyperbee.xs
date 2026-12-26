using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// An operator on null gives null, also in a loop where an earlier pass had a value.
/// </summary>
[TestClass]
public class NullableLoopTests
{
    private static XsParser Xs => field ??= new( TestInitializer.XsConfig );

    // Each has a value in the first pass and in the last one, and null between them

    private static readonly string[] Operators =
    [
        "int? a = #5; var r = a + 1;",
        "int? a = #5; var r = 1 - a;",
        "int? a = #5; var r = a * 2;",
        "int? a = #5; var r = a / 2;",
        "int? a = #5; var r = a % 2;",
        "int? a = #5; var r = a ** 2;",
        "int? a = #5; var r = a << 1;",
        "int? a = #5; var r = a >> 1;",
        "int? a = #5; var r = a & 1;",
        "int? a = #5; var r = a | 1;",
        "int? a = #5; var r = a ^ 1;",
        "int? a = #5; int? b = 1; var r = a + b;",
        "int? a = 1; int? b = #5; var r = a + b;",
        "int? a = #5; var r = a + a * 2 - 1;",
        "int? a = #5; var r = -a;",
        "int? a = #5; var r = ~a;",
        "bool? a = #true; var r = !a;",
        "bool? a = #true; var r = a & true;",
        "bool? a = #true; var r = a | false;",
        "long? a = #5L; var r = a + 1L;",
        "double? a = #5.0; var r = a + 1.0;",
        "decimal? a = #5m; var r = a + 1m;",
        "decimal? a = #5m; var r = -a;",
        "TimeSpan? a = #TimeSpan.Zero; var r = a + TimeSpan.Zero;",
        "DateTime? a = #DateTime.MinValue; var r = a + TimeSpan.Zero;",
        "int? a = #5; long? r = a;",
        "int? a = #5; var r = ( decimal? ) a;",
        "int? a = #5; var r = ( DayOfWeek? ) a;",
        "int? r = #5; r++;",
        "int? r = #5; --r;",
        "int? r = #5; r += 1;",
        "int? r = #5; r *= 2;",
        "int? a = #5; var r = a++;",
        "int? a = #5; int? r = a > 3 ? 1 : null;",
        "int? a = #5; int? r = a == 5 ? 1 : null;",
        "int? a = #5; var r = 2 ** a;",
        "double? a = #5.0; var r = a ** 2;",
        "int? r = #5; r **= 2;",
        "DateTime? a = #DateTime.MinValue; var r = a - DateTime.MinValue;",
        "DateTime? r = #DateTime.MinValue; r += TimeSpan.Zero;",
        "TimeSpan? a = #TimeSpan.Zero; var r = a * 2.0;",
        "string a = #\"five\"; var r = a?.Length;",
        "string a = #\"five\"; var r = a?.Length + 1;"
    ];

    private static readonly string[] Loops =
    [
        "for ( var i = 0; i < 4; i++ ) { @ }",
        "foreach ( var i in new int[] { 0, 1, 2, 3 } ) { @ }",
        "var i = -1; while ( ++i < 4 ) { @ }",
        "var i = -1; loop { i++; if ( i > 3 ) { break; } @ }",
        "var f = ( int i ) => { @ }; for ( var j = 0; j < 4; j++ ) { f( j ); }",
        "await async { for ( var i = 0; i < 4; i++ ) { await Task.Yield(); @ } };"
    ];

    [TestMethod]
    [DataRow( "int? a = 5; a ** 2;", 25 )]
    [DataRow( "int? a = null; a ** 2;", null )]
    [DataRow( "int? a = null; 2 ** a;", null )]
    [DataRow( "int? a = 3; 2 ** a;", 8 )]
    [DataRow( "int? a = 3; int? b = 2; a ** b;", 9 )]
    [DataRow( "int? a = 3; int? b = null; a ** b;", null )]
    [DataRow( "double? a = 2.0; a ** 2;", 4.0 )]
    [DataRow( "double? a = null; a ** 2.0;", null )]
    [DataRow( "double? a = null; 2.0 ** a;", null )]
    [DataRow( "int? a = 5; a **= 2; a;", 25 )]
    [DataRow( "int? a = null; a **= 2; a;", null )]
    [DataRow( "int? a = null; ( a ** 2 ) ?? 7;", 7 )]
    [DataRow( "var a = 5; a ** 2;", 25 )]
    [DataRow( "var a = 5; a **= 2; a;", 25 )]
    [DataRow( "var a = 5; int? b = 2; a **= b; a;", 25 )]
    [DataRow( "var a = 5L; int? b = 2; a **= b; a;", 25L )]
    [DataRow( "5 ** null;", null )]
    [DataRow( "null ** 5;", null )]
    [DataRow( "int? a = 5; a ** null;", null )]
    [DataRow( "int? a = 5; a **= null; a;", null )]
    [DataRow( "2.0 ** null;", null )]
    [DataRow( "( null ** 5 ) ?? 7;", 7 )]
    [DataRow( "2 ** 'a' == int.MaxValue;", true )]
    [DataRow( "( 2.5m ** 2 ) == 6.25m;", true )]
    [DataRow( "byte a = 2; ( a ** 3 ) == 8;", true )]
    [DataRow( "DateTime? a = DateTime.MinValue; ( a + TimeSpan.FromDays( 1 ) ).Value.Day;", 2 )]
    [DataRow( "DateTime? a = null; a + TimeSpan.Zero;", null )]
    [DataRow( "TimeSpan? b = TimeSpan.FromDays( 1 ); ( DateTime.MinValue + b ).Value.Day;", 2 )]
    [DataRow( "TimeSpan? b = null; DateTime.MinValue + b;", null )]
    [DataRow( "DateTime? a = null; TimeSpan? b = null; a + b;", null )]
    [DataRow( "DateTime? a = DateTime.MinValue; TimeSpan? b = TimeSpan.FromDays( 2 ); ( a + b ).Value.Day;", 3 )]
    [DataRow( "DateTime? a = DateTime.MinValue; a += TimeSpan.FromDays( 1 ); a.Value.Day;", 2 )]
    [DataRow( "TimeSpan? a = TimeSpan.FromDays( 1 ); ( a * 2.0 ).Value.Days;", 2 )]
    [DataRow( "TimeSpan? a = TimeSpan.FromDays( 1 ); ( 2 * a ).Value.Days;", 2 )]
    [DataRow( "TimeSpan? a = null; a * 2;", null )]
    [DataRow( "DateTime? a = DateTime.MaxValue; ( a - TimeSpan.Zero ) == a;", true )]
    [DataRow( "DateTime? a = null; a == DateTime.MinValue;", false )]
    [DataRow( "HostAmount? a = new HostAmount( 6 ); ( a / 2L ).Value.Value;", 3 )]
    [DataRow( "HostAmount? a = new HostAmount( 6 ); ( a / 2 ).Value.Value;", 3 )]
    [DataRow( "HostAmount? a = null; a / 2;", null )]
    [DataRow( "HostAmount? a = new HostAmount( 6 ); a > 5;", true )]
    [DataRow( "HostAmount? a = null; a > 5;", false )]
    [DataRow( "HostAmount? a = new HostAmount( 6 ); ( a + 1 ).Value.Value;", 7 )]
    [DataRow( "HostAmount? a = new HostAmount( 6 ); ( a - 1 ).Value.Value;", 5 )]
    [DataRow( "HostAmount? a = new HostAmount( 6 ); ( a * 2 ).Value.Value;", 12 )]
    [DataRow( "DateTime? a = null; a != DateTime.MinValue;", true )]
    [DataRow( "DateTime? a = DateTime.MaxValue; a > DateTime.MinValue;", true )]
    [DataRow( "DateTime? a = null; a > DateTime.MinValue;", false )]
    public void Operator_ShouldTakeANullable( string script, object expected )
    {
        var lambda = Expression.Lambda<Func<object>>( Expression.Convert( Xs.Parse( script ), typeof( object ) ) );

        Assert.AreEqual( expected, lambda.Compile()(), "System" );
        Assert.AreEqual( expected, lambda.Compile( preferInterpretation: true )(), "Interpret" );
        Assert.AreEqual( expected, HyperbeeCompiler.Compile( lambda )(), "Hyperbee" );

        var written = Xs.Parse( Xs.Parse( script ).ToXS( new XsVisitorConfig( "  ", [.. TestInitializer.XsConfig.Extensions.OfType<IXsWriter>()] ) ) );

        Assert.AreEqual( expected, Expression.Lambda<Func<object>>( Expression.Convert( written, typeof( object ) ) ).Compile()(), "ToXS" );
    }

    [TestMethod]
    [DataRow( "DateTime? a = null; a + 1;", "'+'" )]
    [DataRow( "DateTime? a = null; a * TimeSpan.Zero;", "'*'" )]
    [DataRow( "5 ** true;", "'**'" )]
    [DataRow( "true ** 5;", "'**'" )]
    [DataRow( "bool? b = true; 5 ** b;", "'**'" )]
    [DataRow( "5 ** DayOfWeek.Friday;", "'**'" )]
    [DataRow( "DayOfWeek.Friday ** 2;", "'**'" )]
    [DataRow( "DayOfWeek? d = null; 2 ** d;", "'**'" )]
    [DataRow( "object o = 5.0; o ** 2;", "'**'" )]
    [DataRow( "object o = 5.0; 2 ** o;", "'**'" )]
    [DataRow( "object o = \"a\"; o ** 2;", "'**'" )]
    [DataRow( "object o = 5.0; int? n = 2; o ** n;", "'**'" )]
    [DataRow( "null ** null;", "'**'" )]
    [DataRow( "\"a\" ** 2;", "'**'" )]
    [DataRow( "2 ** DateTime.MinValue;", "'**'" )]
    [DataRow( "var i = 5; i **= true;", "'**='" )]
    [DataRow( "var i = 5; i **= null;", "'**='" )]
    [DataRow( "object o = 5.0; o **= 2;", "'**='" )]
    [DataRow( "var d = DayOfWeek.Friday; d **= 2;", "'**='" )]
    [DataRow( "HostAmount? a = null; a + new Version( 1, 0 );", "'+'" )]
    [DataRow( "HostAmount? a = null; a - true;", "'-'" )]
    public void Operator_ShouldBeRefused_WhenTheTypeHasNone( string script, string part )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        StringAssert.Contains( error.Message, part );
        Assert.IsGreaterThan( 0, error.Line );
    }

    [TestMethod]
    public void PowerAssign_ShouldThrow_WhenTheTargetCannotBeNull()
    {
        var run = Xs.Compile<Func<int>>( "var a = 5; int? b = null; a **= b; a;" );

        Assert.ThrowsExactly<InvalidOperationException>( () => run() );
    }

    public static IEnumerable<object[]> Scripts => Operators.Select( item => new object[] { item } );

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void Operator_ShouldGiveNull_AfterAPassWithAValue( string code )
    {
        // "#5" is 5 in the first and the last pass

        var type = code[..(code.IndexOf( '?' ) is var end and >= 0 and < 10 ? end + 1 : code.IndexOf( ' ' ))];
        var body = System.Text.RegularExpressions.Regex.Replace( code, "#([^;]+);", $"( i % 3 == 0 ? $1 : ( {type} ) null );" ) + " s += r.HasValue ? \"v\" : \"-\";";

        foreach ( var loop in Loops )
        {
            var script = $"var s = \"\"; {loop.Replace( "@", body )} s;";
            var lambda = Expression.Lambda<Func<string>>( Xs.Parse( script ) );

            Assert.AreEqual( "v--v", lambda.Compile()(), $"System: {script}" );
            Assert.AreEqual( "v--v", lambda.Compile( preferInterpretation: true )(), $"Interpret: {script}" );
            Assert.AreEqual( "v--v", HyperbeeCompiler.Compile( lambda )(), $"Hyperbee: {script}" );
        }
    }
}

// The first "+", "-" and "*" can't take a nullable: they take a class, give one, or take a nullable themselves

public readonly struct HostAmount( int value )
{
    public int Value => value;

    public static HostAmount operator /( HostAmount left, long right ) => new( left.Value / (int) right );
    public static bool operator >( HostAmount left, int right ) => left.Value > right;
    public static bool operator <( HostAmount left, int right ) => left.Value < right;
    public static HostAmount operator +( HostAmount left, IComparable right ) => left;
    public static HostAmount operator +( HostAmount left, long right ) => new( left.Value + (int) right );
    public static string operator -( HostAmount left, long right ) => "text";
    public static HostAmount operator -( HostAmount left, decimal right ) => new( left.Value - (int) right );
    public static HostAmount operator *( HostAmount left, long? right ) => left;
    public static HostAmount operator *( HostAmount left, decimal right ) => new( left.Value * (int) right );
}
