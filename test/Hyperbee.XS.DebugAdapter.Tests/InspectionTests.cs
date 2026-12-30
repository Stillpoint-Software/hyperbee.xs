using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter.Tests;

[TestClass]
public class InspectionTests
{
    private static JsonObject WithLibrary => new() { ["references"] = new JsonArray( typeof( TestLibrary ).Assembly.Location ) };

    private static async Task<DebugClient> StopAfter( string script )
    {
        var client = await DebugClient.Start( $"{script}\ndebug();\n1;", settings: WithLibrary );

        await client.WaitForStop();
        return client;
    }

    // Values

    [TestMethod]
    [DataRow( "var x = 5;", "5", "int" )]
    [DataRow( "var x = 5.5;", "5.5", "double" )]
    [DataRow( "var x = true;", "true", "bool" )]
    [DataRow( "var x = \"a\\\"b\\n\";", "\"a\\\"b\\n\"", "string" )]
    [DataRow( "var x = 'c';", "'c'", "char" )]
    [DataRow( "string x = null;", "null", "string" )]
    [DataRow( "int? x = null;", "null", "int?" )]
    [DataRow( "int? x = 5;", "5", "int" )]
    [DataRow( "object x = 5;", "5", "int" )]
    [DataRow( "var x = DayOfWeek.Monday;", "Monday", "DayOfWeek" )]
    [DataRow( "var x = new int[] { 1, 2 };", "int[2]", "int[]" )]
    [DataRow( "var x = new List<int> { 1, 2, 3 };", "List<int> (Count = 3)", "List<int>" )]
    [DataRow( "var x = new Dictionary<string, int>();", "Dictionary<string, int> (Count = 0)", "Dictionary<string, int>" )]
    [DataRow( "var x = ( int a ) => a;", "Func<int, int>", "Func<int, int>" )]
    [DataRow( "var x = [1, 2];", "List<int> (Count = 2)", "List<int>" )]
    [DataRow( "var x = ( 1, \"a\" );", "(1, \"a\")", "(int, string)" )]
    [DataRow( "var x = ( id: 1, name: \"a\" );", "(1, \"a\")", "(int id, string name)" )]
    [DataRow( "var x = ( 1, name: \"a\" );", "(1, \"a\")", "(int, string name)" )]
    [DataRow( "var x = ( a: ( b: 5, c: 6 ), d: 7.5 );", "((5, 6), 7.5)", "((int b, int c) a, double d)" )]
    [DataRow( "var x = ( 1, 2, 3, 4, 5, 6, 7, 8, last: 9 );", "(1, 2, 3, 4, 5, 6, 7, 8, 9)", "(int, int, int, int, int, int, int, int, int last)" )]
    [DataRow( "( int a, int b )? x = null;", "null", "(int a, int b)?" )]
    [DataRow( "( int a, int b )? x = ( 1, 2 );", "(1, 2)", "(int a, int b)" )]
    [DataRow( "var x = [( id: 1, name: \"a\" )];", "List<(int, string)> (Count = 1)", "List<(int, string)>" )]
    [DataRow( "var x = new { A = 1, B = \"b\" };", "{ A = 1, B = \"b\" }", "<anonymous type: int A, string B>" )]
    [DataRow( "var x = new { A = new { B = 1 } };", "{ A = { B = 1 } }", "<anonymous type: <anonymous type: int B> A>" )]
    [DataRow( "var x = new { }.GetType().Name.Length > 0;", "true", "bool" )]
    [DataRow( "void x( ref int a, out int b ) { b = a; }", "<function: ref int, out int>", "<function: ref int, out int>" )]
    [DataRow( "var x = new System.Text.StringBuilder( \"abc\" );", "{abc}", "StringBuilder" )]
    [DataRow( "var x = new Hyperbee.XS.DebugAdapter.Tests.TestLibrary();", "{TestLibrary}", "TestLibrary" )]
    public async Task Variable_ShouldShowItsValueAndType( string script, string value, string type )
    {
        await using var client = await StopAfter( script );

        var x = await client.Variable( "x" );

        Assert.AreEqual( value, (string) x["value"] );
        Assert.AreEqual( type, (string) x["type"] );
    }

    // The names of a tuple are in the script only, and not in its type

