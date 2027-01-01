using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;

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
    [DataRow( "KeyValuePair<int, int>? p = null; p == new object();" )]
    [DataRow( "var p = new KeyValuePair<int, int>( 1, 2 ); p == new KeyValuePair<int, long>( 1, 2 );" )]
    [DataRow( "var p = new KeyValuePair<int, int>( 1, 2 ); p < p;" )]
    public void Comparison_ShouldBeRefused_WhenTheTypeHasNone( string script ) => Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

    [TestMethod]
    [DataRow( "nint n = 5L;", "'nint' can't be set to a value of type 'long'" )]
    [DataRow( "nint n = 5u;", "'nint' can't be set to a value of type 'uint'" )]
    [DataRow( "nuint n = -1;", "'nuint' can't be set to a value of type 'int'" )]
    [DataRow( "int? i = 5; nint n = i;", "'nint' can't be set to a value of type 'int?'" )]
    [DataRow( "nint? n = 5; long x = n;", "'long' can't be set to a value of type 'nint?'" )]
    [DataRow( "nint n = 5; int i = n;", "'int' can't be set to a value of type 'nint'" )]
    [DataRow( "nint n = 5; n * true;", "'*' can't be used with" )]
    [DataRow( "nint n = 5; nuint u = 5; n + u;", "'+' can't be used with" )]
    [DataRow( "nint n = 5; n + 5UL;", "'+' can't be used with" )]
    [DataRow( "nuint n = 5; var i = 1; n + i;", "'+' can't be used with" )]
    [DataRow( "nuint n = 5; n * -1;", "'*' can't be used with" )]
    [DataRow( "nuint n = 5; n == -1;", "'==' can't be used with" )]
    [DataRow( "nuint n = 5; n + 5L;", "'+' can't be used with" )]
    [DataRow( "nuint n = 5; nint i = 5; n > i;", "'>' can't be used with" )]
    [DataRow( "nuint? n = 5; -n;", "'-' can't be used with" )]
    [DataRow( "nuint n = 5; -n;", "'-' can't be used with" )]
    [DataRow( "nint n = 5; 1 << n;", "'<<' can't be used with" )]
    [DataRow( "nint n = 5; !n;", "'!' needs a bool, but found 'nint'" )]
    [DataRow( "nint n = 5; n += 5L;", "'+=' can't be used with" )]
    [DataRow( "nint n = 5; int? i = 1; n += i;", "'+=' can't be used with" )]
    [DataRow( "int i = 5; nint n = 5; i += n;", "'+=' can't be used with" )]
    [DataRow( "const nint n = 5; n++;", "The constant 'n' cannot be changed" )]
    public void NativeNumber_ShouldBeRefused( string script, string message )
    {
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );
        StringAssert.Contains( exception.Message, message );
    }

    [TestMethod]
    [DataRow( "nint n = 3; n ** 2 == 9;" )]
    [DataRow( "nint n = 3; ( n ** 2 ).GetType() == typeof( nint );" )]
    [DataRow( "nint n = 3; n **= 2; n == 9;" )]
    [DataRow( "nint n = 3; 2 ** n == 8;" )]
    [DataRow( "nint? n = null; ( n ** 2 ) == null;" )]
    [DataRow( "nint n = 3; n ** 0.5 > 1.7;" )]
    public void NativeNumber_ShouldHaveAPower( string script ) => Assert.AreEqual( true, Run( script ) );

    [TestMethod]
    [DataRow( "var n = nint.MaxValue; checked( n + 1 );" )]
    [DataRow( "var n = nint.MaxValue; checked( n * 2 );" )]
    [DataRow( "var n = nint.MinValue; checked( -n );" )]
    [DataRow( "var n = nint.MaxValue; checked { n++; } n;" )]
    [DataRow( "var n = nint.MaxValue; checked { n += 1; } n;" )]
    [DataRow( "nuint n = 1; checked( n - 2 );" )]
    public void NativeNumber_ShouldOverflow_WhenChecked( string script ) => Assert.ThrowsExactly<OverflowException>( () => Run( script ) );

    // A host's own type comes before the built-in name

    [TestMethod]
    [DataRow( "new nint( 5 ).Value;", 6 )]
    [DataRow( "nint n = new nint( 5 ); n.Value;", 6 )]
    [DataRow( "nint.Name;", "host" )]
    [DataRow( "typeof( nint ).Name;", "nint" )]
    [DataRow( "typeof( List<nint> ).GetGenericArguments()[0].Name;", "nint" )]
    [DataRow( "typeof( nuint ).Name;", "UIntPtr" )]
    [DataRow( "IntPtr n = (IntPtr) 5; (long) ( n * 2 );", 10L )]
    public void NativeName_ShouldBeTheHostsOwnType( string script, object expected )
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly( new( "HostNames" ), AssemblyBuilderAccess.Run );
        var type = assembly.DefineDynamicModule( "HostNames" ).DefineType( "Host.nint", TypeAttributes.Public );
        var value = type.DefineField( "Value", typeof( int ), FieldAttributes.Public );
        var name = type.DefineField( "Name", typeof( string ), FieldAttributes.Public | FieldAttributes.Static );

        var create = type.DefineConstructor( MethodAttributes.Public, CallingConventions.Standard, [typeof( int )] ).GetILGenerator();
        create.Emit( OpCodes.Ldarg_0 );
        create.Emit( OpCodes.Call, typeof( object ).GetConstructor( Type.EmptyTypes )! );
        create.Emit( OpCodes.Ldarg_0 );
        create.Emit( OpCodes.Ldarg_1 );
        create.Emit( OpCodes.Ldc_I4_1 );
        create.Emit( OpCodes.Add );
        create.Emit( OpCodes.Stfld, value );
        create.Emit( OpCodes.Ret );

        type.CreateType()!.GetField( name.Name )!.SetValue( null, "host" );

        var parser = new XsParser( new XsConfig( TypeResolver.Create( typeof( object ).Assembly, typeof( List<> ).Assembly, assembly ) ) );
        var body = Expression.Convert( parser.Parse( "using System.Collections.Generic; " + script ), typeof( object ) );

        Assert.AreEqual( expected, HyperbeeCompiler.Compile( Expression.Lambda<Func<object>>( body ) )() );
    }

    // A struct without "==" of its own compares with its Equals

    [TestMethod]
    [DataRow( "var a = new KeyValuePair<int, string>( 1, \"a\" ); var b = new KeyValuePair<int, string>( 1, \"a\" ); a == b;", true )]
    [DataRow( "var a = new KeyValuePair<int, string>( 1, \"a\" ); var b = new KeyValuePair<int, string>( 1, \"b\" ); a == b;", false )]
    [DataRow( "var a = new KeyValuePair<int, string>( 1, \"a\" ); var b = new KeyValuePair<int, string>( 1, \"b\" ); a != b;", true )]
    [DataRow( "var a = new Money( 1m ); a == new Money( 1.0m );", true )]
    [DataRow( "var a = new Money( 1m ); a != new Money( 1m );", false )]
    [DataRow( "Money? a = new Money( 1m ); a == new Money( 1m );", true )]
    [DataRow( "Money? a = null; a == new Money( 1m );", false )]
    [DataRow( "Money? a = null; Money? b = null; a == b;", true )]
    [DataRow( "Money? a = null; Money? b = null; a != b;", false )]
    [DataRow( "Money? a = null; a != new Money( 1m );", true )]
    [DataRow( "Money? a = null; new Money( 1m ) == a;", false )]
    [DataRow( "Money? a = null; a == a;", true )]
    [DataRow( "default( Money ) == default;", true )]
    [DataRow( "( 1, new Money( 1m ) ) == ( 1, new Money( 1m ) );", true )]
    [DataRow( "( 1, new Money( 1m ) ) != ( 1, new Money( 2m ) );", true )]
    [DataRow( "var n = 0; Money F() { n++; return new Money( 1m ); } F() == F() && n == 2;", true )]
    [DataRow( "new[] { new Money( 1m ), new Money( 2m ) }.Count( m => m == new Money( 2m ) ) == 1;", true )]
    [DataRow( "new Memory<int>( new[] { 1 } ) == new Memory<int>( new[] { 1 } );", false )]
    [DataRow( "new Rounded( 1.2 ) == new Rounded( 1.4 );", true )]
    [DataRow( "new Rounded( 1.2 ) != new Rounded( 1.8 );", true )]
    [DataRow( "Rounded? r = new Rounded( 1.2 ); r == new Rounded( 1.4 );", true )]
    [DataRow( "new Price( 1m ) == new Price( 1m );", true )]
    [DataRow( "default( Money ) is default( Money );", true )]
    [DataRow( "var m = new Money( 2m ); var x = false; switch ( m ) { case new Money( 1m ): x = false; break; case new Money( 2m ): x = true; break; } x;", true )]
    [DataRow( "Money? m = null; var x = false; switch ( m ) { case new Money( 1m ): x = false; break; case null: x = true; break; } x;", true )]
    [DataRow( "Money? m = new Money( 1m ); var x = false; switch ( m ) { case new Money( 1m ): x = true; break; default: x = false; break; } x;", true )]
    public void Struct_ShouldCompareWithEquals( string script, bool expected ) => Assert.AreEqual( expected, Run( script ) );

    private static object Run( string script ) =>
        HyperbeeCompiler.Compile( Expression.Lambda<Func<object>>( Expression.Convert( Xs.Parse( script ), typeof( object ) ) ) )();
}

public readonly struct Rounded( double value ) : IEquatable<Rounded>
{
    private readonly double _value = value;

    public bool Equals( Rounded other ) => Math.Round( _value ) == Math.Round( other._value );
    public override bool Equals( object other ) => other is Rounded rounded && Equals( rounded );
    public override int GetHashCode() => Math.Round( _value ).GetHashCode();
}
