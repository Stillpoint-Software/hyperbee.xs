
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;  // For PersistedAssemblyBuilder
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

using Hyperbee.XS;
using Hyperbee.XS.Core.Writer;
using Spectre.Console;

namespace Hyperbee.Xs.Cli.Commands;

internal static class Script
{

    internal static string Compile(
        string script,
        string outputAssemblyName,
        string outputFile,
        string outputModuleName = null,
        string outputClassName = null,
        string outputMethodName = null,
        XsConfig config = null )
    {
        outputAssemblyName ??= Path.GetFileNameWithoutExtension( outputFile );
        outputModuleName ??= "DynamicModule";
        outputClassName ??= "DynamicClass";
        outputMethodName ??= "DynamicMethod";

        var parser = new XsParser( config );

        AnsiConsole.Status()
            .Spinner( Spinner.Known.Default )
            .Start( "Compiling", ctx =>
            {
                ctx.Status( "Parsing..." );

                var expression = parser.Parse( script );

                ctx.Status( "Building Types..." );

                var currentFramework = FrameworkLocator.GetCurrentFramework();
                var frameworkPath = FrameworkLocator.GetFrameworkPath();
                var resolver = new PathAssemblyResolver( Directory.GetFiles( frameworkPath, "*.dll" ) );

                AnsiConsole.MarkupInterpolated( $"[purple]Using:[/] {currentFramework} ([grey]{frameworkPath}[/])\n" );

                using MetadataLoadContext context = new MetadataLoadContext( resolver );
                var coreAssembly = context.CoreAssembly;

                // Create the PersistedAssemblyBuilder
                // See: https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-reflection-emit-persistedassemblybuilder
                var assemblyBuilder = new PersistedAssemblyBuilder(
                    new AssemblyName( outputAssemblyName ),
                    coreAssembly
                );

                // Define a dynamic module
                var moduleBuilder = assemblyBuilder.DefineDynamicModule( outputModuleName );

                // Define a public static class in the assembly
                var typeBuilder = moduleBuilder.DefineType(
                    outputClassName,
                    TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed,
                    coreAssembly.GetType( typeof( object ).FullName )
                );

                // Define a public method (that has no parameters)
                var methodBuilder = typeBuilder.DefineMethod(
                    outputMethodName,
                    MethodAttributes.Public | MethodAttributes.Static,
                    coreAssembly.GetType( expression.Type.FullName ), // expression.Type,
                    Type.EmptyTypes
                );

                // Get an ILGenerator and emit a body for the expression
                var il = methodBuilder.GetILGenerator();
                var lambda = Expression.Lambda( expression );

                ctx.Status( "Compiling to IL..." );

                try
                {
                    FastExpressionCompiler.ExpressionCompiler.CompileFastToIL( lambda, il );
                }
                catch ( InvalidCastException ex ) // it needs a runtime IL generator for loops
                {
                    throw new NotSupportedException( "This script can't be compiled to a file. Loops aren't supported.", ex );
                }

                // Create the type
                typeBuilder.CreateType();

                ctx.Status( "Saving..." );

                using var assembly = new MemoryStream();
                assemblyBuilder.Save( assembly );

                ctx.Status( "Checking..." );
                Verify( assembly, outputClassName, outputMethodName );

                File.WriteAllBytes( outputFile, assembly.ToArray() );
            } );

        return "Success";
    }

    // Some expressions can't be saved: a list initializer or an async block gives a file that
    // fails when it runs. Compiling the method finds that without running the script.

    private static void Verify( MemoryStream assembly, string className, string methodName )
    {
        var context = new AssemblyLoadContext( "xs compile", isCollectible: true );

        try
        {
            assembly.Position = 0;

            var method = context.LoadFromStream( assembly )
                .GetType( className, throwOnError: true )!
                .GetMethod( methodName, BindingFlags.Public | BindingFlags.Static )!;

            RuntimeHelpers.PrepareMethod( method.MethodHandle );
        }
        catch ( Exception ex )
        {
            throw new NotSupportedException( $"This script can't be compiled to a file. {ex.Message}", ex );
        }
        finally
        {
            context.Unload();
        }
    }

    public static class FrameworkLocator
    {
        public static string GetFrameworkPath() => RuntimeEnvironment.GetRuntimeDirectory();

        public static string GetCurrentFramework()
        {
            var frameworkDescription = RuntimeInformation.FrameworkDescription;
            var version = frameworkDescription.Split( ' ' ).LastOrDefault();
            return version ?? "Unknown";
        }
    }


    // An error that the script throws arrives inside a TargetInvocationException

    internal static string ErrorMessage( Exception ex ) => (ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message;

    internal static string Execute( string script, XsConfig config = null )
    {
        var parser = new XsParser( config );

        var expression = parser.Parse( script );

        var lambda = Expression.Lambda( expression );
        var compiled = lambda.Compile();
        var result = compiled.DynamicInvoke();

        return result?.ToString() ?? "null";
    }

    internal static string Show( string script, XsConfig config = null )
    {
        var parser = new XsParser( config );

        var expression = parser.Parse( script );

        return expression?.ToExpressionString() ?? "null";
    }
}

