using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

/// <summary>
/// Steps into every statement of scripts with the newer syntax. The lines are where the script stops, in each
/// function that it goes through, and the result is what it gives without a debugger.
/// </summary>
[TestClass]
public class NewerSyntaxTests
{
    [TestMethod]
    [DataRow( "1 2 3 4 5 5 6 9", "var p = ( id: 1, name: \"a\" );\nvar ( x, y ) = ( p.id, 2 );\n( x, y ) = ( y, x );\nif ( p is ( 1, _ ) )\n{ x += p.id;\nx++;\n}\n\nx;", DisplayName = "tuples" )]
    [DataRow( "1 2 3 6", "var l = [1, 2];\nList<int> m = [.. l, 3];\nvar r = m is [var first, .., var last]\n    ? first + last\n    : 0;\nr + m[^1] + m.ToArray()[1..3].Length;", DisplayName = "lists and ranges" )]
    [DataRow( "1 Twice:4 Twice:5 8", "var x = Twice( 3 );\nint Twice( int a )\n{\n    var b = Add( a, a );\n    return b;\n    int Add( int c, int d ) => c + d;\n}\nx;", DisplayName = "functions above and inside" )]
    [DataRow( "6 Down:3 Down:4 Down:3 Down:3", "int Down( int n )\n{\n    if ( n == 0 ) return 7;\n    return Down( n - 1 );\n}\nDown( 1 );", DisplayName = "a function that calls itself" )]
    [DataRow( "1 3 Count:2 Count:2 4 Count:2 Count:2 5", "var k = 5;\nint Count() { k++; return k; }\nCount();\nCount();\nk;", DisplayName = "a function that captures" )]
    [DataRow( "1 2 3", "var o = new { A = 1, B = \"x\" };\nvar c = o with { A = 2 };\nc.A + o.A;", DisplayName = "anonymous objects" )]
    [DataRow( "1 2 3 3 4 5 5 5 6", "var fs = new List<Func<int>>();\nforeach ( var i in [1, 2] )\n    fs.Add( () => i );\nvar s = 0;\nforeach ( var f in fs ) s += f();\ns;", DisplayName = "a variable for each pass" )]
    [DataRow( "1 2 3 4 5 7", "var g = new object();\nvar n = 0;\nlock ( g )\n{\n    n++;\n}\nn;", DisplayName = "lock" )]
    [DataRow( "1 2 4 6 6 7", "var a = 5;\nchecked\n{\n    a += 1;\n}\nunchecked { a++; }\nchecked( a + 1 );", DisplayName = "checked" )]
    [DataRow( "2 3 4 7", "int F( int a, int b = 5, string c = \"z\" ) => a + b + c.Length;\nvar x = F( 1 );\nx += F( b: 2, a: 1 );\nx += F(\n    1,\n    c: \"abc\" );\nx;", DisplayName = "default and named arguments" )]
    [DataRow( "1 2 2 3 3 3 4 4 5", "var x = 0;\nif ( x == 0 ) { x = 1; }\nwhile ( x < 3 ) { x++; }\n{ x++; }\n( x + 1 ).ToString();", DisplayName = "statements that end at a brace" )]
    [DataRow( "1 7 f:3 f:4 f:5 8 f:3 f:4 f:4", "var f = ( int x ) =>\n{\n    if ( x > 1 ) return 1;\n    if ( x > 0 ) return 2L;\n    return 3.5;\n};\nf( 0 );\nf( 1 );", DisplayName = "returns with different types" )]
    [DataRow( "1 2 7 8 8 10", "var x = 2;\nvar y = 0;\n\n\n\n\nswitch ( x ) { case 1: case 2:\n    y++; break;\n}\ny;", DisplayName = "switch" )]
    [DataRow( "1 2 3 4 5 4 5 13 F:9 F:10 F:11", "var a = new[] { 1, 2, 3 };\nvar s = a.AsSpan()[1..];\nforeach ( var x in s )\n{\n    a[0] += x;\n}\nint F( int[] b )\n{\n    Span<int> t = b;\n    t[^1]++;\n    return t is [_, .., var z] ? z : 0;\n}\nF( a ) + s[0];", DisplayName = "spans" )]
    [DataRow( "1 3 4 5 6 6 8 9 10", "async\n{\n    var a = new[] { 1, 2 };\n    var n = 0;\n    foreach ( var x in a.AsSpan() )\n        n += x;\n    // waits after the span\n    await Task.Delay( 1 );\n    ReadOnlySpan<char> s = \"ab\";\n    n + s.Length;\n}.Result;", DisplayName = "a span in an async block" )]
    [DataRow( "1 2 3 4 5 5 4 5 4 5 5 7", "var n = 0;\nReadOnlySpan<char> s = \"a b\";\nforeach ( var c in s )\n{\n    if ( c != ' ' ) n++;\n}\nn;", DisplayName = "text as a span" )]
    [DataRow( "6 7 Set:3 Set:4 8", "void Set( ref int v, out int w )\n{\n    v++;\n    w = v * 2;\n}\nvar a = 1;\nSet( ref a, out var b );\na + b;", DisplayName = "ref and out" )]
    [DataRow( "1 2 3 4", "var c = false;\nvar y = 1;\nif ( c ) return 5;\n-y;", DisplayName = "an operator after an if that returns" )]
    [DataRow( "1 2 3 3", "var c = true;\nvar y = 1;\nif ( c ) return 5;\n-y;", DisplayName = "an if that returns before an operator" )]
    [DataRow( "1 2", "var c = false;\nc ? null : (object) 3;", DisplayName = "null or an object" )]
    [DataRow( "7 F:3 F:4 F:5", "int F( int x )\n{\n    if ( x > 1 ) return 1;\n    x++;\n    return x;\n}\nF( 1 );", DisplayName = "code after a return" )]
    public async Task StepIn_ShouldStopAtEachStatement( string expected, string script )
    {
        await using var plain = await DebugClient.Start( script, settings: new JsonObject { ["noDebug"] = true } );
        await plain.WaitForEnd();

        await using var client = await DebugClient.Start( script, settings: new JsonObject { ["stopOnEntry"] = true } );
        var places = new List<string>();

        for ( var stop = await client.WaitForStop( "entry" ); stop != null; stop = await StepInOrEnd( client ) )
        {
            var top = stop.Split( " < " )[0].Split( ' ' );
            places.Add( top[0] == "(script)" ? top[1] : $"{top[0]}:{top[1]}" );
        }

        // Two statements on one line are two stops

        Assert.AreEqual( expected, string.Join( " ", places ) );
        Assert.AreEqual( plain.Output( "console" ), client.Output( "console" ) );
        Assert.AreEqual( "", client.Output( "stderr" ) );
    }

