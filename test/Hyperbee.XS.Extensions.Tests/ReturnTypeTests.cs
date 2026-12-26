using System.Globalization;
using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// The type of a lambda whose returns have different types. The expected results are those of the C# compiler,
/// apart from the ones for the value that a script gives without a 'return'.
/// </summary>
[TestClass]
public class ReturnTypeTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]

    // The type that all the others convert to

    [DataRow( "1 | 2.5", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "2.5 | 1", "Double", "2.5 Double, 1 Double" )]
    [DataRow( "1 | 2L | 2.5", "Double", "1 Double, 2 Double, 2.5 Double" )]
    [DataRow( "1 | 2.5m", "Decimal", "1 Decimal, 2.5 Decimal" )]
    [DataRow( "1f | 2.5", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "1u | 2L", "Int64", "1 Int64, 2 Int64" )]
    [DataRow( "a | 2L", "Int64", "1 Int64, 2 Int64" )]
    [DataRow( "1 | 'c'", "Int32", "1 Int32, 99 Int32" )]
    [DataRow( "'c' | 1", "Int32", "99 Int32, 1 Int32" )]
    [DataRow( "new ArgumentNullException() | new ArgumentException()", "ArgumentException", "ArgumentNullException, ArgumentException" )]
    [DataRow( "new ArgumentException() | new FormatException() | new Exception()", "Exception", "ArgumentException, FormatException, Exception" )]
    [DataRow( "1 | \"a\" | new object()", "Object", "1 Int32, a String, Object" )]
    [DataRow( "1 | ( object ) 2", "Object", "1 Int32, 2 Int32" )]
    [DataRow( "1 | Index.End", "Index", "Index, Index" )]
    [DataRow( "( 1, 2 ) | ( 1L, 2.5 )", "ValueTuple`2", "(1, 2) ValueTuple`2, (1, 2.5) ValueTuple`2" )]

    // The types decide, and not the value of a constant

    [DataRow( "1 | ( byte ) 2", "Int32", "1 Int32, 2 Int32" )]
    [DataRow( "( byte ) 2 | 1", "Int32", "2 Int32, 1 Int32" )]
    [DataRow( "( byte ) 2 | ( short ) 3", "Int16", "2 Int16, 3 Int16" )]

    // A null has no type of its own

    [DataRow( "null | \"a\"", "String", "null, a String" )]
    [DataRow( "\"a\" | null", "String", "a String, null" )]
    [DataRow( "1 | ( int? ) 2", "Nullable`1", "1 Int32, 2 Int32" )]
    [DataRow( "null | ( int? ) 2 | 3", "Nullable`1", "null, 2 Int32, 3 Int32" )]

    // Values that take the type of the place they go to

    [DataRow( "a == 1 ? 1 : \"a\" | new object()", "Object", "1 Int32, Object" )]
    [DataRow( "[1] | new int[] { 2 }", "Int32[]", "Int32[], Int32[]" )]
    [DataRow( "x => x + 1 | ( int x ) => x", "Func`2", "Func`2, Func`2" )]
    public void Lambda_ShouldHaveTheTypeThatItsReturnsConvertTo( string values, string type, string results )
    {
        Check( $"var f = ( int a ) => {{ {Returns( values )} }}; f;", type, results );
        Check( $"var f = ( int a ) => {{ {AsElse( values )} }}; f;", type, results );
        Check( $"var f = ( int a ) => {{ {AsSwitch( values )} }}; f;", type, results );
        Check( $"var f = ( int a ) => {{ {InBlocks( values )} }}; f;", type, results );
        Check( $"var f = ( int a ) => async {{ await Task.Yield(); {Returns( values )} }}; f;", type, results );
    }

    [TestMethod]

    // Each return converts to what the delegate returns

    [DataRow( "Func<int, object>", "1 | \"a\"", "1 Int32, a String" )]
    [DataRow( "Func<int, object>", "1 | 2.5", "1 Int32, 2.5 Double" )]
    [DataRow( "Func<int, object>", "null | 1", "null, 1 Int32" )]
    [DataRow( "Func<int, object>", "1 | 2", "1 Int32, 2 Int32" )]
    [DataRow( "Func<int, byte>", "1 | 2", "1 Byte, 2 Byte" )]
    [DataRow( "Func<int, double>", "1 | 2.5", "1 Double, 2.5 Double" )]
    [DataRow( "Func<int, long>", "1 | 2L", "1 Int64, 2 Int64" )]
    [DataRow( "Func<int, long>", "a | 2", "1 Int64, 2 Int64" )]
    [DataRow( "Func<int, int?>", "1 | null", "1 Int32, null" )]
    [DataRow( "Func<int, Exception>", "new ArgumentException() | new FormatException()", "ArgumentException, FormatException" )]
    [DataRow( "Func<int, IComparable>", "1 | \"a\"", "1 Int32, a String" )]
    [DataRow( "Func<int, DayOfWeek>", "0 | DayOfWeek.Friday", "Sunday DayOfWeek, Friday DayOfWeek" )]
    [DataRow( "Func<int, Func<int, int>>", "x => x | x => x + 1", "Func`2, Func`2" )]
    [DataRow( "Func<int, int[]>", "[1] | [2]", "Int32[], Int32[]" )]
    [DataRow( "Func<int, List<double>>", "[1] | [2.5]", "List`1, List`1" )]
    public void Lambda_ShouldConvertEachReturn_ToWhatItsDelegateReturns( string type, string values, string results )
    {
        foreach ( var parameter in new[] { "a", "( int a )" } )
        {
            Check( $"{type} f = {parameter} => {{ {Returns( values )} }}; f;", null, results );
            Check( $"var f = new {type}( {parameter} => {{ {InBlocks( values )} }} ); f;", null, results );
        }
    }

    [TestMethod]

    // An async block converts to the Task that is asked for, as an async lambda of C# does

    [DataRow( "Task<double>", "1", "1 Double, 1 Double" )]
    [DataRow( "Task<double>", "1 | 2.5", "1 Double, 2.5 Double" )]
    [DataRow( "Task<object>", "1 | 2.5", "1 Int32, 2.5 Double" )]
    [DataRow( "Task<object>", "1 | \"a\"", "1 Int32, a String" )]
    [DataRow( "Task<object>", "\"a\"", "a String, a String" )]
    [DataRow( "Task<byte>", "1 | 2", "1 Byte, 2 Byte" )]
    [DataRow( "Task<int?>", "1 | null", "1 Int32, null" )]
    [DataRow( "Task<Exception>", "new ArgumentException() | new FormatException()", "ArgumentException, FormatException" )]
    [DataRow( "Task<Func<int, int>>", "x => x | x => x + 1", "Func`2, Func`2" )]
    [DataRow( "Task<int[]>", "[1] | [2]", "Int32[], Int32[]" )]
    public void AsyncBlock_ShouldConvertEachReturn_ToTheTaskItIsUsedAs( string type, string values, string results )
    {
        var returns = values.Contains( '|' ) ? Returns( values ) : $"return {values};";

        foreach ( var parameter in new[] { "a", "( int a )" } )
        {
            Check( $"Func<int, {type}> f = {parameter} => async {{ await Task.Yield(); {returns} }}; f;", null, results );
            Check( $"Func<int, {type}> f = {parameter} => async {{ {returns} }}; f;", null, results );
            Check( $"Func<int, {type}> f = {parameter} => {{ return async {{ {returns} }}; }}; f;", null, results );
        }

        Check( $"{type} F( int a ) => async {{ await Task.Yield(); {returns} }}; Func<int, {type}> f = F; f;", null, results );
        Check( $"{type} F( int a ) {{ {type} t = async {{ {returns} }}; return t; }} Func<int, {type}> f = F; f;", null, results );
    }

    [TestMethod]
    [DataRow( "Func<Task<double>> f = () => async { 1; }; f().Result;", "1 Double" )]
    [DataRow( "Func<Task<double>> f = () => async { var x = 1; if ( x > 1 ) return x; x + 1; }; f().Result;", "2 Double" )]
    [DataRow( "Func<Task<double>> f = () => async { var n = 0; foreach ( var i in new[] { 1, 2 } ) { n += await Task.FromResult( i ); if ( n == 3 ) return n; } return 2.5; }; f().Result;", "3 Double" )]
    [DataRow( "Func<Task<double>> f = () => async { using var m = new System.IO.MemoryStream(); await Task.Yield(); return m.Length; }; f().Result;", "0 Double" )]
    [DataRow( "Func<Task<double>> f = () => async { try { return await Task.FromResult( 1 ); } catch { return 2.5; } }; f().Result;", "1 Double" )]
    [DataRow( "Func<Task> f = () => async { return 1; }; f().Wait(); 5;", "5 Int32" )]
    [DataRow( "Task.Run<object>( () => async { if ( 1 < 2 ) return 1; return \"a\"; } ).Result;", "1 Int32" )]
    [DataRow( "async { double d = await async { return 1; }; Task<object> t = async { return d; }; return await t; }.Result;", "1 Double" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.DoubleOrObjectTask( () => async { return 1; } );", "double String" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.IntOrDoubleTask( () => async { return 1; } );", "int String" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.IntOrDoubleTask( () => async { return 2.5; } );", "double String" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.IntOrDoubleTask( () => async { if ( 1 < 2 ) return 1; return 2.5; } );", "double String" )]
    [DataRow( "Func<int, Task<double>> f = a => async { if ( a == 1 ) return 1; throw new Exception(); }; f( 1 ).Result;", "1 Double" )]
    [DataRow( "Func<Task<double>> f = () => async { throw new FormatException(); }; try { f().Wait(); 1; } catch ( AggregateException e ) { e.InnerException is FormatException ? 5 : 2; }", "5 Int32" )]
    [DataRow( "Func<Task<double>> f = () => async { while ( true ) { await Task.Yield(); throw new FormatException(); } }; try { f().Wait(); 1; } catch ( AggregateException e ) { e.InnerException is FormatException ? 5 : 2; }", "5 Int32" )]
    [DataRow( "Task.Run( () => async { return 1; } ).Result;", "1 Int32" )]
    [DataRow( "Task.Run( () => async { if ( 1 < 2 ) return 1; return 2.5; } ).Result;", "1 Double" )]
    [DataRow( "Task.Run( () => async { await Task.Yield(); } ).Wait(); 5;", "5 Int32" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.TaskOrDoubleTask( () => async { return 1; } );", "double String" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.DoubleOrObjectTask( () => async { if ( 1 < 2 ) return 1; return \"a\"; } );", "object String" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.IntOrDouble( a => { if ( a == 1 ) return 1; return 2.5; } );", "double String" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.TextOrObject( () => 1 < 2 ? 1 : \"a\" );", "object String" )]
    public void AsyncBlock_ShouldGiveTheTaskItIsUsedAs( string script, string expected )
    {
        foreach ( var value in Run( script ) )
            Assert.AreEqual( expected, Describe( value ) );
    }

    public static string DoubleOrObjectTask( Func<Task<double>> _ ) => "double";
    public static string DoubleOrObjectTask( Func<Task<object>> _ ) => "object";
    public static string IntOrDoubleTask( Func<Task<int>> _ ) => "int";
    public static string TaskOrDoubleTask( Func<Task> _ ) => "Task";
    public static string TaskOrDoubleTask( Func<Task<double>> _ ) => "double";
    public static string TextOrObject( Func<string> _ ) => "string";
    public static string TextOrObject( Func<object> _ ) => "object";
    public static string IntOrDoubleTask( Func<Task<double>> _ ) => "double";

    [TestMethod]
    [DataRow( "Func<Task<int>> f = () => async { return 2.5; };" )]
    [DataRow( "Func<Task<byte>> f = () => async { return 300; };" )]
    [DataRow( "Func<Task<double>> f = () => async { if ( 1 < 2 ) return 1; return \"a\"; };" )]
    [DataRow( "Func<Task<Task<double>>> f = () => async { return 1; };" )]
    [DataRow( "Func<Task> f = () => async { if ( 1 < 2 ) return 1; return \"a\"; };" )]
    [DataRow( "async { if ( 1 < 2 ) return 1; return \"a\"; }.Result;" )]
    [DataRow( "async { await async { if ( 1 < 2 ) return 1; return \"a\"; }; };" )]
    [DataRow( "Task.Run( () => async { if ( 1 < 2 ) return 1; return \"a\"; } );" )]
    public void AsyncBlock_ShouldBeRefused_WhenAReturnDoesNotFit( string script )
    {
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ) );

        if ( script.Contains( "\"a\"" ) )
        {
            StringAssert.Contains( exception.Message, "Mismatched return types: Expected System.Int32, found System.String." );
            StringAssert.Contains( exception.Message, $"(1 {script.IndexOf( "return \"a\"" ) + 1})" );
        }
    }

    [TestMethod]

    // The value at the end counts as a return

    [DataRow( "if ( a == 1 ) return 1; 2.5;", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "if ( a == 1 ) return 2.5; 1;", "Double", "2.5 Double, 1 Double" )]
    [DataRow( "if ( a == 1 ) return \"a\"; null;", "String", "a String, null" )]
    [DataRow( "if ( a == 1 ) { return 1; } else { 2.5; }", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "if ( a == 1 ) return 1; { var b = a + 0.5; b; }", "Double", "1 Double, 2.5 Double" )]

    [DataRow( "if ( a == 1 ) { 1; } else { return 2.5; }", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "switch ( a ) { case 1: return 1; default: 2.5; }", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "try { if ( a == 1 ) throw new Exception(); 2.5; } catch { return 1; }", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "if ( a == 1 ) return \"a\"; default( string );", "String", "a String, null" )]

    // Other ways to get to a return

    [DataRow( "while ( true ) { if ( a == 1 ) return 1; return 2.5; }", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "for ( var i = 1; ; i++ ) { if ( i == a ) { if ( i == 1 ) return 1; return 2.5; } }", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "foreach ( var i in new[] { 1, 2 } ) { if ( i == a && i == 1 ) return i; } return 2.5;", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "try { if ( a == 1 ) return 1; throw new Exception(); } catch { return 2.5; }", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "using ( var m = new System.IO.MemoryStream() ) { if ( a == 1 ) return 1; return 2.5; }", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "using var m = new System.IO.MemoryStream(); if ( a == 1 ) return 1; return 2.5;", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "if ( a == 1 ) return 1; if ( a == 2 ) return 2.5; throw new Exception();", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "object o = a; if ( o is int n && n == 1 ) return n; return n + 0.5;", "Double", "1 Double, 2.5 Double" )]
    [DataRow( "var g = () => { if ( a == 1 ) return \"x\"; return null; }; if ( g() == null ) return 2.5; return 1;", "Double", "1 Double, 2.5 Double" )]
    public void Lambda_ShouldFindEveryReturn( string body, string type, string results )
    {
        Check( $"var f = ( int a ) => {{ {body} }}; f;", type, results );
        Check( $"Func<int, object> f = a => {{ {body.Replace( "{ 1; }", "{ return 1; }" )} }}; f;", null, results.Replace( "1 Double", "1 Int32" ) );
        Check( $"var f = ( int a ) => async {{ {body} }}; f;", type, results );
    }

    [TestMethod]
    [DataRow( "if ( X ) return 1; return 2.5;", "1 Double", "2.5 Double" )]
    [DataRow( "if ( X ) return 2.5; 1;", "2.5 Double", "1 Double" )]
    [DataRow( "if ( X ) { return null; } \"a\";", "null", "a String" )]
    public void Script_ShouldHaveTheTypeThatItsReturnsConvertTo( string script, string whenTrue, string whenFalse )
    {
        foreach ( var (test, result) in new[] { ("1 < 2", whenTrue), ("1 > 2", whenFalse) } )
        {
            foreach ( var value in Run( $"{script.Replace( "X", test )}" ) )
                Assert.AreEqual( result, Describe( value ) );
        }
    }

    [TestMethod]
    [DataRow( "new[] { 1, 2 }.Select( a => { BODY } ).ToList();", "1 | 2.5", "List`1[System.Double]" )]
    [DataRow( "new[] { 1, 2 }.Select( a => { BODY } ).ToList();", "null | \"a\"", "List`1[System.String]" )]
    [DataRow( "new[] { 1, 2 }.Select( a => { BODY } ).ToList();", "( byte ) 1 | 2", "List`1[System.Int32]" )]
    [DataRow( "new[] { 1, 2 }.Select( ( int a ) => { BODY } ).ToList();", "1 | 2.5", "List`1[System.Double]" )]
    [DataRow( "new[] { 1, 2 }.Select<int, object>( a => { BODY } ).ToList();", "1 | \"a\"", "List`1[System.Object]" )]
    [DataRow( "new[] { 1, 2 }.Sum( a => { BODY } );", "1 | 2.5", "System.Double" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.IntOrDouble( a => { BODY } );", "1 | 2.5", "double" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.IntOrDouble( a => { BODY } );", "1 | 2L", "double" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.IntOrDouble( a => { BODY } );", "1 | 2", "int" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.ByteOrObject( a => { BODY } );", "1 | 2", "byte" )]
    [DataRow( "Hyperbee.XS.Extensions.Tests.ReturnTypeTests.ByteOrObject( a => { BODY } );", "1 | \"a\"", "object" )]
    public void Call_ShouldTakeTheTypeOfTheReturns( string call, string values, string expected )
    {
        foreach ( var value in Run( call.Replace( "BODY", Returns( values ) ) ) )
            StringAssert.EndsWith( value as string ?? value.GetType().ToString(), expected );
    }

    public static string IntOrDouble( Func<int, int> _ ) => "int";
    public static string IntOrDouble( Func<int, double> _ ) => "double";
    public static string ByteOrObject( Func<int, byte> _ ) => "byte";
    public static string ByteOrObject( Func<int, object> _ ) => "object";

    [TestMethod]

    // ^ is where the error is shown

    [DataRow( "return 1; ^return \"a\";", "Expected System.Int32, found System.String" )]
    [DataRow( "return 2.5; ^return 2.5m;", "Expected System.Double, found System.Decimal" )]
    [DataRow( "return 1; return 2.5; ^return true;", "Expected System.Double, found System.Boolean" )]
    [DataRow( "return new ArgumentException(); ^return new FormatException();", "found System.FormatException" )]
    [DataRow( "return 0; ^return DayOfWeek.Monday;", "found System.DayOfWeek" )]
    [DataRow( "return 1u; ^return 2;", "found System.Int32" )]
    [DataRow( "return 1ul; ^return 2;", "found System.Int32" )]
    [DataRow( "return ( int? ) 1; ^return 2.5;", "found System.Double" )]
    [DataRow( "return ( 1, 2.5 ); ^return ( 2L, 3 );", "found System.ValueTuple" )]
    [DataRow( "^return null; return 1;", "Expected System.Int32, found null" )]
    [DataRow( "return 1; ^return null;", "Expected System.Int32, found null" )]
    [DataRow( "return 1; ^return x => x;", "can't be" )]
    [DataRow( "return ( int b ) => b; ^return ( int b ) => { if ( b == 1 ) return 1; return \"a\"; };", "Expected System.Int32, found System.String" )]
    [DataRow( "return 1; ^return;", "Mismatched return types" )]
    [DataRow( "return; ^return 1;", "Mismatched return types" )]
    public void Returns_ShouldBeRefused_WithoutACommonType( string returns, string message )
    {
        // Each return but the last needs a condition

        var parts = returns.TrimEnd( ';' ).Split( "; ^" ).SelectMany( ( part, i ) => i > 0 ? ["^" + part] : part.Contains( '{' ) ? [part] : part.Split( "; " ) ).ToArray();
        var body = string.Join( " ", parts.Select( ( part, i ) => i < parts.Length - 1 ? $"if ( 1 < 2 ) {part};" : $"{part};" ) );

        foreach ( var script in new[] { $"var f = () => {{ {body} }};", $"async {{ {body} }};", body } )
        {
            var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script.Replace( "^", "" ) ), script );

            StringAssert.Contains( exception.Message, message, script );
            StringAssert.Contains( exception.Message, $"(1 {script.IndexOf( '^' ) + 1})", script );
        }
    }

    [TestMethod]
    [DataRow( "Func<int, int>", "1 | 2.5" )]
    [DataRow( "Func<int, double>", "1 | \"a\"" )]
    [DataRow( "Func<int, byte>", "1 | 300" )]
    [DataRow( "Action<int>", "1 | \"a\"" )]
    public void Lambda_ShouldBeRefused_WhenAReturnDoesNotFitItsDelegate( string type, string values )
    {
        Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( $"{type} f = a => {{ {Returns( values )} }};" ) );
        Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( $"{type} f = ( int a ) => {{ {Returns( values )} }};" ) );
    }

    [TestMethod]
    public void Lambda_ShouldBeRefused_WhenItCanEndWithoutAValue_AndItsReturnsDiffer()
    {
        var exception = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( "var f = ( int a ) => { if ( a == 1 ) return 1; if ( a == 2 ) return 2.5; };" ) );

        StringAssert.Contains( exception.Message, "This can end without a value, but a 'return' gives a 'System.Double'." );
    }

    [TestMethod]
    public void NamesOfATuple_ShouldStay_WhenTheReturnsDiffer()
    {
        foreach ( var value in Run( "var f = ( int a ) => { if ( a == 1 ) return ( x: 1, y: 2 ); return ( x: 1L, y: 2.5 ); }; f( 1 ).y + f( 2 ).y;" ) )
            Assert.AreEqual( 4.5, value );
    }

    [TestMethod]
    public void Lambda_ShouldConvertItsReturns_WithAnInterruptAndADebugger()
    {
        const string script = "var f = ( int a ) => { if ( a == 1 ) return 1; return 2.5; }; Func<int, object> g = a => { if ( a == 1 ) return 1; return \"a\"; }; f( 1 ) + \" \" + f( 2 ) + \" \" + g( 1 ) + \" \" + g( 2 );";

        var interruptible = Xs.Compile<Func<CancellationToken, string>>( script, ["token"], new XsCompileOptions { Interruptible = true } );
        Assert.AreEqual( "1 2.5 1 a", interruptible( CancellationToken.None ) );

        var debugged = Xs.Parse( script, new XsDebugger { BreakMode = BreakMode.Statements, Handler = _ => { } } );
        Assert.AreEqual( "1 2.5 1 a", Lambda<Func<string>>( debugged ).Compile()() );
    }

    // if ( a == 1 ) return x; if ( a == 2 ) return y; return z;

    private static string Returns( string values ) => Write( values, ( value, i, isLast ) => isLast ? $"return {value};" : $"if ( a == {i} ) return {value};" );

    private static string AsElse( string values ) => Write( values, ( value, i, isLast ) => isLast ? $"return {value};" : $"if ( a == {i} ) return {value}; else" );

    private static string AsSwitch( string values ) =>
        $"switch ( a ) {{ {Write( values, ( value, i, isLast ) => isLast ? $"default: return {value};" : $"case {i}: return {value};" )} }}";

    private static string InBlocks( string values ) =>
        Write( values, ( value, i, isLast ) => isLast ? $"{{ var b = 1; return {value}; }}" : $"if ( a == {i} ) {{ var b = 1; return {value}; }}" );

    private static string Write( string values, Func<string, int, bool, string> write )
    {
        var parts = values.Split( " | " );
        return string.Join( " ", parts.Select( ( part, i ) => write( part, i + 1, i == parts.Length - 1 ) ) );
    }

    private static void Check( string script, string type, string results )
    {
        var expected = results.Replace( "), (", ")#(" ).Split( ", " ).Length;
        var count = results.StartsWith( '(' ) ? 2 : expected;

        foreach ( var value in Run( script ) )
        {
            var function = (Delegate) value;
            var returned = function.GetType().GetMethod( "Invoke" )!.ReturnType;
            var values = Enumerable.Range( 1, count ).Select( a => function.DynamicInvoke( a ) ).ToArray();

            if ( typeof( Task ).IsAssignableFrom( returned ) )
            {
                returned = returned.GetGenericArguments()[0];
                values = [.. values.Select( task => ((dynamic) task).GetAwaiter().GetResult() )];
            }

            if ( type != null )
                Assert.AreEqual( type, returned.Name, script );

            Assert.AreEqual( results, string.Join( ", ", values.Select( Describe ) ), script );
        }
    }

    // The value of a script from each compiler, and again from the script that ToXS() writes

    private static IEnumerable<object> Run( string script )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );
        Expression again;

        try
        {
            again = Xs.Parse( text );
        }
        catch ( SyntaxException ex )
        {
            throw new AssertFailedException( $"{script}\n{text}\n{ex.Message}" );
        }

        foreach ( var parsed in new[] { tree, again } )
        {
            var lambda = Lambda<Func<object>>( Convert( parsed, typeof( object ) ) );

            yield return HyperbeeCompiler.Compile( lambda )();
            yield return lambda.Compile()();
            yield return lambda.Compile( preferInterpretation: true )();
        }
    }

    private static string Describe( object value ) => value switch
    {
        null => "null",
        IFormattable or string => $"{(value as IFormattable)?.ToString( null, CultureInfo.InvariantCulture ) ?? value} {value.GetType().Name}",
        System.Runtime.CompilerServices.ITuple => FormattableString.Invariant( $"{value}" ) + " " + value.GetType().Name,
        _ => value.GetType().Name
    };
}
