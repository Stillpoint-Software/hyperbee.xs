using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Runs code with the C# compiler, so that a test can expect what C# gives.
/// </summary>
internal static class CSharpOracle
{
    /// <summary>
    /// Describes a result by its static type and its value, or by what it throws.
    /// </summary>
    public static string Describe( Type type, Func<object> run )
    {
        try
        {
            return $"{type} {Text( run() )}";
        }
        catch ( Exception ex )
        {
            return $"throws {(ex is TargetInvocationException ? ex.InnerException! : ex).GetType().Name}";
        }
    }

    private static string Text( object value ) => value switch
    {
        null => "null",
        string text => $"\"{text}\"",
        System.Collections.IEnumerable items => $"[{string.Join( ", ", items.Cast<object>().Select( Text ) )}]",
        _ => value.ToString()
    };

    // One class with a method for each case. The ones that C# refuses are found by their errors,
    // and left out of the class that runs.

    public static string[] Run( (string Setup, string Result)[] cases )
    {
        var refused = new HashSet<int>();

        while ( true )
        {
            var source = new StringBuilder( "using System; using System.Collections.Generic; using System.Collections.Immutable; using System.Linq; using System.Linq.Expressions; using Hyperbee.XS.Extensions.Tests; public static class Cases { static object Of<T>( T value, out Type type ) { type = typeof( T ); return value; }\n" );

            for ( var i = 0; i < cases.Length; i++ )
                source.AppendLine( refused.Contains( i ) ? "" : $"public static object M{i}( out Type type ) {{ {cases[i].Setup} return Of( {cases[i].Result}, out type ); }}" );

            source.Append( '}' );

            var compilation = CSharpCompilation.Create(
                "cases" + Guid.NewGuid().ToString( "N" ),
                [CSharpSyntaxTree.ParseText( source.ToString() )],
                ((string) AppContext.GetData( "TRUSTED_PLATFORM_ASSEMBLIES" ))!
                    .Split( Path.PathSeparator )
                    .Append( typeof( CSharpOracle ).Assembly.Location )
                    .Distinct()
                    .Select( path => MetadataReference.CreateFromFile( path ) ),
                new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary, checkOverflow: false ) );

            using var stream = new MemoryStream();
            var result = compilation.Emit( stream );

            if ( !result.Success )
            {
                var before = refused.Count;

                foreach ( var error in result.Diagnostics.Where( diagnostic => diagnostic.Severity == DiagnosticSeverity.Error ) )
                    refused.Add( error.Location.GetLineSpan().StartLinePosition.Line - 1 );

                Assert.IsGreaterThan( before, refused.Count, string.Join( "\n", result.Diagnostics.Take( 5 ) ) );
                continue;
            }

            var type = Assembly.Load( stream.ToArray() ).GetType( "Cases" )!;

            return [.. cases.Select( ( _, i ) => refused.Contains( i ) ? "refused" : Invoke( type.GetMethod( $"M{i}" )! ) )];
        }

        static string Invoke( MethodInfo method )
        {
            var arguments = new object[1];
            object value = null;
            var described = Describe( null, () => value = method.Invoke( null, arguments ) );

            return described.StartsWith( "throws" ) ? described : Describe( (Type) arguments[0], () => value );
        }
    }
}