    private static async Task<string> StepInOrEnd( DebugClient client )
    {
        await client.Request( "stepIn", new JsonObject { ["threadId"] = 1 } );
        return await client.WaitForStopOrEnd();
    }

    // A variable from the condition is new in each pass. Each stop shows it, or "-" where there is none.

    [TestMethod]
    [DataRow( "1- 2- 3- 4:0 5:0 6:0 4:1 5:1 5:1 4:2 5:2 6:2 8-", "i", "var n = 0;\nvar s = 0;\nwhile ( ( var i = n++ ) < 3 )\n{\n    if ( i == 1 ) continue;\n    s += i;\n}\ns;", DisplayName = "while, with continue" )]
    [DataRow( "1- 2- 3- 4:1 4:2 5-", "x", "var q = new Queue<int>( [1, 2] );\nvar s = 0;\nwhile ( q.TryDequeue( out var x ) )\n    s += x;\ns;", DisplayName = "while, with out" )]
    [DataRow( "1- 2- 3- 4- 5- 6- 4- 5- 5- 4- 5- 6- 8-", "i", "var n = 0;\nvar s = 0;\ndo\n{\n    if ( n == 1 ) continue;\n    s += n;\n} while ( ( var i = ++n ) < 3 );\ns;", DisplayName = "do, with continue" )]
    [DataRow( "1- 2- 3:0 4:0 5:0 3:2 4:2 4:2 3:4 4:4 5:4 7-", "d", "var s = 0;\nfor ( var i = 0; ( var d = i * 2 ) < 6; i++ )\n{\n    if ( d == 2 ) continue;\n    s += d;\n}\ns;", DisplayName = "for, with continue" )]
    [DataRow( "1- 2- 3- 4:0 4:1 7- 7- 5:0 7- 5:1 8- 5:0 5:1", "i", "var fs = new List<Func<int>>();\nvar n = 0;\nwhile ( ( var i = n++ ) < 2 )\n    fs.Add( () => {\n        return i;\n    } );\nforeach ( var f in fs ) f();\nfs[0]() * 10 + fs[1]();", DisplayName = "a lambda that keeps the variable" )]
    public async Task Loop_ShouldShowTheVariableOfEachPass( string expected, string name, string script )
    {
        await using var plain = await DebugClient.Start( script, settings: new JsonObject { ["noDebug"] = true } );
        await plain.WaitForEnd();

        await using var client = await DebugClient.Start( script, settings: new JsonObject { ["stopOnEntry"] = true } );
        var places = new List<string>();

        for ( var stop = await client.WaitForStop( "entry" ); stop != null; stop = await StepInOrEnd( client ) )
        {
            var shown = $", {await client.DescribeVariables( await client.Locals() )},";
            var at = shown.IndexOf( $" {name}=", StringComparison.Ordinal );
            var value = at < 0 ? "-" : $":{shown[(at + name.Length + 2)..shown.IndexOf( ',', at )]}";

            places.Add( stop.Split( " < " )[0].Split( ' ' )[^1] + value );
        }

        Assert.AreEqual( expected, string.Join( " ", places ) );
        Assert.AreEqual( plain.Output( "console" ), client.Output( "console" ) );
        Assert.AreEqual( "", client.Output( "stderr" ) );
    }

