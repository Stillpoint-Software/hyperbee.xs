using System.Globalization;
using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A whole number that gets too large or too small wraps around without an error, as in C#.
/// </summary>
[TestClass]
public class WrapAroundTests
{
    private static XsParser Xs => field ??= new( TestInitializer.XsConfig );

    private static readonly Type[] Large = [typeof( int ), typeof( uint ), typeof( long ), typeof( ulong )];
    private static readonly Type[] Small = [typeof( byte ), typeof( sbyte ), typeof( short ), typeof( ushort ), typeof( char )];

    public static IEnumerable<object[]> LargeTypes => Large.Select( type => new object[] { type } );
    public static IEnumerable<object[]> SmallTypes => Small.Select( type => new object[] { type } );
    public static IEnumerable<object[]> AllTypes => Large.Concat( Small ).Select( type => new object[] { type } );

    [TestMethod]
    [DynamicData( nameof( LargeTypes ) )]
    public void Operator_ShouldWrapAround( Type type )
    {
        AssertScripts( type, name =>
        [
            ($"{name} a = {name}.MaxValue; {name} b = ({name}) 1; a + b;", Max( type ) + 1),
            ($"{name} a = {name}.MinValue; {name} b = ({name}) 1; a - b;", Min( type ) - 1),
            ($"{name} a = {name}.MaxValue; {name} b = ({name}) 2; a * b;", Max( type ) * 2),
            ($"{name}.MaxValue + ({name}) 1;", Max( type ) + 1),
            ($"{name}.MinValue - ({name}) 1;", Min( type ) - 1),
            ($"{name}.MaxValue * ({name}) 2;", Max( type ) * 2)
        ] );
    }

    [TestMethod]
    [DynamicData( nameof( AllTypes ) )]
    public void Assignment_ShouldWrapAround( Type type )
    {
        AssertScripts( type, name =>
        [
            ($"{name} a = {name}.MaxValue; a++; a;", Max( type ) + 1),
            ($"{name} a = {name}.MaxValue; ++a;", Max( type ) + 1),
            ($"{name} a = {name}.MinValue; a--; a;", Min( type ) - 1),
            ($"{name} a = {name}.MinValue; --a;", Min( type ) - 1),
            ($"{name} a = {name}.MaxValue; {name} b = ({name}) 1; a += b; a;", Max( type ) + 1),
            ($"{name} a = {name}.MinValue; {name} b = ({name}) 1; a -= b; a;", Min( type ) - 1),
            ($"{name} a = {name}.MaxValue; {name} b = ({name}) 2; a *= b; a;", Max( type ) * 2)
        ] );
    }

    // A smaller type is worked out as an int, so the result fits

    [TestMethod]
    [DynamicData( nameof( SmallTypes ) )]
    public void Operator_ShouldFit_ForASmallType( Type type )
    {
        AssertScripts( typeof( int ), _ =>
        [
            ($"{Name( type )} a = {Name( type )}.MaxValue; a + a;", Max( type ) * 2),
            ($"{Name( type )} a = {Name( type )}.MinValue; {Name( type )} b = {Name( type )}.MaxValue; a - b;", Min( type ) - Max( type )),
            ($"{Name( type )} a = {Name( type )}.MaxValue; a * 2;", Max( type ) * 2)
        ] );
    }

