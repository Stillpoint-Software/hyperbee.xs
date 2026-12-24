using Hyperbee.XS.Core;
using Parlot.Fluent;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS.Extensions.Tests;

// What can never run, or would be ignored, is refused at the place where it stands.

[TestClass]
public class RefusedCodeTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    // "^" marks the place that the error has to show, and is not part of the script

    [TestMethod]
    // A type that can't be thrown
    [DataRow( "try { 1; } catch ( ^int x ) { 2; }", "'System.Int32' is not an exception" )]
    [DataRow( "try { 1; } catch ( ^int ) { 2; }", "'System.Int32' is not an exception" )]
    [DataRow( "try { 1; } catch ( ^string ) { 2; }", "'System.String' is not an exception" )]
    [DataRow( "try { 1; } catch ( ^object o ) { 2; }", "'System.Object' is not an exception" )]
    [DataRow( "try { 1; } catch ( ^string s ) when ( s.Length > 1 ) { 2; }", "'System.String' is not an exception" )]
    [DataRow( "try { 1; } catch ( ^int ) when ( true ) { 2; }", "'System.Int32' is not an exception" )]
    [DataRow( "try { 1; } catch ( ^IDisposable d ) { 2; }", "'System.IDisposable' is not an exception" )]
    [DataRow( "try { 1; } catch ( ^List<Exception> l ) { 2; }", "is not an exception" )]
    [DataRow( "try { 1; } catch ( ArgumentException ) { 2; } catch (\n  ^int x ) { 3; }", "'System.Int32' is not an exception" )]
    [DataRow( "async { try { 1; } catch ( ^int x ) { 2; } };", "'System.Int32' is not an exception" )]
    [DataRow( "enumerable { try { 1; } catch ( ^int x ) { 2; } yield 1; };", "'System.Int32' is not an exception" )]
    // A catch after one that takes the same exceptions
    [DataRow( "try { 1; } catch ( Exception ) { 2; } ^catch ( ArgumentException ) { 3; }", "This catch never runs" )]
    [DataRow( "try { 1; } catch { 2; } ^catch ( ArgumentException ) { 3; }", "This catch never runs" )]
    [DataRow( "try { 1; } catch { 2; } ^catch { 3; }", "This catch never runs" )]
    [DataRow( "try { 1; } catch ( ArgumentException ) { 2; } ^catch ( ArgumentException e ) when ( e.Message == \"a\" ) { 3; }", "This catch never runs" )]
    [DataRow( "try { 1; } catch ( ArgumentException ) { 2; } catch ( InvalidOperationException ) { 3; }\n^catch ( ArgumentNullException ) { 4; }", "This catch never runs" )]
    [DataRow( "try ^{ 1; }", "A try needs a catch or a finally" )]
    // A value that an earlier case takes
    [DataRow( "switch ( 1 ) { case 1: 5; break; ^case 1: 6; break; }", "This case never runs" )]
    [DataRow( "switch ( 1 ) { case 1: ^case 1: 6; break; }", "This case never runs" )]
    [DataRow( "switch ( 1L ) { case 1: 5; break; ^case 1L: 6; break; }", "This case never runs" )]
    [DataRow( "switch ( 2 ) { case 1 + 1: 5; break; ^case 2: 6; break; }", "This case never runs" )]
    [DataRow( "switch ( -1 ) { case -1: 5; break; ^case -1: 6; break; }", "This case never runs" )]
    [DataRow( "switch ( \"a\" ) { case \"a\": 5; break; case \"b\": 6; break; ^case \"a\": 7; break; }", "This case never runs" )]
    [DataRow( "switch ( DayOfWeek.Friday ) { case DayOfWeek.Friday: 5; break; ^case DayOfWeek.Friday: 6; break; }", "This case never runs" )]
    [DataRow( "string s = null; switch ( s ) { case null: 5; break; ^case null: 6; break; }", "This case never runs" )]
    [DataRow( "switch ( 1 ) { case 1 or 2: 5; break; ^case 2: 6; break; }", "This case never runs" )]
    [DataRow( "switch ( 1 ) { case 1: 5; break; case 2: 6; break; ^case 1 or 2: 7; break; }", "This case never runs" )]
    [DataRow( "switch ( 1 ) { case var x: 5; break; ^case 2: 6; break; }", "This case never runs" )]
    [DataRow( "object o = \"a\"; switch ( o ) { case string s: 5; break; ^case string t: 6; break; }", "This case never runs" )]
    [DataRow( "object o = \"a\"; switch ( o ) { case Exception s: 5; break; ^case ArgumentException t: 6; break; }", "This case never runs" )]
    [DataRow( "object o = \"a\"; switch ( o ) { case string s: 5; break; ^case \"a\": 6; break; }", "This case never runs" )]
    [DataRow( "1 switch { 1 => 1, ^1 => 3, _ => 4 };", "This case never runs" )]
    [DataRow( "1 switch { _ => 1, ^2 => 3 };", "This case never runs" )]
    [DataRow( "1 switch { _ => 1, ^_ => 3 };", "This case never runs" )]
    [DataRow( "1 switch { var x => x, ^_ => 3 };", "This case never runs" )]
    [DataRow( "object o = 1; o switch { string => 1, ^string { Length: 1 } => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "1 switch { 1 => 1,\n  ^1 when true => 3, _ => 4 };", "This case never runs" )]
    [DataRow( "object o = 1; o switch { { } => 1, ^string => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "1 switch { { } => 1, ^_ => 3 };", "This case never runs" )]
    [DataRow( "typeof( string ) switch { object => 1, ^string => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { > 1 => 1, ^> 5 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { >= 1 => 1, ^> 1 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { > 1 => 1, ^>= 2 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { < 10 => 1, ^<= 9 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { <= 10 => 1, ^10 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5L switch { > 1 => 1, ^7 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { not 5 => 1, ^not 5 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { > 1 and < 9 => 1, ^> 3 and < 5 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "switch ( 5 ) { case > 1: 1; break; ^case 3: 2; break; }", "This case never runs" )]
    [DataRow( "switch ( 'a' ) { ^case 97: 1; break; }", "can't be compared" )]
    [DataRow( "5 switch { >= 5 => 1, ^5 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { not > 5 => 1, ^not > 1 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "const int k = 5; 5 switch { k => 1, ^k => 2, _ => 3 };", "This case never runs" )]
    // Jumps into a value, and out of what only looks like ordinary code
    [DataRow( "goto ^a; var x = { a: 5; }; 7;", "can't enter a value" )]
    [DataRow( "var x = 0; goto ^a; x = { a: 5; }; 7;", "can't enter a value" )]
    [DataRow( "goto ^a; { a: 5; } + 1; 7;", "can't enter a value" )]
    [DataRow( "goto ^a; Math.Abs( { a: 5; } ); 7;", "can't enter a value" )]
    [DataRow( "goto ^a; var r = if ( true ) { a: 5; } else { 6; }; 7;", "can't enter a value" )]
    [DataRow( "goto ^a; throw { a: new Exception(); };", "can't enter a value" )]
    [DataRow( "goto ^a; for ( var i = 0; i < { a: 5; }; i++ ) { 1; } 7;", "can't enter a value" )]
    [DataRow( "Func<int> f = () => { goto ^a; Math.Abs( { a: 5; } ); 7; }; f();", "can't enter a value" )]
    [DataRow( "async { goto ^a; await Task.Delay( 1 ); var x = 1 + { a: 5; }; 7; };", "can't enter a value" )]
    [DataRow( "async { goto ^a; var x = { a: 5; } + await Task.FromResult( 1 ); 7; };", "can't enter a value" )]
    [DataRow( "enumerable { goto ^a; var x = { a: 5; }; yield 7; };", "can't enter a value" )]
    [DataRow( "async { try { await Task.Delay( 1 ); } finally { try { 1; } finally { goto ^e; } } e: 7; };", "can't leave a finally" )]
    [DataRow( "async { while ( true ) { try { 1; } finally { ^break; } } await Task.Delay( 1 ); 7; };", "can't leave a finally" )]
    [DataRow( "async { try { 1; } finally { ^return 5; } await Task.Delay( 1 ); 7; };", "can't leave a finally" )]
    [DataRow( "async { try { enumerable { yield 1; }.Sum(); } finally { goto ^e; } e: 7; };", "can't leave a finally" )]
    [DataRow( "async { try { Func<Task<int>> f = () => async { await Task.Delay( 1 ); 1; }; } finally { goto ^e; } e: 7; };", "can't leave a finally" )]
    [DataRow( "async { goto ^a; try { 1; } catch { a: 5; } await Task.Delay( 1 ); 7; };", "can't enter a catch" )]
    [DataRow( "try { 1; } catch when ( { goto ^e; true; } ) { 1; } e: 7;", "can't leave the condition of a catch" )]
    [DataRow( "while ( true ) { try { 1; } catch when ( { ^break; true; } ) { 1; } }", "can't leave the condition of a catch" )]
    [DataRow( "try { 1; } catch when ( { ^return 5; true; } ) { 1; } 7;", "can't leave the condition of a catch" )]
    [DataRow( "goto ^a; try { 1; } catch when ( { a: true; } ) { 1; } 7;", "can't enter the condition of a catch" )]
    // Cases that the ones before take together
    [DataRow( "true switch { true => 1, false => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "bool? b = true; b switch { true => 1, false => 2, null => 4, ^_ => 3 };", "This case never runs" )]
    [DataRow( "int? n = 5; n switch { int => 1, null => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { > 5 => 1, 5 => 4, < 5 => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "5 switch { > 5 => 1, < 6 => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "5m switch { > 5 => 1, <= 5 => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "'b' switch { < 'c' => 1, >= 'c' => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "((byte) 5) switch { >= 0 => 1, ^_ => 2 };", "This case never runs" )]
    [DataRow( "5 switch { 5 or 6 => 1, 7 => 2, ^>= 5 and <= 7 => 3, _ => 4 };", "This case never runs" )]
    [DataRow( "\"a\" switch { null => 1, { } => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "\"a\" switch { \"a\" => 1, not \"a\" => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "object o = 5; o switch { string => 1, not string => 2, ^_ => 3 };", "This case never runs" )]
    [DataRow( "switch ( true ) { case true: 1; break; case false: 2; break; ^case var x: 3; break; }", "This case never runs" )]
    [DataRow( "const int k = 5; 5 switch { k => 1, ^5 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "const int k = 5; const int m = k + 1; 6 switch { m => 1, ^6 => 2, _ => 3 };", "This case never runs" )]
    // Formats that the type of the value does not have
    [DataRow( "$\"a{5:^Q}\";", "has no format 'Q'" )]
    [DataRow( "$\"{5,3:^Q}\";", "has no format 'Q'" )]
    [DataRow( "$\"{5.5:^D2}\";", "has no format 'D2'" )]
    [DataRow( "$\"{DayOfWeek.Monday:^Q}\";", "has no format 'Q'" )]
    [DataRow( "int? n = 5; $\"{n:^Q}\";", "has no format 'Q'" )]
    [DataRow( "$\"{5:^N1000000000}\";", "has no format 'N1000000000'" )]
    [DataRow( "$\"{DateTime.Now:^%}\";", "has no format '%'" )]
    [DataRow( "`{5:^Q}`;", "has no format 'Q'" )]
    // A mistake with an operator is at the operator, and one with an assignment at its target
    [DataRow( "1 + 2 ^- \"a\";", "Subtract is not defined" )]
    [DataRow( "1 + 2 ^* true;", "Multiply is not defined" )]
    [DataRow( "(1 ^+ true) * 3;", "Add is not defined" )]
    [DataRow( "1 == 1 ^&& 5;", "AndAlso is not defined" )]
    [DataRow( "1 + ^!5;", "'!' needs a bool" )]
    [DataRow( "2 ^** \"a\";", "No coercion operator" )]
    [DataRow( "5 ^?? 6;", "" )]
    [DataRow( "var a = 1; var b = 2; a = ^b = \"x\";", "cannot be used for assignment" )]
    [DataRow( "var x = 5;  ^x += \"a\";", "AddAssign is not defined" )]
    // What is missing
    [DataRow( "^y = 5;", "The name 'y' does not exist." )]
    [DataRow( "1 + ^y;", "The name 'y' does not exist." )]
    [DataRow( "var x = ^y + 1;", "The name 'y' does not exist." )]
    [DataRow( "Math.Abs( ^y );", "The name 'y' does not exist." )]
    [DataRow( "\"a\".Substring( 1 + ^y );", "The name 'y' does not exist." )]
    [DataRow( "return ^y;", "The name 'y' does not exist." )]
    [DataRow( "throw ^y;", "The name 'y' does not exist." )]
    [DataRow( "if ( ^y ) { 1; }", "The name 'y' does not exist." )]
    [DataRow( "if ( true ) 1; else ^y;", "The name 'y' does not exist." )]
    [DataRow( "while ( true ) ^y;", "The name 'y' does not exist." )]
    [DataRow( "for ( var i = 0; i < ^n; i++ ) { }", "The name 'n' does not exist." )]
    [DataRow( "foreach ( var i in ^items ) { }", "The name 'items' does not exist." )]
    [DataRow( "async { await ^y; };", "The name 'y' does not exist." )]
    [DataRow( "$\"a{^y}\";", "The name 'y' does not exist." )]
    [DataRow( "5 switch { ^y => 1 };", "The name 'y' does not exist." )]
    [DataRow( "5 is ^Foo;", "The name 'Foo' does not exist." )]
    [DataRow( "5 as ^Foo;", "The name 'Foo' does not exist." )]
    [DataRow( "^x.y;", "The name 'x.y' does not exist." )]
    [DataRow( "^System.Foo.Bar();", "The name 'System.Foo.Bar' does not exist." )]
    [DataRow( "^Foo x = 5;", "The name 'Foo' does not exist." )]
    [DataRow( "^Func<int, Foo> f = null;", "The name 'Func<int, Foo>' does not exist." )]
    [DataRow( "new ^Foo();", "The type 'Foo' does not exist." )]
    [DataRow( "new ^List<Foo>();", "The type 'List<Foo>' does not exist." )]
    [DataRow( "typeof( ^Foo );", "The type 'Foo' does not exist." )]
    [DataRow( "try { 1; } catch ( ^Foo e ) { 2; }", "The type 'Foo' does not exist." )]
    [DataRow( "1 ^+ ;", "The operator '+' needs a value after it." )]
    [DataRow( "var x = 5; x ^= ;", "The operator '=' needs a value after it." )]
    [DataRow( "Math.Abs^( 1, );", "The arguments of 'Abs' are not valid." )]
    [DataRow( "var x^;", "expected '='" )]
    [DataRow( "if^ 5 { 1; }", "expected '('" )]
    [DataRow( "if ( true^ { 1; }", "expected ')'" )]
    [DataRow( "goto^ 5;", "expected 'goto label;'" )]
    [DataRow( "var^ 5 = 1;", "expected 'var name = value;'" )]
    [DataRow( "for^ ( var i = 0; i < 5; i++ { }", "expected 'for (" )]
    [DataRow( "foreach^ ( x in new int[0] ) { 1; }", "expected 'foreach (" )]
    [DataRow( "^)", "Invalid syntax at ')'." )]
    [DataRow( "^\"abc", "no closing quote" )]
    // Jumps that can't go there
    [DataRow( "async { goto ^x; enumerable { x: yield 1; }; 5; };", "can't enter an enumerable" )]
    [DataRow( "^break /* breaks, xbreak */;", "outside of a loop or switch" )]
    [DataRow( "goto ^x; try { x: 5; } catch { 1; }", "can't enter a try" )]
    [DataRow( "goto ^x; try { 1; } catch { x: 5; }", "can't enter a catch" )]
    [DataRow( "goto ^x; try { 1; } finally { x: 5; }", "can't enter a finally" )]
    [DataRow( "try { goto ^x; } catch { x: 5; }", "can't enter a catch" )]
    [DataRow( "try { 1; } finally { goto ^x; } x: 5;", "can't leave a finally" )]
    [DataRow( "try { 1; } finally { ^return 5; } 6;", "can't leave a finally" )]
    [DataRow( "while ( true ) { try { 1; } finally { ^break; } }", "can't leave a finally" )]
    [DataRow( "while ( true ) { try { 1; } finally { ^continue; } }", "can't leave a finally" )]
    [DataRow( "goto ^x; using ( var m = new System.IO.MemoryStream() ) { x: 5; }", "can't enter a try, a using" )]
    [DataRow( "goto ^x; using var m = new System.IO.MemoryStream(); x: 7;", "can't enter a try, a using" )]
    [DataRow( "goto ^x; foreach ( var i in new[] { 1 } ) { x: 5; }", "a foreach" )]
    [DataRow( "goto ^x; enumerable { x: yield 1; };", "can't enter an enumerable" )]
    [DataRow( "x: 1; enumerable { goto ^x; yield 1; };", "can't leave an enumerable" )]
    [DataRow( "async { goto ^x; try { await Task.Delay( 1 ); x: 5; } catch { 1; } 6; };", "can't enter a try" )]
    // Out of place
    [DataRow( "^yield 1;", "'yield' needs an enumerable block" )]
    [DataRow( "async { ^yield 1; };", "'yield' needs an enumerable block" )]
    [DataRow( "enumerable { var f = ( int x ) => { ^yield x; }; yield 1; };", "'yield' needs an enumerable block" )]
    [DataRow( "enumerable { var f = () => { ^break; }; yield 1; };", "Invalid use of 'break'" )]
    [DataRow( "^throw;", "'throw;' needs a catch around it" )]
    [DataRow( "try { ^throw; } catch { 1; }", "'throw;' needs a catch around it" )]
    [DataRow( "try { 1; } catch { var f = () => { ^throw; }; }", "'throw;' needs a catch around it" )]
    [DataRow( "try { 1; } catch { 2; } finally { ^throw; }", "'throw;' needs a catch around it" )]
    [DataRow( "var x = 0; var y = 0; x = { goto ^a; y = { a: 5; }; 1; };", "A jump can't enter a value" )]
    [DataRow( "var r = { goto ^a; 1; } + { a: 5; };", "A jump can't enter a value" )]
    [DataRow( "var r = Math.Max( { goto ^a; 1; }, { a: 5; } );", "A jump can't enter a value" )]
    [DataRow( "var r = Math.Max( { goto ^a; 1; }, Math.Abs( { a: 5; } ) );", "A jump can't enter a value" )]
    [DataRow( "var r = Math.Max( Math.Abs( { goto ^a; 1; } ), { a: 5; } );", "A jump can't enter a value" )]
    [DataRow( "var r = Math.Max( { a: 5; }, { goto ^a; 1; } );", "A jump can't enter a value" )]
    [DataRow( "async { goto ^a; var x = { a: enumerable { yield 1; }.First(); }; await Task.Delay( 1 ); x; };", "A jump can't enter a value" )]
    [DataRow( "async { goto ^a; var x = { a: Func<Task<int>> f = () => async { await Task.Delay( 1 ); 1; }; 5; }; await Task.Delay( 1 ); x; };", "A jump can't enter a value" )]
    [DataRow( "9 switch { < 7 => 1, > 7 => 2, ^not 7 => 3, _ => 4 };", "This case never runs" )]
    [DataRow( "9 switch { not 5 => 1, ^7 => 2, _ => 3 };", "This case never runs" )]
    [DataRow( "var o = Light.Red; $\"{o:^Q}\";", "has no format 'Q'" )]
    [DataRow( "switch ( 5 ) { case 5: 2; default: 1; ^default: 3; }", "one 'default', and it has to be the last part" )]
    [DataRow( "switch ( 5 ) { default: 1; ^case 5: 2; }", "one 'default', and it has to be the last part" )]
    [DataRow( "switch ( 5 ) { default: ^default: 3; }", "one 'default', and it has to be the last part" )]
    [DataRow( "default^: 5;", "" )]
    [DataRow( "goto ^default; 5;", "" )]
    [DataRow( "if^: 5;", "" )]
    [DataRow( "true^: 5;", "" )]
    [DataRow( "^new int[2] { 1 };", "The size of the array is 2, but the number of its values is 1" )]
    [DataRow( "^new int[1] { 1, 2 };", "size of the array is 1" )]
    [DataRow( "const int n = 3; ^new int[n] { 1, 2 };", "size of the array is 3" )]
    [DataRow( "var n = 2; ^new int[n] { 1, 2 };", "has to be a constant" )]
    [DataRow( "^new int[2, 2] { 1 };", "more than one dimension" )]
    [DataRow( "var x = new ^NoSuch();", "The type 'NoSuch' does not exist" )]
    [DataRow( "var x = new ^List<NoSuch>();", "The type 'List<NoSuch>' does not exist" )]
    [DataRow( "int x = new ^NoSuch();", "The type 'NoSuch' does not exist" )]
    [DataRow( "var x = 1 + new ^NoSuch();", "The type 'NoSuch' does not exist" )]
    [DataRow( "return new ^NoSuch();", "The type 'NoSuch' does not exist" )]
    [DataRow( "var x = ^'ab';", "Single quotes hold one character" )]
    [DataRow( "var x = ^'';", "Single quotes hold one character" )]
    [DataRow( "^'ab';", "Single quotes hold one character" )]
    [DataRow( "Math.Abs( ^'ab' );", "Single quotes hold one character" )]
    [DataRow( "var x = \"^\\q\";", "is not an escape" )]
    [DataRow( "\"a^\\z b\";", "is not an escape" )]
    [DataRow( "'^\\q';", "is not an escape" )]
    [DataRow( "\"^\\u12\";", "is not an escape" )]
    [DataRow( "\"^\\u004G\";", "is not an escape" )]
    [DataRow( "\"^\\xG\";", "is not an escape" )]
    [DataRow( "return \"^\\q\";", "is not an escape" )]
    [DataRow( "1 + \"^\\q\";", "is not an escape" )]
    [DataRow( "`^\\d+`;", "is not an escape" )]
    [DataRow( "`a {1} ^\\q`;", "is not an escape" )]
    [DataRow( "$\"^\\d\";", "is not an escape" )]
    [DataRow( "`^\\u12`;", "is not an escape" )]
    [DataRow( "var x = ^\"a;", "has no closing quote" )]
    [DataRow( "^\"a\\\";", "has no closing quote" )]
    [DataRow( "^'a;", "has no closing quote" )]
    [DataRow( "var x = ^\"a\\u0041;", "has no closing quote" )]
    [DataRow( "goto ^nowhere;", "The label 'nowhere' does not exist" )]
    [DataRow( "1;\nif ( true ) { goto ^nowhere; }", "The label 'nowhere' does not exist" )]
    [DataRow( "here: 1; var f = () => { goto ^here; };", "The label 'here' does not exist" )]
    [DataRow( "async { goto ^here; }; here: 1;", "The label 'here' does not exist" )]
    [DataRow( "here: 1; ^here: 2;", "The label 'here' is already declared" )]
    // A name twice
    [DataRow( "int a, ^a;", "The name 'a' is already declared" )]
    [DataRow( "int a = 1, b = a, ^a = 2;", "The name 'a' is already declared" )]
    [DataRow( "var a = 1;\nvar ^a = a + 1;", "The name 'a' is already declared" )]
    [DataRow( "var a = 1; int ^a = 2;", "The name 'a' is already declared" )]
    [DataRow( "const int a = 1, ^a = 2;", "The name 'a' is already declared" )]
    [DataRow( "var f = ( int a, int ^a ) => a;", "The name 'a' is already declared" )]
    [DataRow( "Func<int, int, int> f = ( a, ^a ) => a;", "The name 'a' is already declared" )]
    [DataRow( "var a = 1; int.TryParse( \"1\", out var ^a );", "The name 'a' is already declared" )]
    [DataRow( "var a = 1; object o = 1; o is int ^a;", "The name 'a' is already declared" )]
    [DataRow( "var a = 1; using var ^a = new System.IO.MemoryStream();", "The name 'a' is already declared" )]
    // A condition that is not true or false
    [DataRow( "var x = 5; for ( ; ^x; ) { }", "A condition needs a 'bool', but this is a 'System.Int32'" )]
    [DataRow( "for ( var i = 0; ^i + 1; i++ ) { }", "A condition needs a 'bool'" )]
    [DataRow( "var x = 5; while ( ^x ) { }", "A condition needs a 'bool'" )]
    [DataRow( "var x = 5; do { } while ( ^x );", "A condition needs a 'bool'" )]
    [DataRow( "var x = 5; if ( ^x ) { 1; }", "A condition needs a 'bool'" )]
    [DataRow( "if ( ^\"a\" ) { 1; } else { 2; }", "but this is a 'System.String'" )]
    [DataRow( "bool? x = true; if ( ^x ) { 1; }", "A condition needs a 'bool'" )]
    [DataRow( "var x = 5; x ^? 1 : 2;", "A condition needs a 'bool'" )]
    // What .NET refuses
    [DataRow( "^5 = 6;", "must be writeable" )]
    [DataRow( "1;\n  ^5 = 6;", "must be writeable" )]
    [DataRow( "^\"a\" = \"b\";", "must be writeable" )]
    [DataRow( "^Math.PI = 3;", "" )]
    [DataRow( "^\"abc\".Length = 5;", "" )]
    [DataRow( "var x = 5; x.^Foo;", "'Foo' not found" )]
    [DataRow( "var x = 5; x\n  .^Foo( 1 );", "'Foo'" )]
    [DataRow( "1 + 2 * \"abc\".^Nope;", "'Nope' not found" )]
    [DataRow( "Math.^Abs;", "Abs" )]
    [DataRow( "Math.^Abs( \"a\" );", "Abs" )]
    [DataRow( "\"a\" ^as List<int>;", "" )]
    [DataRow( "\"a\" ^- 1;", "" )]
    [DataRow( "Math.Abs( \"a\" ^- 1 );", "" )]
    [DataRow( "^break;", "outside of a loop or switch" )]
    [DataRow( "if ( true ) { ^continue; }", "outside of a loop" )]
    [DataRow( "^throw \"a\";", "Expected an exception type" )]
    [DataRow( "^foreach ( var x in 5 ) { x; }", "is not a collection" )]
    [DataRow( "1; ^using ( var x = 5 ) { x; }", "" )]
    [DataRow( "switch ( 1 ) { ^case \"a\": 5; break; }", "can't be compared" )]
    [DataRow( "enumerable { ^return 5; yield 1; };", "can't have a 'return'" )]
    [DataRow( "if ( true ) { return 1; }\n^\"a\";", "Mismatched return types" )]
    [DataRow( "var f = () => { if ( true ) { return 1; } ^return \"a\"; };", "Mismatched return types" )]
    [DataRow( "^new List<int>( \"a\", 1 );", "constructor" )]
    [DataRow( "^new List<int> { \"a\" };", "Add" )]
    // Too large
    [DataRow( "^1e999;", "The number 1e999 is too large" )]
    [DataRow( "1 + ^1e999;", "The number 1e999 is too large" )]
    [DataRow( "^1e40F;", "The number 1e40 is too large" )]
    [DataRow( "^1e999D;", "too large" )]
    [DataRow( "^99999999999999999999999999999999M;", "too large" )]
    [DataRow( "^99999999999999999999;", "too large" )]
    [DataRow( "debug( ^5 ); 5;", "A condition needs a 'bool'" )]
    // await in a condition of a catch
    [DataRow( "async { try { 1; } catch when ( ^await Task.FromResult( true ) ) { 5; } };", "'await' can't be used in the condition of a catch" )]
    [DataRow( "async { try { 1; } catch ( Exception e ) when ( e.Message == \"a\" && ^await Task.FromResult( true ) ) { 5; } };", "'await' can't be used in the condition of a catch" )]
    public void Script_ShouldBeRefused_AtTheMistake( string marked, string message )
    {
        var offset = marked.IndexOf( '^' );
        var script = marked.Remove( offset, 1 );
        var before = marked[..offset];

        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script ), script );

        Assert.Contains( message, error.Message );
        Assert.AreEqual( offset, error.Offset, $"The place in: {marked}" );
        Assert.AreEqual( before.Count( c => c == '\n' ) + 1, error.Line );
        Assert.AreEqual( offset - (before.LastIndexOf( '\n' ) + 1) + 1, error.Column );
    }

    [TestMethod]
    [DataRow( "var r = 0; try { throw new ArgumentNullException( \"a\" ); } catch ( ArgumentNullException ) { r = 1; } catch ( ArgumentException ) { r = 2; } catch ( Exception ) { r = 3; } r;", 1 )]
    [DataRow( "var r = 0; try { throw new ArgumentException( \"a\" ); } catch ( ArgumentException ) when ( false ) { r = 1; } catch ( ArgumentException ) { r = 2; } catch { r = 3; } r;", 2 )]
    [DataRow( "var r = 0; try { throw new SpecialHostException( \"ab\" ); } catch ( HostException e ) { r = e.Message.Length; } r;", 2 )]
    [DataRow( "var r = 0; try { throw new SpecialHostException( \"ab\" ); } catch ( SpecialHostException e ) when ( e.Message == \"ab\" ) { r = 5; } catch ( HostException ) { r = 6; } r;", 5 )]
    [DataRow( "var r = 0; try { try { throw new Exception( \"a\" ); } catch { if ( true ) { throw; } } } catch { r = 5; } r;", 5 )]
    [DataRow( "switch ( 2 ) { case 1: case 2: 5; break; default: 6; break; } 7;", 7 )]
    [DataRow( "var r = 0; switch ( 3 ) { case 1: r = 1; break; case 2: r = 2; break; case 1 + 2: r = 3; break; } r;", 3 )]
    [DataRow( "object o = 1; o switch { int n when n > 5 => 1, int => 2, _ => 3 };", 2 )]
    [DataRow( "object o = 1L; o switch { 1 => 1, 1L => 2, _ => 3 };", 2 )]
    [DataRow( "object o = \"ab\"; o switch { string { Length: 1 } => 1, string => 2, _ => 3 };", 2 )]
    [DataRow( "object o = null; o switch { string s => 1, null => 2, _ => 3 };", 2 )]
    [DataRow( "string s = null; s switch { string t => 1, _ => 2 };", 2 )]
    [DataRow( "string s = null; s switch { { } => 1, null => 2 };", 2 )]
    [DataRow( "var a = 5; var b = 6; 6 switch { > 7 => 1, > 5 => 2, _ => 3 };", 2 )]
    [DataRow( "enumerable { if ( true ) { foreach ( var x in new[] { 1, 2 } ) { yield x; } } }.Sum();", 3 )]
    [DataRow( "enumerable { yield 1; break; }.Sum();", 1 )]
    [DataRow( "(int) enumerable { yield 1L; yield 2; }.Sum();", 3 )]
    [DataRow( "enumerable { yield \"a\"; yield null; }.Count();", 2 )]
    [DataRow( "var f = () => { return enumerable { yield 1; yield 2; }; }; f().Sum();", 3 )]
    [DataRow( "enumerable { var f = () => { return 5; }; yield f(); }.Sum();", 5 )]
    [DataRow( "enumerable { foreach ( var x in enumerable { yield \"a\"; } ) { yield x.Length; } yield 2; }.Sum();", 3 )]
    [DataRow( "$\"{5,3}\".Length;", 3 )]
    [DataRow( "$\"{\"a\",3}\".Length;", 3 )]
    [DataRow( "`{{ \"k\": 1 }}`.Length;", 10 )]
    [DataRow( "$\"{5, -4:N1}\".Length;", 4 )]
    [DataRow( "var r = 0; switch ( typeof( string ) ) { case object: r = 1; break; case string: r = 2; break; } r;", 2 )]
    [DataRow( "5 switch { > 7 => 1, >= 7 => 2, 5 => 3, > 4 => 4, not 5 => 5 };", 3 )]
    [DataRow( "5 switch { > 1 and < 5 => 1, > 1 => 2, _ => 3 };", 2 )]
    [DataRow( "double.NaN switch { < 5.0 => 1, double.NaN => 2, _ => 3 };", 2 )]
    [DataRow( "object o = 5L; o switch { > 1 => 1, 5L => 2, _ => 3 };", 2 )]
    [DataRow( "( { goto a; a: 5; } ) + 1;", 6 )]
    [DataRow( "goto a; true ? { a: 5; } : 6; 7;", 7 )]
    [DataRow( "goto a; if ( { a: true; } ) { 1; } 7;", 7 )]
    [DataRow( "goto a; return { a: 7; };", 7 )]
    [DataRow( "goto a; loop { a: break; } 7;", 7 )]
    [DataRow( "goto a; for ( var i = 0; i < 2; i++ ) { a: 5; } 7;", 7 )]
    [DataRow( "goto a; while ( { a: false; } ) { 1; } 7;", 7 )]
    [DataRow( "goto a; switch ( { a: 5; } ) { case 5: 1; break; } 7;", 7 )]
    [DataRow( "goto a; 5 switch { 5 => { a: 1; }, _ => 2 }; 7;", 7 )]
    [DataRow( "var x = { goto e; 6; }; e: 7;", 7 )]
    [DataRow( "var x = { return 7; 6; }; 5;", 7 )]
    [DataRow( "async { goto a; var x = 1 + { await Task.Delay( 1 ); a: 5; }; 7; }.Result;", 7 )]
    [DataRow( "async { try { async { 1; }.Result; } finally { goto e; } e: 7; }.Result;", 7 )]
    [DataRow( "async { try { enumerable { await Task.Delay( 1 ); yield 1; }.Sum(); } finally { goto e; } e: 7; }.Result;", 7 )]
    [DataRow( "enumerable { yield 7; try { enumerable { yield 1; }.Sum(); } finally { break; } yield 2; }.Sum();", 7 )]
    [DataRow( "async { goto a; try { 1; } catch ( ArgumentException ) { await Task.Delay( 1 ); } catch { a: 5; } 7; }.Result;", 7 )]
    [DataRow( "async { try { try { await Task.Delay( 1 ); } catch { 1; } } finally { goto e; } e: 7; }.Result;", 7 )]
    [DataRow( "async { try { await Task.Delay( 1 ); } finally { return 5; } 7; }.Result;", 5 )]
    [DataRow( "try { throw new Exception(); } catch when ( { goto e; e: true; } ) { 1; } 7;", 7 )]
    [DataRow( "true switch { true when 1 == 2 => 1, false => 2, _ => 7 };", 7 )]
    [DataRow( "bool? b = null; b switch { true => 1, false => 2, _ => 3 };", 3 )]
    [DataRow( "double.NaN switch { > 5 => 1, <= 5 => 2, _ => 3 };", 3 )]
    [DataRow( "5 switch { > 5 => 1, < 5 => 2, _ => 3 };", 3 )]
    [DataRow( "5 switch { > 6 => 1, < 5 => 2, _ => 3 };", 3 )]
    [DataRow( "8 switch { 5 or 6 => 1, 7 => 2, >= 5 and <= 8 => 3, _ => 4 };", 3 )]
    [DataRow( "DayOfWeek.Friday switch { DayOfWeek.Monday => 1, not DayOfWeek.Friday => 2, _ => 3 };", 3 )]
    [DataRow( "object o = 5L; o switch { string => 1, int => 2, _ => 3 };", 3 )]
    [DataRow( "const int k = 5; 6 switch { k => 1, 6 => 2, _ => 3 };", 2 )]
    [DataRow( "$\"{5:0.0000}{5:N1234}{DayOfWeek.Monday:D}\".Length;", 1243 )]
    [DataRow( "$\"{Guid.Empty:N}{new TimeSpan( 1, 2, 3 ):c}{'a':x}\".Length;", 41 )]
    [DataRow( "var x = 5; x = x < 6 ? x = 7 : 1;", 7 )]
    [DataRow( "2 ** 3 ** 1 - 1 - 2 == 5 ? 7 : 1;", 7 )]
    [DataRow( "5 switch { > 5 => 1, 5 => 2, _ => 3 };", 2 )]
    [DataRow( "5 switch { < 5 => 1, 5 => 2, _ => 3 };", 2 )]
    [DataRow( "5 switch { < 5 => 1, <= 5 => 2, _ => 3 };", 2 )]
    [DataRow( "3 switch { not > 1 => 1, not > 5 => 2, _ => 3 };", 2 )]
    [DataRow( "int? n = null; n switch { int => 1, null => 2 };", 2 )]
    [DataRow( "int? n = null; n switch { object => 1, null => 2 };", 2 )]
    [DataRow( "const int k = 5; const int m = 6; 6 switch { k => 1, m => 2, _ => 3 };", 2 )]
    [DataRow( "( { a: 5; } ) + Math.Abs( { b: 1; } );", 6 )]
    [DataRow( "true switch { true => 1, false => 2 };", 1 )]
    [DataRow( "try { goto x; } finally { 1; } x: 5;", 5 )]
    [DataRow( "try { 1; } finally { goto x; 5; x: 6; } 7;", 7 )]
    [DataRow( "while ( true ) { try { 1; } finally { while ( true ) { break; } } break; } 6;", 6 )]
    [DataRow( "while ( true ) { try { break; } catch { break; } finally { 1; } } 6;", 6 )]
    [DataRow( "try { 1; } finally { var f = () => { return 5; }; f(); } 7;", 7 )]
    [DataRow( "again: using ( var m = new System.IO.MemoryStream() ) { if ( m.Length > 0 ) { goto again; } goto x; } x: 7;", 7 )]
    [DataRow( "{ using var m = new System.IO.MemoryStream(); } goto x; 5; x: 7;", 7 )]
    [DataRow( "goto x; try { 1; } catch { 2; } finally { 3; } x: 7;", 7 )]
    [DataRow( "goto x; foreach ( var i in new[] { 1 } ) { i; } x: 7;", 7 )]
    [DataRow( "goto a; while ( true ) { a: break; } 7;", 7 )]
    [DataRow( "async { try { await Task.Delay( 1 ); } finally { return 5; } 6; }.Result;", 5 )]
    [DataRow( "async { while ( true ) { try { await Task.Delay( 1 ); } finally { break; } } 6; }.Result;", 6 )]
    [DataRow( "async { goto x; try { await Task.Delay( 1 ); } catch { x: 5; } 6; }.Result;", 6 )]
    [DataRow( "enumerable { try { yield 1; } finally { goto x; } yield 5; x: yield 2; }.Sum();", 3 )]
    [DataRow( "var i = 0; again: i++; if ( i < 3 ) { goto again; } i;", 3 )]
    [DataRow( "var i = 0; goto end; i = 5; end: i;", 0 )]
    [DataRow( "var f = () => { var i = 0; again: i++; if ( i < 3 ) { goto again; } return i; }; again: f();", 3 )]
    [DataRow( "var a = 1; { var a = 2; } a;", 1 )]
    [DataRow( "Func<int, int, int> f = ( _, _ ) => 1; f( 1, 2 );", 1 )]
    [DataRow( "var r = 0; { int a = 1; r += a; } { int a = 2; r += a; } r;", 3 )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch when ( await Task.FromResult( true ) ) { r = 5; } r;", 5 )]
    [DataRow( "object o = \"ab\"; o switch { { } => 1, _ => 2 };", 1 )]
    [DataRow( "1f switch { > 5f => 1, <= 5f => 2, _ => 3 };", 2 )]
    [DataRow( "1 switch { > 5 and < 3 => 1, _ => 2 };", 2 )]
    [DataRow( "var yy = 1; yy: yy + 6;", 7 )]
    [DataRow( "var yy = 0; yy: yy++; if ( yy < 3 ) goto yy; yy;", 3 )]
    [DataRow( "var yy = 2; yy : yy + 6;", 8 )]
    [DataRow( "var yy = 2; var r = true ? yy : 5; r;", 2 )]
    [DataRow( "var r = 1 + { var i = 0; a: i++; if ( i < 3 ) goto a; i; }; r;", 4 )]
    [DataRow( "goto a; var x = 0; a: 5;", 5 )]
    [DataRow( "const int n = 2; new int[n] { 1, 2 }.Length;", 2 )]
    [DataRow( "new int[2] { 1, 2 }.Length;", 2 )]
    [DataRow( "new int[2][] { new int[1], null }.Length;", 2 )]
    [DataRow( "new int[0] { }.Length;", 0 )]
    [DataRow( "goto when; when: 5;", 5 )]
    [DataRow( "goto json; json: 5;", 5 )]
    [DataRow( "`\\u0041\\x41\\\\d\\`\\\"`.Length;", 6 )]
    [DataRow( "\"\\0\\a\\b\\f\\n\\r\\t\\v\\'\\\"\\\\\\u0041\\x4\".Length;", 13 )]
    [DataRow( "switch ( 5 ) { case 5: 2; default: 3; }", 2 )]
    [DataRow( "switch ( 5 ) { case 5: default( int ); default: 3; }", 0 )]
    [DataRow( "switch ( 5 ) { case 6: 1; default: default( int ); }", 0 )]
    [DataRow( "var defaults = 4; switch ( 5 ) { case 5: defaults; default: 3; }", 4 )]
    [DataRow( "var cases = 4; switch ( 5 ) { case 5: cases; default: 3; }", 4 )]
    [DataRow( "var cases = 4; switch ( 5 ) { case 5: 1; cases++; break; } cases;", 5 )]
    [DataRow( "var cases = 4; switch ( 5 ) { default: cases++; defaults: cases++; } cases;", 6 )]
    [DataRow( "var r = 0; try { throw new Exception( \"a\" ); } catch when ( new[] { 1 }.Any( x => x == 1 ) ) { r = 5; } r;", 5 )]
    public void Script_ShouldStillRun( string script, int expected )
    {
        var tree = Xs.Parse( script );
        var lambda = System.Linq.Expressions.Expression.Lambda<Func<int>>( tree );

        Assert.AreEqual( expected, lambda.Compile()() );
    }

    [TestMethod]
    [DataRow( "goto nowhere;", "7;" )]
    [DataRow( "here: 1;", "7; here: 7;" )]
    [DataRow( "try 1; finally 5 = 6;", "return 7;" )]
    [DataRow( "using var m = new System.IO.MemoryStream();", "goto x; x: 7;" )]
    public void Prompt_ShouldStartOver_WithEachScript( string first, string second )
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );
        var state = new Dictionary<string, object>();

        try
        {
            Xs.ParseWithState( first, scope, state );
        }
        catch ( SyntaxException )
        {
            // Some of these have a mistake
        }

        Assert.AreEqual( 7, Xs.ParseWithState( second, scope, state ).InvokeWithState( scope ) );
    }

    [TestMethod]
    [DataRow( typeof( ObjectDisposedException ), false )]
    [DataRow( typeof( OperationCanceledException ), false )]
    [DataRow( typeof( HostException ), false )]
    [DataRow( typeof( NotSupportedException ), true )]
    [DataRow( typeof( FormatException ), true )]
    public void ErrorOfAnExtension_ShouldShowThePlace_OnlyForAMistake( Type type, bool isMistake )
    {
        var thrown = (Exception) Activator.CreateInstance( type, "from the host" )!;
        var parser = new XsParser( new XsConfig { Extensions = [new FailingExtension( thrown )] } );

        var error = Assert.Throws<Exception>( () => parser.Parse( "1;\n  fail;" ) );

        if ( !isMistake )
        {
            Assert.AreSame( thrown, error );
            return;
        }

        var syntax = Assert.IsInstanceOfType<SyntaxException>( error );
        Assert.AreSame( thrown, syntax.InnerException );
        Assert.AreEqual( (2, 3), (syntax.Line, syntax.Column) );
    }

    private sealed class FailingExtension( Exception exception ) : IParseExtension
    {
        public ExtensionType Type => ExtensionType.Expression;
        public string Key => "fail";

        public Parser<System.Linq.Expressions.Expression> CreateParser( ExtensionBinder binder ) =>
            Always().Then<System.Linq.Expressions.Expression>( _ => throw exception );
    }
}

public class HostException( string message ) : Exception( message );

public sealed class SpecialHostException( string message ) : HostException( message );

// An enum that is not one of .NET
public enum Light { Red, Green }
