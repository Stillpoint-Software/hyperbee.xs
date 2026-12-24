using System.Linq.Expressions;
using Hyperbee.XS.Core;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Runs every pair of number types through every operator, in XS and in C#, and expects the same
/// value, the same type, and the same pairs to be refused.
/// </summary>
[TestClass]
public class CSharpNumberTests
{
    private static readonly string[] Types =
    [
        "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong", "char", "float", "double", "decimal",
        "int?", "byte?", "double?", "bool", "string", "DayOfWeek", "DayOfWeek?", "object"
    ];

    private static readonly string[] Operators =
        ["+", "-", "*", "/", "%", "<<", ">>", "<", "<=", ">", ">=", "==", "!=", "&", "|", "^", "??"];

    private static readonly string[] Constants =
        ["1", "-1", "0", "200", "70000", "3000000000", "5L", "5U", "5UL", "1.5", "1.5F", "1.5M", "'a'", "null", "\"a\"", "DayOfWeek.Friday"];

    private static string Value( string type, bool second ) => type.TrimEnd( '?' ) switch
    {
        "char" => second ? "'c'" : "'x'",
        "bool" => second ? "true" : "false",
        "string" => second ? "\"b\"" : "\"a\"",
        "DayOfWeek" => second ? "DayOfWeek.Monday" : "DayOfWeek.Friday",
        _ => second ? "2" : "7"
    };

    [TestMethod]
    public void Operator_ShouldMatchCSharp_ForVariables()
    {
        Compare(
            from left in Types
            from right in Types
            from op in Operators
            select ($"{left} a = {Value( left, false )}; {right} b = {Value( right, true )};", $"a {op} b") );
    }

    [TestMethod]
    public void Operator_ShouldMatchCSharp_ForAVariableAndAConstant()
    {
        Compare(
            from type in Types
            from constant in Constants
            from op in Operators
            where op != "??"
            where constant != "null" || type is not ("object" or "bool") // C# gives text for object + null
            from isFirst in new[] { true, false }
            select ($"{type} a = {Value( type, false )};", isFirst ? $"{constant} {op} a" : $"a {op} {constant}") );
    }

    [TestMethod]
    public void Assignment_ShouldMatchCSharp()
    {
        Compare(
            from left in Types
            from right in Types
            from op in new[] { "=", "+=", "-=", "*=", "/=", "%=", "<<=", ">>=", "&=", "|=", "^=" }
            select ($"{left} a = {Value( left, false )}; {right} b = {Value( right, true )}; a {op} b;", "a") );
    }

    [TestMethod]
    public void ConstantAssignment_ShouldMatchCSharp()
    {
        Compare(
            from type in Types
            from constant in Constants
            from op in new[] { "=", "+=", "-=", "<<=", "&=" }
            where constant != "null" || op == "="
            select ($"{type} a = {Value( type, false )}; a {op} {constant};", "a") );
    }

    [TestMethod]
    public void Cast_ShouldMatchCSharp()
    {
        Compare(
            from left in Types
            from right in Types
            select ($"{right} b = {Value( right, true )};", $"({left}) b") );
    }

    [TestMethod]
    public void Choice_ShouldMatchCSharp()
    {
        Compare(
            from left in Types
            from right in Types
            from test in new[] { "true", "false" }
            select ($"{left} a = {Value( left, false )}; {right} b = {Value( right, true )}; bool t = {test};", "t ? a : b") );
    }

    [TestMethod]
    public void Unary_ShouldMatchCSharp()
    {
        Compare(
            from type in Types
            from expression in new[] { "-a", "~a", "!a", "a++", "a--", "++a", "--a" }
            where expression != "!a" || type == "bool" // XS gives the bits of a number their opposite, as "~" does
            from after in new[] { false, true }
            where !after || expression.Length == 3
            select ($"{type} a = {Value( type, false )};" + (after ? $" {expression};" : ""), after ? "a" : expression) );
    }

    [TestMethod]
    public void Argument_ShouldMatchCSharp()
    {
        Compare(
            from type in Types
            from call in new[] { "Math.Abs( {0} )", "Math.Sqrt( {0} )", "Math.Max( {0}, 2L )", "Math.Max( 1, {0} )", "Convert.ToString( {0} )", "String.Format( \"{{0}}\", {0} )", "new TimeSpan( {0} )", "String.Concat( {0}, {0} )", "TimeSpan.FromTicks( {0} )", "new Decimal( {0} )" }
            where call != "Math.Max( 1, {0} )" || type is not ("byte" or "sbyte" or "short" or "ushort" or "char") // C# can't choose between int and short here
            select ($"{type} a = {Value( type, false )};", string.Format( call, "a" )) );
    }

    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create( typeof( object ).Assembly, typeof( Enumerable ).Assembly ) ) );

    private static void Compare( IEnumerable<(string Setup, string Result)> source )
    {
        var cases = source.Distinct().ToArray();
        var expected = CSharpOracle.Run( cases );
        var differences = new List<string>();

        for ( var i = 0; i < cases.Length; i++ )
        {
            var (setup, result) = cases[i];
            var actual = Script( $"{setup} {result};" );

            if ( actual != expected[i] )
                differences.Add( $"{setup} {result}   C#: {expected[i]}   XS: {actual}" );
        }

        if ( Environment.GetEnvironmentVariable( "XS_DIFF" ) is { } path )
            File.AppendAllLines( path, differences );

        Assert.HasCount( 0, differences, $"{differences.Count} of {cases.Length} differ:\n{string.Join( "\n", differences.Take( 40 ) )}" );
    }

    private static string Script( string script )
    {
        Expression tree;

        try
        {
            tree = Xs.Parse( script );
        }
        catch ( Exception )
        {
            return "refused";
        }

        return CSharpOracle.Describe( tree.Type, () => Lambda<Func<object>>( Convert( tree, typeof( object ) ) ).Compile()() );
    }
}