    [TestMethod]
    [DataRow( "var x = ( id: 1, name: \"a\" );", "id=1 (x.id), name=\"a\" (x.name)" )]
    [DataRow( "var x = ( 1, name: \"a\" );", "Item1=1 (x.Item1), name=\"a\" (x.name)" )]
    [DataRow( "var x = ( 1, 2, 3, 4, 5, 6, 7, 8, last: 9 );", "Item1=1 (x.Item1), Item2=2 (x.Item2), Item3=3 (x.Item3), Item4=4 (x.Item4), Item5=5 (x.Item5), Item6=6 (x.Item6), Item7=7 (x.Item7), Item8=8 (x.Item8), last=9 (x.last)" )]
    [DataRow( "( int a, int b )? x = ( 1, 2 );", "a=1 (x.Value.a), b=2 (x.Value.b)" )]
    [DataRow( "var x = ( id: 1, name: \"a\" ); x = ( 2, \"b\" );", "id=2 (x.id), name=\"b\" (x.name)" )]
    [DataRow( "( int a, int b ) f() => ( 1, 2 ); var x = f();", "a=1 (x.a), b=2 (x.b)" )]
    [DataRow( "var x = new { A = 1 };", "A=1 (x.A)" )]
    public async Task Tuple_ShouldShowTheNamesOfTheScript( string script, string expected )
    {
        await using var client = await StopAfter( script );

        Assert.AreEqual( expected, await Describe( client, await client.Variable( "x" ) ) );
    }

    [TestMethod]
    [DataRow( "var x = ( a: ( b: 5, c: 6 ), d: 7 );", "b=5 (x.a.b), c=6 (x.a.c)" )]
    [DataRow( "var x = [( id: 1, name: \"a\" )];", "id=1 (x[0].id), name=\"a\" (x[0].name)" )]
    [DataRow( "var x = new[] { ( id: 1, name: \"a\" ) };", "id=1 (x[0].id), name=\"a\" (x[0].name)" )]
    [DataRow( "var x = new Dictionary<string, ( int id, string name )> { [\"k\"] = ( 1, \"a\" ) };", "id=1 (x[\"k\"].id), name=\"a\" (x[\"k\"].name)" )]
    [DataRow( "var x = new { P = ( id: 1, name: \"a\" ) };", "id=1 (x.P.id), name=\"a\" (x.P.name)" )]
    public async Task Tuple_ShouldShowItsNames_InsideAnotherValue( string script, string expected )
    {
        await using var client = await StopAfter( script );

        var first = (await client.Variables( (int) (await client.Variable( "x" ))["variablesReference"] ))[0];

        Assert.AreEqual( expected, await Describe( client, first ) );
    }

    // Such a collection has no index that a script could write

    [TestMethod]
    [DataRow( "var x = new HashSet<( int id, string name )> { ( 1, \"a\" ) };", "(int id, string name)", "id=1 (), name=\"a\" ()" )]
    [DataRow( "var x = new Queue<( int id, string name )>(); x.Enqueue( ( 1, \"a\" ) );", "(int id, string name)", "id=1 (), name=\"a\" ()" )]
    [DataRow( "var x = new HashSet<( int id, ( int b, int c ) at )> { ( 1, ( 2, 3 ) ) };", "(int id, (int b, int c) at)", "id=1 (), at=(2, 3) ()" )]
    [DataRow( "var x = new Dictionary<string, ( int id, string name )> { [\"k\"] = ( 1, \"a\" ) }.Values;", "(int id, string name)", "id=1 (), name=\"a\" ()" )]
    [DataRow( "IReadOnlyCollection<( int id, string name )> x = new HashSet<( int id, string name )> { ( 1, \"a\" ) };", "(int, string)", "Item1=1 (), Item2=\"a\" ()" )] // the value has another type than the variable
    [DataRow( "var x = new HashSet<int> { 5 };", "int", "" )]
    public async Task Tuple_ShouldShowItsNames_InACollectionWithoutAnIndex( string script, string type, string expected )
    {
        await using var client = await StopAfter( script );

        var first = (await client.Variables( (int) (await client.Variable( "x" ))["variablesReference"] )).Single();
        var items = (int) first["variablesReference"] is > 0 and var reference ? await client.Variables( reference ) : [];

        Assert.AreEqual( type, (string) first["type"] );
        Assert.AreEqual( expected, string.Join( ", ", items.Select( item => $"{item["name"]}={item["value"]} ({item["evaluateName"]})" ) ) );
    }