    [TestMethod]
    public async Task Async_ShouldStop_AfterAnAwait()
    {
        const string script = "var t = async\n{\n    var a = 1;\n    await Task.Delay( 1 );\n    var ( b, c ) = ( a, a + 1 );\n    foreach ( var i in [1, 2] )\n    {\n        await Task.Yield();\n        b += i;\n    }\n    b + c;\n};\nawait t;";

        await using var client = await DebugClient.Start( script, [5, 9, 11] );

        await client.WaitForStop( "breakpoint" );
        Assert.AreEqual( "1", await client.Evaluate( "a" ) );
        await client.Step( "next" );
        Assert.AreEqual( "a=1, b=1, c=2", await client.DescribeVariables( await client.Locals() ) );
        await client.Continue();
        await client.WaitForStop( "breakpoint" );
        Assert.AreEqual( "a=1, b=1, c=2, i=1", await client.DescribeVariables( await client.Locals() ) );
        await client.Evaluate( "b = 10" );
        await client.Continue();
        await client.WaitForStop( "breakpoint" );
        await client.Continue();
        await client.WaitForStop( "breakpoint" );
        await client.Continue();
        Assert.AreEqual( 0, await client.WaitForEnd() );
        Assert.AreEqual( "Result: 15\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task StepOverAndOut_ShouldLeaveALocalFunction()
    {
        await using var client = await DebugClient.Start( "var x = F( 1 );\nx;\nint F( int a )\n{\n    var b = G( a );\n    return b;\n    int G( int c )\n    {\n        c++;\n        return c;\n    }\n}", [9] );

        Assert.AreEqual( "G 9 < F 5 < (script) 1", await client.WaitForStop( "breakpoint" ) );
        Assert.AreEqual( "G 10 < F 5 < (script) 1", await client.Step( "next" ) );
        Assert.AreEqual( "F 6 < (script) 1", await client.Step( "stepOut" ) );
        Assert.AreEqual( "(script) 2", await client.Step( "next" ) );
        await client.Continue();
        await client.WaitForEnd();
    }

    [TestMethod]
    public async Task Debug_ShouldStop_InALocalFunction_WhenItsConditionIsTrue()
    {
        await using var client = await DebugClient.Start( "int F( int a )\n{\n    debug( a > 1 );\n    return a;\n}\nF( 1 ) + F( 2 );" );

        Assert.AreEqual( "F 3 < (script) 6", await client.WaitForStop() );
        Assert.AreEqual( "2", await client.Evaluate( "a" ) );
        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 3\n", client.Output( "console" ) );
    }
}
