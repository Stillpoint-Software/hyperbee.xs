using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

[TestClass]
public class StringFormatParseExtensionTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    public void Compile_ShouldSucceed_WithExtensions()
    {
        var expression = Xs.Parse(
            """
            var x = "hello";
            var y = "!";
            var result = `{x} world{y}`;
            result;
            """ );

        var lambda = Lambda<Func<string>>( expression );

        var compiled = lambda.Compile();
        var result = compiled();

        Assert.AreEqual( "hello world!", result );
    }

    [TestMethod]

    // A hole holds any expression
    [DataRow( "var x = 1; `{x}`;", "1" )]
    [DataRow( "var x = 1; `{ x }`;", "1" )]
    [DataRow( "var x = 1; `{x + 1}`;", "2" )]
    [DataRow( "var x = 1; `{x} {x + 1}`;", "1 2" )]
    [DataRow( "var x = 1; `{x + 1} {x}`;", "2 1" )]
    [DataRow( "var x = 1; `{x}{x}{x * 3}`;", "113" )]
    [DataRow( "`{ \"a\" + 1 }b`;", "a1b" )]
    [DataRow( "`{5}`;", "5" )]
    [DataRow( "var s = \"abc\"; `{s.ToUpper()} {s.Length} {s[1]} {s.Substring( 1, 2 )}`;", "ABC 3 b bc" )]
    [DataRow( "var x = 5; `{( x > 3 ? \"high\" : \"low\" )}`;", "high" )]
    [DataRow( "var x = 5; `{x > 3 ? \"high\" : \"low\"}`;", "high" )]
    [DataRow( "var x = 5; `{x switch { > 3 => \"high\", _ => \"low\" }}`;", "high" )]
    [DataRow( "var l = new List<int> { 1, 5 }; `{l.Where( i => i > 1 ).Sum()} of {l.Sum()}`;", "5 of 6" )]
    [DataRow( "`{new List<int> { 1, 2 }.Count}`;", "2" )]
    [DataRow( "`{new int[] { 1, 2 }.Length}`;", "2" )]
    [DataRow( "var x = 0; var s = `{x++} {x++}`; s + x;", "0 12" )]
    [DataRow( "Func<int, string> f = n => `<{n * 2}>`; f( 4 );", "<8>" )]
    [DataRow( "string s = null; `[{s}] [{s ?? \"none\"}] [{s?.Length}]`;", "[] [none] []" )]
    [DataRow( "`{true} {'c'} {2.5M} {null}`;", "True c 2.5 " )]

    // Text inside a hole
    [DataRow( "`{\"}\"}`;", "}" )]
    [DataRow( "`{\"{\"} {'}'}`;", "{ }" )]
    [DataRow( "`{\"`\"}`;", "`" )]
    [DataRow( "var x = 1; `a{`b{x + 1}`}c`;", "ab2c" )]
    [DataRow( "var x = 1; `{$\"<{x + 1}>\"}`;", "<2>" )]
    [DataRow( "var x = 1; $\"<{`{x + 1}`}>\";", "<2>" )]
    [DataRow( "var x = 1; `{ x /* } */ + 1 }`;", "2" )]

    // The width and the format, as in $"..."
    [DataRow( "var x = 255; `{x:X4}|{x,5}|{x,-5}|{x + 1,6:D4}|`;", "00FF|  255|255  |  0256|" )]

    // The text around the holes
    [DataRow( "``;", "" )]
    [DataRow( "`hello`;", "hello" )]
    [DataRow( "var b = 1; `{{b}}`;", "{b}" )]
    [DataRow( "var b = 1; `{{{b}}}`;", "{1}" )]
    [DataRow( "`{{0}} }}{{`;", "{0} }{" )]
    [DataRow( "var x = 1; `{{0}} {x}`;", "{0} 1" )]
    [DataRow( "var x = 1; `it's \"{x}\"`;", "it's \"1\"" )]
    [DataRow( "var x = 1; `a\\t{x}\\n\\\\{x}\\u0041`;", "a\t1\n\\1A" )]
    [DataRow( "var x = 1; `a\n{x}\n`;", "a\n1\n" )]
    [DataRow( "var x = 1; `//{x}/* */`;", "//1/* */" )]

    // The string is an expression itself
    [DataRow( "var x = 1; `{x + 1}`.Length + `{x}`;", "11" )]
    [DataRow( "var x = 1; \"a\" + `{x + 1}` + \"b\";", "a2b" )]
    [DataRow( "async { `{await Task.FromResult( 5 )}!`; };", "5!" )]
    [DataRow( "async { var s = \"\"; for ( var i = 0; i < 3; i++ ) { s += `{i}:{await Task.FromResult( i * 2 )} `; } s; };", "0:0 1:2 2:4 " )]

    // A block, and a quote of the string itself
    [DataRow( "`{ { var y = 1; y + 1; } }`;", "2" )]
    [DataRow( "var x = 5; `{ if ( x > 3 ) { \"high\"; } else { \"low\"; } }`;", "high" )]
    [DataRow( "var x = 1; `a\\`{x}\\``;", "a`1`" )]
    [DataRow( "$\"a\\\"{1}\\\"\";", "a\"1\"" )]
    [DataRow( "var x = 1; `\\r\\u0001{x}\\u0085é😀`;", "\r\u00011\u0085é😀" )]
    [DataRow( "`{ 1 , 3 }|{ 2 :D2}`;", "  1|02" )]
    [DataRow( "`{DateTime.MinValue:yyyy-MM-dd}`;", "0001-01-01" )]
    [DataRow( "`{\"a\"}{\"b\"}{\"c\"}{\"d\"}{\"e\"}{\"f\"}{\"g\"}{\"h\"}{\"i\"}{\"j\"}{\"k\"}{\"l\"}`;", "abcdefghijkl" )]
    [DataRow( "var x = 1; ( { var x = 2; `{x}`; } ) + `{x}`;", "21" )]
    [DataRow( "var e = enumerable { for ( var i = 0; i < 3; i++ ) { yield `<{i + 1}>`; } }; string.Concat( e );", "<1><2><3>" )]
    public void Hole_ShouldHoldAnExpression( string script, string expected )
    {
        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        Assert.AreEqual( expected, Run( tree, lambda => lambda.Compile()() ), "System" );
        Assert.AreEqual( expected, Run( tree, lambda => lambda.Compile( preferInterpretation: true )() ), "Interpret" );
        Assert.AreEqual( expected, Run( tree, lambda => HyperbeeCompiler.Compile( lambda )() ), "Hyperbee" );
        Assert.AreEqual( expected, Run( ParseBack( text ), lambda => lambda.Compile()() ), text );
    }

    [TestMethod]
    [DataRow( "`{nothere}`;", null )]
    [DataRow( "`{nothere + 1}`;", null )]
    [DataRow( "var x = 1; `{x +}`;", null )]
    [DataRow( "var x = 1; `{x 5}`;", "closing '}'" )]
    [DataRow( "var x = 1; `{x`;", "closing '}'" )]
    [DataRow( "`{}`;", "needs a value" )]
    [DataRow( "`{ }`;", "needs a value" )]
    [DataRow( "`{Console.WriteLine()}`;", "needs a value" )]
    [DataRow( "`a } b`;", "'}}'" )]
    [DataRow( "`a { b`;", null )]
    [DataRow( "`no end", "closing quote" )]
    [DataRow( "`{5} no end", "closing quote" )]
    [DataRow( "var x = 1; `{x.Missing}`;", "Missing" )]
    public void WrongHole_ShouldBeRefused( string script, string message )
    {
        var error = Assert.Throws<Exception>( () => Xs.Parse( script ) );

        Assert.IsNotInstanceOfType<NullReferenceException>( error );
        Assert.IsNotInstanceOfType<FormatException>( error );

        if ( message != null )
            Assert.Contains( message, error.Message );
    }

    [TestMethod]
    public void ToXS_ShouldWriteEachHole()
    {
        var text = Xs.Parse( "var x = 1; `{{a}} {x} {x + 1,5:D2}\\t\\\\`;" ).ToXS( WriterConfig );

        Assert.Contains( @"`{{a}} {x} {x + 1,5:D2}\t\\`", text );
    }

    [TestMethod]
    public void WrongHole_ShouldPointAtTheMistake()
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( "var x = 1;\n`ab {x 5}`;" ) );

        Assert.AreEqual( 2, error.Line );
        Assert.AreEqual( 8, error.Column );
    }

    // Trees that a host makes, which no script gives

    [TestMethod]
    [DataRow( "a {0", 1 )]
    [DataRow( "a {x}", 1 )]
    [DataRow( "a {}", 1 )]
    [DataRow( "a {1}", 1 )]
    [DataRow( "a }", 1 )]
    public void ToXS_ShouldRefuse_AFormatThatIsWrong( string format, int count )
    {
        var values = Enumerable.Range( 0, count ).Select( value => (System.Linq.Expressions.Expression) Constant( value ) ).ToArray();
        var tree = Hyperbee.Expressions.ExpressionExtensions.StringFormat( Constant( format ), values );

        Assert.ThrowsExactly<NotSupportedException>( () => tree.ToXS( WriterConfig ) );
    }

    [TestMethod]
    public void ToXS_ShouldRefuse_AFormatThatIsNotAConstant()
    {
        var format = Variable( typeof( string ), "format" );

        Assert.ThrowsExactly<NotSupportedException>( () => Hyperbee.Expressions.ExpressionExtensions.StringFormat( format, [Constant( 1 )] ).ToXS( WriterConfig ) );
        Assert.ThrowsExactly<NotSupportedException>( () => Hyperbee.Expressions.ExpressionExtensions.StringFormat( Constant( null, typeof( string ) ), [Constant( 1 )] ).ToXS( WriterConfig ) );
    }

    [TestMethod]
    [DataRow( "{1} {0} {1}", "2 1 2" )] // out of order, and used twice
    [DataRow( "{{0}} {0}", "{0} 1" )]
    [DataRow( "none", "none" )]
    public void ToXS_ShouldWriteAFormatOfTheHost( string format, string expected )
    {
        var tree = Hyperbee.Expressions.ExpressionExtensions.StringFormat( Constant( format ), [Constant( 1 ), Constant( 2 )] );

        Assert.AreEqual( expected, Run( ParseBack( tree.ToXS( WriterConfig ) ), lambda => lambda.Compile()() ) );
    }

    [TestMethod]
    public void ToXS_ShouldKeepBraces_OfTextWithoutValues()
    {
        var tree = Hyperbee.Expressions.ExpressionExtensions.StringFormat( Constant( "{0} {" ), Array.Empty<System.Linq.Expressions.Expression>() );

        Assert.AreEqual( "{0} {", Run( tree, lambda => lambda.Compile()() ) );
        Assert.AreEqual( "{0} {", Run( ParseBack( tree.ToXS( WriterConfig ) ), lambda => lambda.Compile()() ) );
    }

    [TestMethod]
    [DataRow( "$\"{true:}\";", "True" )] // no format after the ':'
    [DataRow( "$\"{5:Q0 0}\";", "Q0 5" )] // a format of its own, not the letter Q with a number
    [DataRow( "HostUnit u = new HostMeters(); $\"{u:X}\";", "meters as X" )] // the value can have formats that its type doesn't
    [DataRow( "HostUnit u = new HostUnit(); $\"{u:X}\";", "a unit" )]
    public void Format_ShouldBeAccepted_WhenTheValueCanHaveIt( string script, string expected )
    {
        Assert.AreEqual( expected, Run( Xs.Parse( script ), lambda => lambda.Compile()() ) );
    }

    [TestMethod]
    public void Format_ShouldBeRefused_ForATypeInAnyAssemblyOfDotNet()
    {
        var parser = new XsParser( new XsConfig( XS.Core.TypeResolver.Create( typeof( LinkedList<> ).Assembly ) ) { Extensions = [.. XsExtensions.Extensions()] } );
        var error = Assert.ThrowsExactly<SyntaxException>( () => parser.Parse( "$\"{new LinkedList<int>():Q}\";" ) );

        Assert.Contains( "has no format", error.Message );
    }

    [TestMethod]
    public void Format_ShouldNotMakeALongText_ToCheckIt()
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        Xs.Parse( "$\"{5:N9999999}\";" );

        Assert.IsLessThan( 10_000_000, GC.GetAllocatedBytesForCurrentThread() - before );
    }

    private static object Run( System.Linq.Expressions.Expression tree, Func<System.Linq.Expressions.Expression<Func<object>>, object> run ) =>
        run( Lambda<Func<object>>( Convert( tree, typeof( object ) ) ) ) switch
        {
            Task<string> task => task.GetAwaiter().GetResult(),
            var result => result
        };

    private static System.Linq.Expressions.Expression ParseBack( string text )
    {
        try
        {
            return Xs.Parse( text );
        }
        catch ( Exception ex )
        {
            throw new AssertFailedException( $"Does not parse: {ex.Message}\n{text}" );
        }
    }
}

public class HostUnit
{
    public override string ToString() => "a unit";
}

public class HostMeters : HostUnit, IFormattable
{
    public string ToString( string format, IFormatProvider provider ) => $"meters as {format}";
}