    [TestMethod]
    public async Task Watch_ShouldShowTheNamesOfATuple()
    {
        await using var client = await StopAfter( "var x = ( id: 1, name: \"a\" );\nvar l = [x];" );

        foreach ( var expression in new[] { "x", "l[0]", "( id: 1, name: \"a\" )" } )
        {
            var result = await client.Request( "evaluate", new JsonObject { ["expression"] = expression, ["frameId"] = await client.FrameId(), ["context"] = "watch" } );

            Assert.AreEqual( "(int id, string name)", (string) result["type"], expression );
            Assert.AreEqual( "id=1, name=\"a\"", await client.DescribeVariables( (int) result["variablesReference"] ) );
        }
    }

    private static async Task<string> Describe( DebugClient client, JsonObject variable )
    {
        var items = await client.Variables( (int) variable["variablesReference"] );

        foreach ( var item in items )
            Assert.AreEqual( (string) item["value"], await client.Evaluate( (string) item["evaluateName"] ) );

        return string.Join( ", ", items.Select( item => $"{item["name"]}={item["value"]} ({item["evaluateName"]})" ) );
    }

    // F can't show the stream, because it is made before the stream is there

    [TestMethod]
    public async Task Watch_ShouldWork_InAFunctionThatDoesNotReachAUsing()
    {
        await using var client = await DebugClient.Start( "using var m = new System.IO.MemoryStream();\nint F()\n{\n    var a = 1;\n    return a;\n}\nF();", [5] );
        await client.WaitForStop();

        Assert.AreEqual( "F=Func<int>, a=1", await client.DescribeVariables( await client.Locals() ) );
        Assert.AreEqual( "2", await client.Evaluate( "a + 1" ) );
        Assert.Contains( "The name 'm' does not exist.", await client.EvaluateError( "m" ) );
        Assert.AreEqual( "5", await client.Evaluate( "a = 5" ) );
        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 5\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Span_ShouldNotStopAWatch()
    {
        await using var client = await StopAfter( "var a = 1;\nvar s = \"abc\".AsSpan();\na += s.Length;" );

        Assert.AreEqual( "a=4", await client.DescribeVariables( await client.Locals() ) );
        Assert.AreEqual( "5", await client.Evaluate( "a + 1" ) );
    }

    [TestMethod]
    public async Task Span_ShouldNotStopAWatch_InALoopAndAFunction()
    {
        const string script = "var a = new[] { 1, 2, 3 };\nint F( int[] b )\n{\n    var n = 0;\n    foreach ( var x in b.AsSpan() )\n    {\n        n += x;\n    }\n    Span<int> s = b;\n    return n + s[0];\n}\nF( a );";

        await using var client = await DebugClient.Start( script, [7, 10] );

        await client.WaitForStop( "breakpoint" );
        Assert.AreEqual( "F=Func<int[], int>, a=int[3], b=int[3], n=0, x=1", await client.DescribeVariables( await client.Locals() ) );
        Assert.AreEqual( "3", await client.Evaluate( "x + 2" ) );
        Assert.AreEqual( "10", await client.Evaluate( "n = 10" ) );
        await client.SetBreakpoints( 10 );
        await client.Continue();
        await client.WaitForStop( "breakpoint" );
        Assert.AreEqual( "F=Func<int[], int>, a=int[3], b=int[3], n=16", await client.DescribeVariables( await client.Locals() ) );
        Assert.AreEqual( "3", await client.Evaluate( "b.AsSpan()[^1]" ) );
        Assert.AreEqual( "5", await client.Evaluate( "var t = 0; foreach ( var y in b.AsSpan()[1..] ) { t += y; } t;" ) );
        Assert.AreEqual( "3", await client.Evaluate( "b.AsSpan() is [_, .., var z] ? z : 0" ) );
        Assert.AreEqual( "[2, 3]", await client.Evaluate( "string.Join( \", \", b.AsSpan()[1..].ToArray() )" ).ContinueWith( work => $"[{work.Result.Trim( '\"' )}]" ) );
        Assert.AreEqual( "The name 's' does not exist.", (await client.EvaluateError( "s" )).Split( '\n' )[0] );
        Assert.AreEqual( "The debugger can't show a span. Copy its items first, as in 'ToArray()'.", await client.EvaluateError( "b.AsSpan()" ) );
        Assert.AreEqual( "4", await client.Evaluate( "b[0] = 4" ) );
        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 20\n", client.Output( "console" ) );
    }

    // A watch has the type and the value that the same code has in the script

    [TestMethod]
    [DataRow( "u + ( 1 + 2 )", "uint: 4" )]
    [DataRow( "u - ( 1 + 2 )", "uint: 4294967294" )]
    [DataRow( "u + ( k + 1 )", "uint: 4" )]
    [DataRow( "u + ( 1 - 2 )", "long: 0" )]
    [DataRow( "g + ( 1 + 2 )", "ulong: 8" )]
    [DataRow( "g & ( 1 | 2 )", "ulong: 1" )]
    [DataRow( "m + ( 1 + 2 )", "uint: 7" )]
    [DataRow( "m ?? 1 + 2", "uint: 4" )]
    [DataRow( "c ? u : 1 + 2", "uint: 1" )]
    [DataRow( "Math.Max( u, 1 + 2 )", "uint: 3" )]
    [DataRow( "g == 1 + 4", "bool: true" )]
    [DataRow( "b + ( 1 + 2 )", "int: 3" )]
    [DataRow( "(nint) 5", "nint: 5" )]
    [DataRow( "(nuint) 5 == 5", "bool: true" )]
    [DataRow( "(nint) 5 * 2", "nint: 10" )]
    [DataRow( "(nuint) 5 >> 1", "nuint: 2" )]
    [DataRow( "(nint) 7 % k > 0", "bool: true" )]
    [DataRow( "new KeyValuePair<int, int>( 1, 2 ) == new KeyValuePair<int, int>( k - 1, 2 )", "bool: true" )]
    public async Task Watch_ShouldHaveTheTypeThatTheScriptHas( string expression, string expected )
    {
        await using var client = await StopAfter( $"uint u = 1; ulong g = 5; var c = true; uint? m = 4; byte b = 0; const int k = 2; var r = {expression};" );

        var variable = await client.Variable( "r" );
        var watch = await client.Request( "evaluate", new JsonObject { ["expression"] = expression, ["frameId"] = await client.FrameId(), ["context"] = "watch" } );

        Assert.AreEqual( expected, $"{variable["type"]}: {variable["value"]}" );
        Assert.AreEqual( expected, $"{watch["type"]}: {watch["result"]}" );
    }

    // Watches with the newer syntax

    [TestMethod]
    [DataRow( "l[^1]", "3" )]
    [DataRow( "a[1..].Length", "2" )]
    [DataRow( "[0, .. l].Count", "4" )]
    [DataRow( "l is [1, .., var z] ? z : 0", "3" )]
    [DataRow( "( p.id, l[0] ) == ( 1, 1 )", "true" )]
    [DataRow( "p is ( 1, _ )", "true" )]
    [DataRow( "o with { A = 9 }", "{ A = 9 }" )]
    [DataRow( "new { Z = p.id }", "{ Z = 1 }" )]
    [DataRow( "F( 1 )", "6" )]
    [DataRow( "F( b: 2, a: 1 )", "3" )]
    [DataRow( "checked( p.id + 1 )", "2" )]
    [DataRow( "int G( int x ) => F( x ) + 1; G( 1 )", "7" )]
    [DataRow( "l.Sum( x => x * 2 )", "12" )]
    [DataRow( "p.name = \"z\"", "\"z\"" )]
    public async Task Watch_ShouldTakeTheNewerSyntax( string expression, string expected )
    {
        await using var client = await StopAfter( "var l = [1, 2, 3]; var a = l.ToArray(); var p = ( id: 1, name: \"a\" ); var o = new { A = 1 }; int F( int a, int b = 5 ) => a + b;" );

        Assert.AreEqual( expected, await client.Evaluate( expression ) );
    }

    [TestMethod]
    public async Task Variables_ShouldBeThoseInScope()
    {
        await using var client = await DebugClient.Start( "var a = 1;\nvar f = ( int b ) => {\n    var c = 3;\n    return a + b + c;\n};\nf( 2 );\nvar d = 4;", [4] );
        await client.WaitForStop();

        Assert.AreEqual( "a=1, b=2, c=3", await client.DescribeVariables( await client.Locals() ) );
    }

    [TestMethod]
    public async Task Variables_ShouldNotBeGuessed_InTheCallers()
    {
        await using var client = await DebugClient.Start( "var f = () => {\n    return 1;\n};\nf();", [2] );
        await client.WaitForStop();

        var caller = (await client.Request( "stackTrace", new JsonObject { ["threadId"] = 1 } ))["stackFrames"]![1]!["id"]!.DeepClone();

        Assert.IsEmpty( (await client.Request( "scopes", new JsonObject { ["frameId"] = caller } ))["scopes"]!.AsArray() );
        Assert.Contains( "only known in the function where the script stopped", await client.RequestError( "evaluate", new JsonObject { ["frameId"] = caller.DeepClone(), ["expression"] = "1" } ) );
    }

    [TestMethod]
    [DataRow( "var x = new int[] { 5, 6 };", "[0]=5, [1]=6" )]
    [DataRow( "var x = new List<string> { \"a\" };", "[0]=\"a\"" )]
    [DataRow( "var x = new HashSet<int>( new int[] { 7, 8 } );", "[0]=7, [1]=8" )]
    [DataRow( "var x = new Dictionary<string, int>(); x.Add( \"k\", 5 );", "[\"k\"]=5" )]
    [DataRow( "var x = new KeyValuePair<int, string>( 1, \"a\" );", "Key=1, Value=\"a\"" )]
    [DataRow( "var x = new Exception( \"no\" ).GetType();", null )]
    [DataRow( "var x = \"text\";", null )]
    [DataRow( "var x = new int[0];", null )]
    [DataRow( "var x = new int[] { 1 }.Select( ( int i ) => i );", null )] // a query runs only for the script
    public async Task Variable_ShouldShowWhatIsInIt( string script, string expected )
    {
        await using var client = await StopAfter( script );

        var reference = (int) (await client.Variable( "x" ))["variablesReference"];

        if ( expected == null )
            Assert.AreEqual( 0, reference );
        else
            Assert.AreEqual( expected, await client.DescribeVariables( reference ) );
    }

    // What a client puts in the list of watches for a variable

    [TestMethod]
    [DataRow( "var x = 5;", "x" )]
    [DataRow( "var x = new Hyperbee.XS.DebugAdapter.Tests.TestLibrary();", "x", "x.Fixed", "x.Number", "x.Numbers", "x.Text", "x.Broken", "x.Slow" )]
    [DataRow( "var x = new int[] { 5, 6 };", "x", "x[0]", "x[1]" )]
    [DataRow( "var x = new List<string> { \"a\" };", "x", "x[0]" )]
    [DataRow( "var x = new Dictionary<string, int>(); x.Add( \"k\", 5 );", "x", "x[\"k\"]" )]
    [DataRow( "var x = new Dictionary<int, int>(); x.Add( 7, 5 );", "x", "x[7]" )]
    [DataRow( "var x = new Dictionary<DayOfWeek, int>(); x.Add( DayOfWeek.Monday, 5 );", "x", null )]
    [DataRow( "var x = new HashSet<int>( new int[] { 7 } );", "x", null )] // it has no index
    [DataRow( "object x = new int[] { 5 };", "x", null )] // the script can't do that with an object
    public async Task Variable_ShouldHaveAnExpression( string script, params string[] expected )
    {
        await using var client = await StopAfter( script );

        var x = await client.Variable( "x" );
        var reference = (int) x["variablesReference"];
        var items = reference == 0 ? [] : await client.Variables( reference );

        CollectionAssert.AreEquivalent( expected, new[] { x }.Concat( items ).Select( item => (string) item["evaluateName"] ).ToArray() );

        // The expression gives the value that the variable shows

        foreach ( var item in items.Prepend( x ).Where( item => item["evaluateName"] != null && (string) item["name"] is not ("Broken" or "Slow") ) )
            Assert.AreEqual( (string) item["value"], await client.Evaluate( (string) item["evaluateName"] ) );
    }

    [TestMethod]
    public async Task Item_ShouldHaveAnExpression_BelowAMember()
    {
        await using var client = await StopAfter( "var x = new List<Hyperbee.XS.DebugAdapter.Tests.TestLibrary>(); x.Add( new Hyperbee.XS.DebugAdapter.Tests.TestLibrary() );" );

        var item = (await client.Variables( (int) (await client.Variable( "x" ))["variablesReference"] )).Single();
        var numbers = (await client.Variables( (int) item["variablesReference"] )).Single( member => (string) member["name"] == "Numbers" );
        var last = (await client.Variables( (int) numbers["variablesReference"] )).Last();

        Assert.AreEqual( "x[0].Numbers[2]", (string) last["evaluateName"] );
        Assert.AreEqual( "3", await client.Evaluate( "x[0].Numbers[2]" ) );
    }

    [TestMethod]
    public async Task Object_ShouldShowItsMembers_AlsoWhenOneFails()
    {
        await using var client = await StopAfter( "var x = new Hyperbee.XS.DebugAdapter.Tests.TestLibrary();" );

        Assert.AreEqual(
            "Broken=InvalidOperationException: Not now., Fixed=7, Number=5, Numbers=int[3], Slow=(takes too long to read), Text=\"abc\"",
            await client.DescribeVariables( (int) (await client.Variable( "x" ))["variablesReference"] ) );

        Assert.AreEqual( "5", await client.Evaluate( "x.Number" ) );
        Assert.AreEqual( "Not now.", await client.EvaluateError( "x.Broken" ) );
    }

    [TestMethod]
    public async Task Task_ShouldNotBeWaitedFor()
    {
        await using var client = await StopAfter( "var source = new TaskCompletionSource<int>();\nvar t = source.Task;\nvar done = Task.FromResult( 5 );" );

        Assert.DoesNotContain( "Result", await client.DescribeVariables( (int) (await client.Variable( "t" ))["variablesReference"] ) );
        Assert.Contains( "Result=5", await client.DescribeVariables( (int) (await client.Variable( "done" ))["variablesReference"] ) );
    }

    [TestMethod]
    public async Task List_ShouldBeReadInParts()
    {
        await using var client = await StopAfter( "var x = new int[250];\nx[120] = 7;" );

        var x = await client.Variable( "x" );
        Assert.AreEqual( 250, (int) x["indexedVariables"] );

        var part = await client.Request( "variables", new JsonObject { ["variablesReference"] = (int) x["variablesReference"], ["filter"] = "indexed", ["start"] = 119, ["count"] = 3 } );
        Assert.AreEqual( "[119]=0,[120]=7,[121]=0", string.Join( ",", part["variables"]!.AsArray().Select( item => $"{item["name"]}={item["value"]}" ) ) );

        var named = await client.Request( "variables", new JsonObject { ["variablesReference"] = (int) x["variablesReference"], ["filter"] = "named" } );
        Assert.IsEmpty( named["variables"]!.AsArray() );
    }

    [TestMethod]
    public async Task Reference_ShouldEnd_WhenTheScriptGoesOn()
    {
        await using var client = await DebugClient.Start( "var x = 1;\nx = 2;\nx;", [2, 3] );
        await client.WaitForStop();

        var locals = await client.Locals();
        await client.Continue();
        await client.WaitForStop();

        Assert.Contains( "is not there any more", await client.RequestError( "variables", new JsonObject { ["variablesReference"] = locals } ) );
        Assert.AreEqual( "x=2", await client.DescribeVariables( await client.Locals() ) );
    }

    // Changing

    [TestMethod]
    [DataRow( "var x = 1;", "42", "42" )]
    [DataRow( "var x = 1;", "x + 41", "42" )]
    [DataRow( "var x = 1L;", "42", "42" )] // converted as in an assignment
    [DataRow( "double x = 1.5;", "42", "42" )]
    [DataRow( "var x = \"a\";", "\"b\"", "\"b\"" )]
    [DataRow( "var x = \"a\";", "null", "null" )]
    [DataRow( "int? x = 5;", "null", "null" )]
    public async Task SetVariable_ShouldChangeWhatTheScriptReads( string script, string value, string expected )
    {
        await using var client = await DebugClient.Start( $"{script}\ndebug();\nvar y = x;\ndebug();" );
        await client.WaitForStop();

        var changed = await client.Request( "setVariable", new JsonObject { ["variablesReference"] = await client.Locals(), ["name"] = "x", ["value"] = value } );
        Assert.AreEqual( expected, (string) changed["value"] );

        await client.Continue();
        await client.WaitForStop();
        Assert.AreEqual( expected, (string) (await client.Variable( "y" ))["value"] );
    }

    [TestMethod]
    [DataRow( "x", "\"a\"" )]
    [DataRow( "x", "missing" )]
    [DataRow( "x", "" )]
    [DataRow( "k", "5" )]
    [DataRow( "z", "5" )]
    public async Task SetVariable_ShouldRefuse( string name, string value )
    {
        await using var client = await StopAfter( "var x = 1;\nconst int k = 2;" );

        var error = await client.RequestError( "setVariable", new JsonObject { ["variablesReference"] = await client.Locals(), ["name"] = name, ["value"] = value } );

        Assert.DoesNotContain( "Parameter", error );
        Assert.AreEqual( "k=2, x=1", await client.DescribeVariables( await client.Locals() ) );
    }

    [TestMethod]
    [DataRow( "var x = new int[] { 1, 2 };", "[1]", "x[1]" )]
    [DataRow( "var x = new List<long> { 1L, 2L };", "[1]", "x[1]" )]
    [DataRow( "var x = new Dictionary<string, int>(); x.Add( \"k\", 5 );", "[\"k\"]", "x[\"k\"]" )]
    [DataRow( "var x = new System.Text.StringBuilder( \"abc\" );", "Capacity", "x.Capacity" )]
    public async Task SetVariable_ShouldChangeAMember( string script, string name, string expression )
    {
        await using var client = await StopAfter( script );

        var reference = (int) (await client.Variable( "x" ))["variablesReference"];
        await client.Request( "setVariable", new JsonObject { ["variablesReference"] = reference, ["name"] = name, ["value"] = "42" } );

        Assert.AreEqual( "42", await client.Evaluate( expression ) );
    }

    [TestMethod]
    public async Task SetVariable_ShouldRefuseAMemberThatCanNotChange()
    {
        await using var client = await StopAfter( "var x = new KeyValuePair<int, string>( 1, \"a\" );" );

        var reference = (int) (await client.Variable( "x" ))["variablesReference"];

        Assert.AreEqual( "'Key' can't be changed.", await client.RequestError( "setVariable", new JsonObject { ["variablesReference"] = reference, ["name"] = "Key", ["value"] = "2" } ) );
    }

    // Expressions

    [TestMethod]
    [DataRow( "x + 1", "6" )]
    [DataRow( "x > 3 ? \"big\" : \"small\"", "\"big\"" )]
    [DataRow( "list.Count", "2" )]
    [DataRow( "list.Select( i => i * x ).Sum()", "15" )]
    [DataRow( "f( x )", "10" )]
    [DataRow( "nothing", "null" )]
    [DataRow( "{ var t = x; t * 3; }", "15" )]
    public async Task Evaluate_ShouldUseTheVariables( string expression, string expected )
    {
        await using var client = await StopAfter( "var x = 5;\nvar list = new List<int> { 1, 2 };\nvar f = ( int n ) => n * 2;\nstring nothing = null;" );

        Assert.AreEqual( expected, await client.Evaluate( expression ) );
    }

    [TestMethod]
    public async Task Evaluate_ShouldGiveSomethingToExpand()
    {
        await using var client = await StopAfter( "var x = 5;" );

        var result = await client.Request( "evaluate", new JsonObject { ["expression"] = "new int[] { x, 6 }", ["frameId"] = await client.FrameId(), ["context"] = "repl" } );

        Assert.AreEqual( "int[2]", (string) result["result"] );
        Assert.AreEqual( "[0]=5, [1]=6", await client.DescribeVariables( (int) result["variablesReference"] ) );
    }

    [TestMethod]
    public async Task Evaluate_ShouldChangeVariables()
    {
        await using var client = await DebugClient.Start( "var x = 1;\nconst int k = 2;\ndebug();\nx;" );
        await client.WaitForStop();

        await client.Evaluate( "x = 40", "repl" );
        await client.Evaluate( "x += k", "repl" );
        Assert.Contains( "cannot be changed", await client.EvaluateError( "k = 5", "repl" ) );

        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 42\n", client.Output( "console" ) );
    }

    [TestMethod]
    public async Task Evaluate_ShouldNotStop_InAFunctionWithABreakpoint()
    {
        await using var client = await DebugClient.Start( "var f = ( int n ) => {\n    debug();\n    return n * 2;\n};\nvar x = 1;\nx;", [3, 6] );
        await client.WaitForStop();

        Assert.AreEqual( "10", await client.Evaluate( "f( 5 )" ) );
        await client.Continue();
        await client.WaitForEnd();
        Assert.HasCount( 1, client.Events.Where( item => (string) item["event"] == "stopped" ).ToArray() );
    }

    [TestMethod]
    [DataRow( "x", "watch", null )]
    [DataRow( "missing", "watch", "The name 'missing' does not exist." )]
    [DataRow( "x +", "watch", "" )]
    [DataRow( "list[9]", "watch", "" )]
    [DataRow( "x", "hover", null )]
    [DataRow( "list.Count", "hover", null )]
    [DataRow( "list[1]", "hover", null )]
    [DataRow( "x = 7", "hover", "Only variables and their members are shown here." )]
    [DataRow( "list.Clear()", "hover", "Only variables and their members are shown here." )]
    public async Task Evaluate_ShouldSayWhatIsWrong( string expression, string context, string expected )
    {
        await using var client = await StopAfter( "var x = 5;\nvar list = new List<int> { 1, 2 };" );

        if ( expected == null )
            Assert.IsNotNull( await client.Evaluate( expression, context ) );
        else
            Assert.Contains( expected, await client.EvaluateError( expression, context ) );

        Assert.AreEqual( "5", await client.Evaluate( "x" ) );
        Assert.AreEqual( "2", await client.Evaluate( "list.Count" ) );
    }

    [TestMethod]
    public async Task Evaluate_ShouldGiveUp_WhenItNeverEnds()
    {
        await using var client = await StopAfter( "var x = 5;" );

        Assert.AreEqual( "This took more than 5 seconds.", await client.EvaluateError( "{ x = 6; loop { } }", "repl" ) );
        Assert.AreEqual( "5", await client.Evaluate( "x" ) );
    }

    // A person who writes in the debug console can wait, and can cancel

    [TestMethod]
    public async Task Evaluate_ShouldWait_InTheDebugConsole()
    {
        await using var client = await DebugClient.Start( "var x = 5;\ndebug();\nx;", showsProgress: true );
        await client.WaitForStop();

        var work = client.Evaluate( "{ System.Threading.Thread.Sleep( 6000 ); x = 7; x; }", "repl" );
        var start = await client.Wait( "progressStart" );

        Assert.IsTrue( (bool) start["cancellable"] );
        Assert.AreEqual( "7", await client.Evaluate( "3 + 4" ) ); // others don't wait for it
        Assert.AreEqual( "7", await work );
        Assert.AreEqual( (string) start["progressId"], (string) (await client.Wait( "progressEnd" ))["progressId"] );
        Assert.AreEqual( "This took more than 5 seconds.", await client.EvaluateError( "{ System.Threading.Thread.Sleep( 6000 ); 1; }" ) );

        await client.Continue();
        await client.WaitForEnd();
        Assert.AreEqual( "Result: 7\n", client.Output( "console" ) );
    }

    [TestMethod]
    [DataRow( "progressId" )]
    [DataRow( "requestId" )]
    public async Task Evaluate_ShouldEnd_WhenItIsCancelled( string by )
    {
        await using var client = await DebugClient.Start( "var x = 5;\nvar passes = new List<int>();\ndebug();\nx;", showsProgress: true );
        await client.WaitForStop();

        var work = client.EvaluateError( "{ x = 6; while ( true ) { passes.Add( 1 ); System.Threading.Thread.Sleep( 5 ); } }", "repl" );
        var start = await client.Wait( "progressStart" );

        await client.Request( "cancel", new JsonObject { [by] = start[by]!.DeepClone() } );

        Assert.AreEqual( "This was cancelled.", await work );
        await client.Wait( "progressEnd" );
        await Task.Delay( 100 );

        // The loop has ended too

        var passes = await client.Evaluate( "passes.Count" );
        await Task.Delay( 100 );
        Assert.AreEqual( passes, await client.Evaluate( "passes.Count" ) );
        Assert.AreEqual( "5", await client.Evaluate( "x" ) );
    }

    [TestMethod]
    public async Task Evaluate_ShouldShowNoProgress_WhenItIsFast()
    {
        await using var client = await DebugClient.Start( "var x = 5;\ndebug();\nx;", showsProgress: true );
        await client.WaitForStop();

        Assert.AreEqual( "6", await client.Evaluate( "x + 1", "repl" ) );
        await client.Request( "cancel", new JsonObject { ["requestId"] = 12345 } ); // it can come too late

        await client.Continue();
        await client.WaitForEnd();
        Assert.DoesNotContain( "progressStart", client.Events.Select( item => (string) item["event"] ) );
    }
}
