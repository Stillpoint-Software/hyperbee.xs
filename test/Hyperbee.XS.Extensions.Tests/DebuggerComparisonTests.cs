using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A debugger must not change what a script does. These tests run every script of the comparison with C#
/// without a debugger, and with one that stops at each statement and sets each variable to the value that it has.
/// </summary>
[TestClass]
public class DebuggerComparisonTests
{
    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create(
        typeof( object ).Assembly, typeof( Enumerable ).Assembly, typeof( HashSet<> ).Assembly, typeof( System.Collections.Immutable.ImmutableArray ).Assembly, typeof( Queryable ).Assembly, typeof( Expression ).Assembly, typeof( DebuggerComparisonTests ).Assembly ) )
    {
        Extensions = [.. XsExtensions.Extensions()]
    } );

    private static readonly (string Name, Func<Expression<Func<object>>, Func<object>> Compile)[] Compilers =
    [
        ("Hyperbee", tree => HyperbeeCompiler.Compile( tree )),
        ("System", tree => tree.Compile())
    ];

    // Each list of cases, so that a new one is a part of this too

    public static IEnumerable<object[]> CaseLists() =>
        from type in typeof( DebuggerComparisonTests ).Assembly.GetTypes()
        where type.Name.StartsWith( "CSharp", StringComparison.Ordinal )
        from field in type.GetFields( BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic )
        where field.FieldType == typeof( (string, string)[] )
        orderby type.Name, field.Name
        select new object[] { type.Name, field.Name };

    [TestMethod]
    public void CaseLists_ShouldBeFound() => Assert.IsGreaterThan( 25, CaseLists().Count() );

    [TestMethod]
    [DynamicData( nameof( CaseLists ) )]
    public void Script_ShouldDoTheSame_WithADebugger( string type, string list )
    {
        var field = typeof( DebuggerComparisonTests ).Assembly.GetType( $"{typeof( DebuggerComparisonTests ).Namespace}.{type}" )!.GetField( list, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic )!;
        var differences = new List<string>();

        foreach ( var (setup, result) in ((string, string)[]) field.GetValue( null )! )
        {
            var directives = "";

            if ( $"{setup}{result}".Contains( "Immutable" ) )
                directives += "using System.Collections.Immutable; ";

            if ( $"{setup}{result}".Contains( "Expression" ) )
                directives += "using System.Linq.Expressions; ";

            Compare( $"{directives}{setup} {result};" );
            Compare( $"{directives}var run = () => {{ {setup} {result}; }}; run();" );
        }

        Assert.HasCount( 0, differences, string.Join( "\n", differences ) );

        void Compare( string script )
        {
            var stops = 0;
            var debugger = new XsDebugger
            {
                BreakMode = BreakMode.Statements,
                FunctionHandler = _ => { },
                Handler = stop =>
                {
                    stops++;
                    SetToTheSame( stop );
                }
            };

            var (expected, plain) = Read( script, null );
            var (actual, debugged) = Read( script, debugger );

            if ( expected == actual && plain != null )
            {
                foreach ( var (name, compile) in Compilers )
                {
                    expected = Run( plain, compile );
                    actual = Run( debugged, compile );

                    if ( expected != actual || stops == 0 )
                        differences.Add( $"[{name}] {script}   without: {expected}   with: {actual}   stops: {stops}" );
                }
            }
            else if ( expected != actual )
            {
                differences.Add( $"[Parse] {script}   without: {expected}   with: {actual}" );
            }
        }
    }

    private static void SetToTheSame( DebugBreak stop )
    {
        foreach ( var (name, value) in stop.Variables.ToArray() )
        {
            try
            {
                stop.SetVariable( name, value );
            }
            catch ( ArgumentException exception ) when ( exception.Message.Contains( "can't be changed" ) )
            {
                // A const or a using variable
            }
        }
    }

    // The type and the warnings of a script, or its error

    private static (string Text, Expression Tree) Read( string script, XsDebugger debugger )
    {
        var warnings = new List<XsWarning>();

        try
        {
            var tree = Xs.Parse( script, null, new XsCompileOptions { Debugger = debugger, Warnings = warnings } );
            return ($"{tree.Type} {string.Join( "|", warnings.Select( warning => $"{warning.Line}:{warning.Column} {warning.Message}" ) )}", tree);
        }
        catch ( SyntaxException exception )
        {
            return (exception.Message, null);
        }
    }

    private static string Run( Expression tree, Func<Expression<Func<object>>, Func<object>> compile ) =>
        CSharpOracle.Describe( tree.Type, compile( Expression.Lambda<Func<object>>( Expression.Convert( tree, typeof( object ) ) ) ) );
}
