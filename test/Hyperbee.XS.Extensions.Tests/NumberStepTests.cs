using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

// A number becomes the one that a conversion operator takes. NumberSteps in CSharpNewerCases compares the
// results. These tests are about what stays as it is, and about what is refused.

[TestClass]
public class NumberStepTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    // What takes the number without a step still gets the call

    [TestMethod]
    [DataRow( "Scale.Pick( 1 );", "double" )]
    [DataRow( "Scale.Pick( 1L );", "double" )]
    [DataRow( "Scale.Pick( 1.5 );", "double" )]
    [DataRow( "Scale.PickObject( 1 );", "object" )]
    [DataRow( "Scale.PickObject( 1L );", "object" )]
    [DataRow( "Scale.PickLong( 1 );", "long" )]
    [DataRow( "byte b = 1; Scale.PickLong( b );", "long" )]
    [DataRow( "Scale.PickParams( 1 );", "int[]" )]
    [DataRow( "Scale.PickParams( 1, 2 );", "int[]" )]
    [DataRow( "Scale.PickInt( 1, 2 );", "int" )]
    [DataRow( "Scale.PickInt( 1L, 2 );", "Weight" )]
    [DataRow( "Scale.PickLambda( () => 1 );", "double" )]
    [DataRow( "Scale.PickGeneric( 1 );", "T" )]
    [DataRow( "Scale.PickUnfit( new Weight( 1 ) );", "Weight" )]
    [DataRow( "\"\" + new Weight( 5 ) + 1;", "Hyperbee.XS.Extensions.Tests.Weight1" )]
    public void Call_ShouldKeepItsOverload( string script, string expected ) => Assert.AreEqual( expected, Run( script ) );

    // The code of a lambda can take a step for one overload, where another one needs none

    [TestMethod]
    [DataRow( "Scale.PickBody( x => Scale.Weigh( x ) );" )]
    [DataRow( "Scale.PickBody( x => ( (Weight) x ).Value );" )]
    [DataRow( "Scale.PickBody( x => { Weight w = x; return w.Value; } );" )]
    [DataRow( "Scale.PickBody( x => { Weight w; w = x; return w.Value; } );" )]
    [DataRow( "Scale.PickBody( x => { Weight F() => x; return F().Value; } );" )]
    [DataRow( "Scale.PickBody( x => new Scale( x ).Load.Value );" )]
    [DataRow( "Scale.PickBody( x => new Scale { Load = x }.Load.Value );" )]
    [DataRow( "Scale.PickBody( x => new Weight[] { x }.Length );" )]
    [DataRow( "Scale.PickBody( x => ( new Price( 1 ) * x ).Length );" )]
    [DataRow( "Scale.PickBody( x => { Func<Weight> f = () => x; return f().Value; } );" )]
    [DataRow( "Scale.PickBody( x => Scale.OnInt( y => Scale.Weigh( x ) ) );" )]
    [DataRow( "Scale.PickBody( x => ((((((((((((((((((((Scale.Weigh( x ))))))))))))))))))))) );" )]
    [DataRow( "Scale.PickResult( x => Scale.Weigh( x ) );" )]
    [DataRow( "Scale.PickTree( x => Scale.Weigh( x ) );" )]
    [DataRow( "Scale.PickNested( x => y => Scale.Weigh( x ) );" )]
    [DataRow( "new LoadReader( x => Scale.Weigh( x ) ).Kind;" )]
    [DataRow( "new LoadReader( ( int x ) => 1L )[x => Scale.Weigh( x )];" )]
    public void Call_ShouldKeepItsOverload_WhenALambdaCouldTakeAStep( string script ) => Assert.AreEqual( "Weight", Run( script ) );

    [TestMethod]
    [DataRow( "Scale.PickText( x => Scale.Weigh( x ) );", "int" )]
    [DataRow( "Scale.PickText( x => ( (Weight) x ).Value );", "int" )]
    [DataRow( "Scale.PickNested( ( int x ) => y => Scale.Weigh( x ) );", "int" )]
    public void Call_ShouldFindAnOverload_WhenItsLambdaNeedsAStep( string script, string expected ) => Assert.AreEqual( expected, Run( script ) );

    // A cast also goes between a double and a decimal, where neither holds all of the other

    [TestMethod]
    [DataRow( "( (Money) 2.5 ).Amount == 2.5m;" )]
    [DataRow( "(double) new Money( 5.7m ) == 5.7;" )]
    [DataRow( "( (Grade) 2.5 ).Way == \"long\";" )]
    [DataRow( "( 1 as Money ).Amount == 1m;" )]
    [DataRow( "checked( (Money) 5 ).Amount == 5m;" )]
    public void Cast_ShouldTakeAStep( string script ) => Assert.AreEqual( true, Run( script ) );

    [TestMethod]
    [DataRow( "Money m = 1;", "can't be set to" )]
    [DataRow( "Money m = 1.5m;", "can't be set to" )]
    [DataRow( "Weight w = 1.5;", "can't be set to" )]
    [DataRow( "Weight w = 1.5m;", "can't be set to" )]
    [DataRow( "Weight w = 1UL;", "can't be set to" )]
    [DataRow( "byte b = new Weight( 5 );", "can't be set to" )]
    [DataRow( "short s = new Grade( \"\" );", "can't be set to" )]
    [DataRow( "bool b = new Weight( 5 );", "can't be set to" )]
    [DataRow( "(Weight) true;", "can't be converted to" )]
    [DataRow( "(Weight) \"1\";", "can't be converted to" )]
    [DataRow( "(Money) DayOfWeek.Friday;", "can't be converted to" )]
    [DataRow( "Scale.Weigh( 1.5 );", "Weigh" )]
    [DataRow( "Scale.PickUnfit( 1u );", "mbiguous" )]
    [DataRow( "new Price( 1 ) * 2;", "*" )]
    [DataRow( "Price p = 1.5;", "can't be set to" )]
    [DataRow( "new Price( 1 ) + 1.5;", "+" )]
    [DataRow( "new Weight( 1 ) + new Weight( 2 );", "+" )]
    public void Step_ShouldBeRefused( string script, string message )
    {
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        StringAssert.Contains( exception.Message, message );
    }

    [TestMethod]
    [DataRow( "var p = new KeyValuePair<int, int>( 1, 2 ); p == null;" )]
    [DataRow( "KeyValuePair<int, int>? p = null; p == p;" )]
    public void Comparison_ShouldBeRefused_WhenTheTypeHasNone( string script ) => Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

    [TestMethod]
    [DataRow( "nint n = 5L;", "'nint' can't be set to a value of type 'long'" )]
    [DataRow( "nint n = 5u;", "'nint' can't be set to a value of type 'uint'" )]
    [DataRow( "nuint n = -1;", "'nuint' can't be set to a value of type 'int'" )]
    [DataRow( "int? i = 5; nint n = i;", "'nint' can't be set to a value of type 'int?'" )]
    [DataRow( "nint? n = 5; long x = n;", "'long' can't be set to a value of type 'nint?'" )]
    [DataRow( "nint n = 5; int i = n;", "'int' can't be set to a value of type 'nint'" )]
    [DataRow( "nint n = 5; n * 2;", "'*' can't be used with a value of type 'nint'" )]
    public void NativeNumber_ShouldBeRefused( string script, string message )
    {
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        StringAssert.Contains( exception.Message, message );
    }

    private static object Run( string script ) =>
        HyperbeeCompiler.Compile( Expression.Lambda<Func<object>>( Expression.Convert( Xs.Parse( script ), typeof( object ) ) ) )();
}
