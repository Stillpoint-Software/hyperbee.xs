using System.Diagnostics;
using System.Text.RegularExpressions;
using Hyperbee.Xs.Cli.Commands;

namespace Hyperbee.XS.Cli.Tests;

/// <summary>
/// Scripts that end the process with Hyperbee.Expressions.Compiler 1.7.11 or 1.7.14, so each one runs in a process of
/// its own.
/// </summary>
[TestClass]
public class CompilerCrashTests
{
    private static readonly string Tool = typeof( RunScriptCommand ).Assembly.Location;

    private static (int ExitCode, string Output) Run( string script )
    {
        var file = Path.GetTempFileName();

        try
        {
            File.WriteAllText( file, script );

            using var process = Process.Start( new ProcessStartInfo( "dotnet", ["exec", Tool, "run", "file", file] )
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            } );

            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();

            // the tool colors its output on GitHub

            return (process.ExitCode, Regex.Replace( output + error.Result, @"\x1B\[[0-9;]*m", "" ));
        }
        finally
        {
            File.Delete( file );
        }
    }

    private static void AssertResult( string script, string expected )
    {
        var (exitCode, output) = Run( script );
        var start = output.Length > 600 ? output[..600] : output;

        Assert.AreEqual( 0, exitCode, start );
        StringAssert.StartsWith( output, $"{expected}{Environment.NewLine}", start );
    }

    [TestMethod]
    [DataRow( "int? n = 3; new int[n].Length;", "3" )]
    [DataRow( "long? n = 3L; new int[n].Length;", "3" )]
    [DataRow( "int? n = 3; new string[n].Length;", "3" )]
    [DataRow( "int? n = 3; new int[n, 2].Length;", "6" )]
    [DataRow( "int? n = 3; new int[2, n].Length;", "6" )]
    [DataRow( "int? n = null; try { new int[n].Length; } catch ( InvalidOperationException ) { -1; }", "-1" )]
    public void ArraySize_ShouldWork_WhenNullable( string script, string expected ) => AssertResult( script, expected );

    // .NET's own compiler continues on another thread when the stack is used up

    [TestMethod]
    [DataRow( 1000 )]
    [DataRow( 3000 )]
    [DataRow( 10_000 )]
    public void LongSum_ShouldWork( int count ) =>
        AssertResult( $"var x = 1; {string.Join( " + ", Enumerable.Repeat( "x", count ) )};", $"{count}" );

    [TestMethod]
    [DataRow( 1000 )]
    [DataRow( 3000 )]
    public void LongCondition_ShouldWork( int count ) =>
        AssertResult( $"var x = 1; ( {string.Join( " && ", Enumerable.Repeat( "x == 1", count ) )} ) ? \"yes\" : \"no\";", "yes" );

    [TestMethod]
    [DataRow( 1000 )]
    [DataRow( 10_000 )]
    public void LongCoalesce_ShouldWork( int count ) =>
        AssertResult( $"string x = null; {string.Join( " ?? ", Enumerable.Repeat( "x", count ) )} ?? \"a\";", "a" );

    [TestMethod]
    [DataRow( 1000 )]
    [DataRow( 10_000 )]
    public void LongCoalesce_ShouldWork_WithNullableNumbers( int count ) =>
        AssertResult( $"int? x = null; {string.Join( " ?? ", Enumerable.Repeat( "x", count ) )} ?? 7;", "7" );

    // version 1.7.14 compiles these, and .NET overflows the stack when it runs the method

    [TestMethod]
    [DataRow( 1000 )]
    [DataRow( 3000 )]
    [DataRow( 10_000 )]
    public void LongCallChain_ShouldWork( int count ) =>
        AssertResult( $"var s = \"a\"; s{Repeat( ".Trim()", count )}.Length;", "1" );

    [TestMethod]
    [DataRow( 1000 )]
    [DataRow( 10_000 )]
    public void LongCallChain_ShouldWork_WithExtensionMethods( int count ) =>
        AssertResult( $"var s = Enumerable.Range( 0, 3 ); s{Repeat( ".Append( 1 )", count )} == null ? 0 : 1;", "1" );

    [TestMethod]
    [DataRow( 3000 )]
    [DataRow( 10_000 )]
    public void LongCallChain_ShouldWork_InALambda( int count ) =>
        AssertResult( $"var k = 1; Func<int> f = () => new System.Text.StringBuilder(){Repeat( ".Append( k )", count )}.Length; f();", $"{count}" );

    [TestMethod]
    [DataRow( 3000 )]
    [DataRow( 10_000 )]
    public void LongCallChain_ShouldWork_InAnAsyncBlock( int count ) =>
        AssertResult( $"( async {{ var s = \"a\"; await System.Threading.Tasks.Task.Yield(); s{Repeat( ".Trim()", count )}.Length; }} ).Result;", "1" );

    private static string Repeat( string text, int count ) => string.Concat( Enumerable.Repeat( text, count ) );

    [TestMethod]
    [DataRow( 1000 )]
    [DataRow( 3000 )]
    [DataRow( 10_000 )]
    public void LongSum_ShouldWork_InAnAsyncBlock( int count ) =>
        AssertResult( $"( async {{ var x = 1; await System.Threading.Tasks.Task.Yield(); {string.Join( " + ", Enumerable.Repeat( "x", count ) )}; }} ).Result;", $"{count}" );
}