    [TestMethod]
    [DataRow( "var a = int.MinValue; -a;", int.MinValue )]
    [DataRow( "-int.MinValue;", int.MinValue )]
    [DataRow( "var a = long.MinValue; -a;", long.MinValue )]
    [DataRow( "var a = 100000; a * a;", 1410065408 )]
    [DataRow( "100000 * 100000;", 1410065408 )]
    [DataRow( "int? a = int.MaxValue; a + 1;", int.MinValue )]
    [DataRow( "int? a = int.MaxValue; a++; a;", int.MinValue )]
    [DataRow( "int? a = int.MaxValue; a += 1; a;", int.MinValue )]
    [DataRow( "byte? a = 255; a++; a;", (byte) 0 )]
    // A larger type on either side gives room
    [DataRow( "100000L * 100000;", 10000000000L )]
    [DataRow( "100000 * 100000.0;", 1e10 )]
    [DataRow( "var a = int.MaxValue; a + 1L;", 2147483648L )]
    // Casts and shifts
    [DataRow( "(byte) 300;", (byte) 44 )]
    [DataRow( "(int) 10000000000L;", 1410065408 )]
    [DataRow( "(uint) -1;", uint.MaxValue )]
    [DataRow( "1 << 33;", 2 )]
    [DataRow( "1L << 65;", 2L )]
    // Rounding
    [DataRow( "float a = 16777217; a;", 16777216f )]
    [DataRow( "double a = 9007199254740993L; a;", 9007199254740992d )]
    public void Number_ShouldLoseWhatDoesNotFit( string script, object expected ) => AssertResult( script, expected );

    [TestMethod]
    [DataRow( "var a = decimal.MaxValue; a + 1m;" )]
    [DataRow( "var a = decimal.MinValue; a - 1m;" )]
    [DataRow( "var a = decimal.MaxValue; a * 2m;" )]
    [DataRow( "var a = decimal.MaxValue; a++; a;" )]
    [DataRow( "var a = decimal.MaxValue; a += 1m; a;" )]
    [DataRow( "var a = int.MinValue; var b = -1; a / b;" )]
    [DataRow( "var a = 10000000000m; (int) a;" )]
    public void Number_ShouldThrow_WhereNetHasNoOtherWay( string script )
    {
        foreach ( var (name, run) in Compiled( script ) )
        {
            try
            {
                Assert.Fail( $"{name} gives {run()}: {script}" );
            }
            catch ( OverflowException )
            {
            }
        }
    }

    private static string Name( Type type ) => Type.GetTypeCode( type ) switch
    {
        TypeCode.Int32 => "int",
        TypeCode.UInt32 => "uint",
        TypeCode.Int64 => "long",
        TypeCode.UInt64 => "ulong",
        TypeCode.Int16 => "short",
        TypeCode.UInt16 => "ushort",
        var code => code.ToString().ToLowerInvariant()
    };

    private static decimal Max( Type type ) => Limit( type, "MaxValue" );

    private static decimal Min( Type type ) => Limit( type, "MinValue" );

    private static decimal Limit( Type type, string name ) =>
        type.GetField( name )!.GetValue( null ) is var value && value is char letter ? letter : Convert.ToDecimal( value, CultureInfo.InvariantCulture );

    // The number that is left when the ones that don't fit are taken off

    private static object Wrap( Type type, decimal number )
    {
        var size = Max( type ) - Min( type ) + 1;

        while ( number > Max( type ) )
            number -= size;

        while ( number < Min( type ) )
            number += size;

        return type == typeof( char ) ? (char) number : Convert.ChangeType( number, type, CultureInfo.InvariantCulture );
    }

    private static void AssertScripts( Type type, Func<string, (string Script, decimal Number)[]> scripts )
    {
        foreach ( var (script, number) in scripts( Name( type ) ) )
            AssertResult( script, Wrap( type, number ) );
    }

    private static void AssertResult( string script, object expected )
    {
        foreach ( var (name, run) in Compiled( script ) )
            Assert.AreEqual( expected, run(), $"{name}: {script}" );
    }

    private static IEnumerable<(string Name, Func<object> Run)> Compiled( string script )
    {
        var lambda = Expression.Lambda<Func<object>>( Expression.Convert( Xs.Parse( script ), typeof( object ) ) );

        yield return ("System", lambda.Compile());
        yield return ("Interpret", lambda.Compile( preferInterpretation: true ));
        yield return ("Hyperbee", HyperbeeCompiler.Compile( lambda ));
    }
}
