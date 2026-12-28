
using System.Buffers.Binary;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;  // For PersistedAssemblyBuilder
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

using Hyperbee.Expressions.Compiler;
using Hyperbee.XS;
using Hyperbee.XS.Core;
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

        AnsiConsole.Status()
            .Spinner( Spinner.Known.Default )
            .Start( "Compiling", ctx =>
            {
                ctx.Status( "Parsing..." );

                var expression = Parse( script, config, outputAssemblyName );

                ctx.Status( "Building Types..." );

                var currentFramework = FrameworkLocator.GetCurrentFramework();
                var frameworkPath = FrameworkLocator.GetFrameworkPath();

                AnsiConsole.MarkupInterpolated( $"[purple]Using:[/] {currentFramework} ([grey]{frameworkPath}[/])\n" );

                // Create the PersistedAssemblyBuilder
                // See: https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-reflection-emit-persistedassemblybuilder
                var assemblyBuilder = new PersistedAssemblyBuilder(
                    new AssemblyName( outputAssemblyName ),
                    typeof( object ).Assembly
                );

                // Define a dynamic module
                var moduleBuilder = assemblyBuilder.DefineDynamicModule( outputModuleName );

                // Define a public static class in the assembly
                var typeBuilder = moduleBuilder.DefineType(
                    outputClassName,
                    TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed,
                    typeof( object )
                );

                // Define a public method (that has no parameters)
                var methodBuilder = typeBuilder.DefineMethod(
                    outputMethodName,
                    MethodAttributes.Public | MethodAttributes.Static,
                    expression.Type,
                    Type.EmptyTypes
                );

                ctx.Status( "Compiling to IL..." );

                try
                {
                    HyperbeeCompiler.CompileToMethod( Expression.Lambda( expression ), methodBuilder );
                }
                catch ( NotSupportedException ex )
                {
                    throw new NotSupportedException( $"This script can't be compiled to a file. {ex.Message}", ex );
                }

                // Create the type
                typeBuilder.CreateType();
                AnonymousTypes.Save( moduleBuilder, outputAssemblyName );

                ctx.Status( "Saving..." );

                using var assembly = new MemoryStream();
                assemblyBuilder.Save( assembly );
                TakeOlderFramework( assembly, frameworkPath );

                ctx.Status( "Checking..." );
                var needs = Verify( assembly, frameworkPath );

                File.WriteAllBytes( outputFile, assembly.ToArray() );

                if ( needs.Length > 0 )
                    AnsiConsole.MarkupInterpolated( $"[purple]Needs when it runs:[/] {string.Join( ", ", needs )}\n" );
            } );

        return "Success";
    }

    // The file names the assemblies of .NET with the version that this runs on, and an older .NET would
    // refuse those. The oldest version that XS runs on will do, because a newer .NET takes that too.

    private static void TakeOlderFramework( MemoryStream assembly, string frameworkPath )
    {
        const int OldestVersion = 10;

        assembly.Position = 0;

        using var file = new PEReader( assembly, PEStreamOptions.LeaveOpen );
        var metadata = file.GetMetadataReader();

        var table = file.PEHeaders.MetadataStartOffset + metadata.GetTableMetadataOffset( TableIndex.AssemblyRef );
        var rowSize = metadata.GetTableRowSize( TableIndex.AssemblyRef );
        var row = 0;

        foreach ( var handle in metadata.AssemblyReferences )
        {
            var reference = metadata.GetAssemblyReference( handle );
            var start = table + rowSize * row++;

            if ( reference.Version.Major != Environment.Version.Major || reference.Version.Major <= OldestVersion ||
                 !File.Exists( Path.Combine( frameworkPath, $"{metadata.GetString( reference.Name )}.dll" ) ) )
                continue;

            // A row starts with the four parts of the version

            BinaryPrimitives.WriteUInt64LittleEndian( assembly.GetBuffer().AsSpan( start ), OldestVersion );
        }
    }

    // Compiles every method in the file without running the script, so a file that would fail
    // is never written. Returns the assemblies that the file needs beyond .NET itself.

    private static string[] Verify( MemoryStream assembly, string frameworkPath )
    {
        const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        var context = new AssemblyLoadContext( "xs compile", isCollectible: true );

        Assembly saved = null;

        // The file refers to itself by name for its anonymous types. A reference or package that the
        // script loaded is already in memory.
        context.Resolving += ( _, name ) => saved?.GetName().Name == name.Name ? saved : AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault( loaded => loaded.GetName().Name == name.Name );

        try
        {
            assembly.Position = 0;

            saved = context.LoadFromStream( assembly );

            foreach ( var type in saved.GetTypes() )
            {
                foreach ( var method in type.GetMethods( Declared ).Cast<MethodBase>().Concat( type.GetConstructors( Declared ) ) )
                {
                    if ( !method.IsAbstract && !type.ContainsGenericParameters )
                        RuntimeHelpers.PrepareMethod( method.MethodHandle );
                }
            }

            return
            [
                .. saved.GetReferencedAssemblies()
                    .Select( reference => reference.Name )
                    .Where( name => name != saved.GetName().Name && !File.Exists( Path.Combine( frameworkPath, $"{name}.dll" ) ) )
                    .Order()
            ];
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

    private static Expression Parse( string script, XsConfig config, string assemblyName = null )
    {
        var warnings = new List<XsWarning>();
        var expression = new XsParser( config ).Parse( script, null, new XsCompileOptions { Warnings = warnings, AssemblyName = assemblyName } );

        Show( warnings );
        return expression;
    }

    internal static void Show( IEnumerable<XsWarning> warnings )
    {
        foreach ( var warning in warnings )
            AnsiConsole.MarkupInterpolated( $"[yellow]Warning: {warning}[/]\n" );
    }

    internal static string Execute( string script, XsConfig config = null )
    {
        var expression = Parse( script, config );

        var lambda = Expression.Lambda( expression );
        var compiled = HyperbeeCompiler.Compile( lambda );
        var result = StateExtensions.WaitForResultAsync( compiled.DynamicInvoke() ).GetAwaiter().GetResult();

        return StateExtensions.Describe( result );
    }

    internal static string Show( string script, XsConfig config = null )
    {
        var expression = Parse( script, config );

        return expression?.ToExpressionString() ?? "null";
    }
}

