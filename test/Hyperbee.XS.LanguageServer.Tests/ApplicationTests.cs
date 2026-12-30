using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Tests;

// The types that a launch configuration gives a script: those of an application, of references and of packages.

[TestClass]
public class ApplicationTests
{
    private const string Orders = "SampleHost.Core.IOrders orders = inject<SampleHost.Core.IOrders>;\n";

    private readonly string _folder = Directory.CreateTempSubdirectory( "xs-types-" ).FullName;

    // Nothing holds the files, so this works at once

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete( _folder, recursive: true );

    [TestMethod]
    public void Application_ShouldGiveItsTypes()
    {
        CopySample();
        var document = Open( new LaunchTypes { Application = "Hyperbee.XS.DebugAdapter.SampleHost.dll" } );

        Assert.HasCount( 1, new ScriptDocument().Analyze( $"{Orders}orders.Count( 1 );" ) );

        Assert.IsEmpty( document.Analyze( $"{Orders}orders.Count( 1 );" ) );
        Assert.IsEmpty( document.Analyze( $"using Humanizer;\n{Orders}\"a\".Humanize( ( (SampleHost.Orders) orders ).Casing );" ) ); // a package of the application
        Assert.AreEqual( ProblemSeverity.Error, document.Analyze( $"{Orders}orders.Nothing;" ).Single().Severity );
        Assert.Contains( "Count", Members( document, $"{Orders}orders." ) );
        Assert.Contains( "XsServices", Members( document, "SampleHost." ) );
    }

    [TestMethod]
    [DataRow( "Hyperbee.XS.DebugAdapter.SampleHost.dll" )]
    [DataRow( "Hyperbee.XS.DebugAdapter.SampleHost.dll|Hyperbee.XS.DebugAdapter.SampleHost.Core.dll" )]
    public void References_ShouldGiveTheirTypes( string files )
    {
        CopySample();
        var document = Open( new LaunchTypes { References = files.Split( '|' ) } );

        Assert.IsEmpty( document.Analyze( "var host = typeof( SampleHost.XsServices );\nSampleHost.Orders orders = null;\norders.Count( 1 );" ) );

        if ( files.Contains( '|' ) )
            Assert.IsEmpty( document.Analyze( "SampleHost.Orders orders = null;\nSampleHost.Core.IOrders same = orders;" ) );
    }

    [TestMethod]
    public void Reference_ShouldHaveTheTypesOfTheApplication()
    {
        CopySample();
        var document = Open( new LaunchTypes { Application = "Hyperbee.XS.DebugAdapter.SampleHost.dll", References = ["Hyperbee.XS.DebugAdapter.SampleHost.Core.dll"] } );

        Assert.IsEmpty( document.Analyze( $"{Orders}( (SampleHost.Orders) orders ).Name;" ) );
    }

    [TestMethod]
    public void Package_ShouldBeUsed_WhenItIsInstalled()
    {
        const string Code = "Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsTrue( true );";

        var document = Open( new LaunchTypes { Packages = ["MSTest.TestFramework"] } );

        Assert.IsEmpty( document.Analyze( Code ) );
        Assert.IsEmpty( document.Analyze( Code ) );
    }

    // As in the debugger, the package and the application have the same types

    [TestMethod]
    [DataRow( "package Humanizer.Core:\"3.0.10\";\n", null )]
    [DataRow( "", "Humanizer.Core:3.0.10" )]
    public void Package_ShouldHaveTheTypesOfTheApplication_WhenBothUseIt( string line, string? package )
    {
        CopySample();

        var code = $"{line}using Humanizer;\n{Orders}var casing = ( (SampleHost.Orders) orders ).Casing;\n\"a\".Humanize( casing );\nLetterCasing same = casing;\nsame == LetterCasing.Title;";
        var old = Use( code );

        for ( var i = 0; i < 20 && old.IsAlive; i++ )
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.IsFalse( old.IsAlive );

        [MethodImpl( MethodImplOptions.NoInlining )]
        WeakReference Use( string code )
        {
            var before = AssemblyLoadContext.All.ToHashSet();
            var document = Open( new LaunchTypes { Application = "Hyperbee.XS.DebugAdapter.SampleHost.dll", Packages = package == null ? [] : [package] } );

            Assert.AreEqual( "", string.Join( "\n", document.Analyze( code ).Select( problem => problem.Message ) ) );

            // Another package that uses this one would give the script the types of a second copy

            var copies = AssemblyLoadContext.All.Except( before ).SelectMany( context => context.Assemblies ).Where( assembly => assembly.GetName().Name == "Humanizer" );
            Assert.HasCount( 1, copies.Distinct() );

            Assert.HasCount( 1, Members( document, $"{code}\nLetterCasing." ).Where( name => name == "Title" ) );
            Assert.HasCount( 1, Members( document, $"{code}\nLetterCas" ).Where( name => name == "LetterCasing" ) );

            return new WeakReference( AssemblyLoadContext.All.Single( context => context.Name == document.ContextName ) );
        }
    }

    // What is missing matters only when the script has an error

    [TestMethod]
    [DataRow( "nothing.dll", null, null, "The application 'nothing.dll' does not exist. Build it first." )]
    [DataRow( null, "nothing.dll", null, "The reference 'nothing.dll' does not exist." )]
    [DataRow( null, null, "No.Such.Package.Of.Xs:1.2.3", "The package 'No.Such.Package.Of.Xs:1.2.3' is not on this computer. Run the script once to download it." )]
    [DataRow( "text.dll", null, null, "The application 'text.dll' can't be loaded. " )]
    public void Missing_ShouldBeSaid_WithAnError( string? application, string? reference, string? package, string message )
    {
        File.WriteAllText( Path.Combine( _folder, "text.dll" ), "text" );

        var document = Open( new LaunchTypes { Name = "mine", Application = application, References = reference == null ? [] : [reference], Packages = package == null ? [] : [package] } );

        Assert.IsEmpty( document.Analyze( "var x = 1;" ) );

        var problems = document.Analyze( "var x = 1;\nShop.Item.Name;" );

        Assert.HasCount( 2, problems );
        Assert.AreEqual( ProblemSeverity.Error, problems[0].Severity );
        Assert.AreEqual( ProblemSeverity.Warning, problems[1].Severity );
        Assert.StartsWith( $"The launch configuration 'mine' could not give all its types. {message}", problems[1].Message );
        Assert.AreEqual( (0, "var x = 1;".Length), (problems[1].Start, problems[1].End) );
    }

    // An application that is built while the script is open

    [TestMethod]
    public void Application_ShouldBeReadAgain_WhenItWasBuilt()
    {
        var document = Open( new LaunchTypes { Application = "Shop.dll" } );
        Assert.HasCount( 2, document.Analyze( "Shop.Item.First;" ) );

        Build( "First" );
        Assert.IsFalse( document.ReadChangedFiles() ); // it can still be written
        Assert.IsTrue( document.ReadChangedFiles() );
        Assert.IsFalse( document.ReadChangedFiles() );
        Assert.IsEmpty( document.Analyze( "Shop.Item.First;" ) );

        Build( "Second" );
        Assert.IsFalse( document.ReadChangedFiles() );
        Assert.IsTrue( document.ReadChangedFiles() );
        Assert.HasCount( 1, document.Analyze( "Shop.Item.First;" ) );
        Assert.IsEmpty( document.Analyze( "Shop.Item.Second;" ) );

        // A clean build leaves nothing for a moment

        File.Delete( Path.Combine( _folder, "Shop.dll" ) );
        Assert.IsFalse( document.ReadChangedFiles() );
        Assert.IsFalse( document.ReadChangedFiles() );
        Assert.IsEmpty( document.Analyze( "Shop.Item.Second;" ) );
    }

    [TestMethod]
    public void Application_ShouldLeaveMemory_WhenItWasBuiltAgain()
    {
        Build( "First" );
        var document = Open( new LaunchTypes { Application = "Shop.dll" } );
        var old = Use( document );

        Build( "Second" );
        document.ReadChangedFiles();
        Assert.IsTrue( document.ReadChangedFiles() );
        Assert.IsEmpty( document.Analyze( "Shop.Item.Second;" ) );

        for ( var i = 0; i < 20 && old.IsAlive; i++ )
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.IsFalse( old.IsAlive );

        [MethodImpl( MethodImplOptions.NoInlining )]
        static WeakReference Use( ScriptDocument document )
        {
            Assert.IsEmpty( document.Analyze( "var x = Shop.Item.First;\nvar f = ( Shop.Item item ) => item;\nnew { x };" ) );
            Assert.Contains( "First", Members( document, "Shop.Item." ) );

            return new WeakReference( AssemblyLoadContext.All.Single( context => context.Name == document.ContextName ) );
        }
    }

    [TestMethod]
    public void Application_ShouldNotRun()
    {
        Build( "First" );
        var document = Open( new LaunchTypes { Application = "Shop.dll" } );

        Assert.IsEmpty( document.Analyze( "var a = Shop.Item.First + Shop.Item.First;\nnew Shop.Item();" ) );
        Assert.Contains( "First", Members( document, "Shop.Item." ) );
        Assert.AreEqual( "int Item.First", document.Describe( "Shop.Item.First;", 12 )?.Text );
        Assert.IsNull( Environment.GetEnvironmentVariable( $"XS_RAN_{Path.GetFileName( _folder )}" ) );
    }

    private ScriptDocument Open( LaunchTypes types )
    {
        var document = new ScriptDocument();
        document.Use( types with { Folder = _folder } );
        return document;
    }

    private static string[] Members( ScriptDocument document, string text ) => [.. document.Complete( text, text.Length ).Items.Select( item => item.Name )];

    private void CopySample()
    {
        var parts = AppContext.BaseDirectory.TrimEnd( Path.DirectorySeparatorChar ).Split( Path.DirectorySeparatorChar );
        var source = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../Hyperbee.XS.DebugAdapter.SampleHost/bin", parts[^2], parts[^1] ) );

        foreach ( var file in Directory.GetFiles( source ) )
            File.Copy( file, Path.Combine( _folder, Path.GetFileName( file ) ) );
    }

    // An assembly with a class Shop.Item, whose static field has a name. Its code would leave a mark.

    private void Build( string field )
    {
        var assembly = new PersistedAssemblyBuilder( new AssemblyName( "Shop" ) { Version = new Version( 1, 0, 0, 0 ) }, typeof( object ).Assembly );
        var type = assembly.DefineDynamicModule( "Shop" ).DefineType( "Shop.Item", TypeAttributes.Public | TypeAttributes.Class );

        type.DefineField( field, typeof( int ), FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.InitOnly );
        type.DefineDefaultConstructor( MethodAttributes.Public );

        var code = type.DefineTypeInitializer().GetILGenerator();
        code.Emit( OpCodes.Ldstr, $"XS_RAN_{Path.GetFileName( _folder )}" );
        code.Emit( OpCodes.Ldstr, "yes" );
        code.Emit( OpCodes.Call, typeof( Environment ).GetMethod( nameof( Environment.SetEnvironmentVariable ), [typeof( string ), typeof( string )] )! );
        code.Emit( OpCodes.Ret );

        type.CreateType();

        var path = Path.Combine( _folder, "Shop.dll" );
        assembly.Save( path );
        File.SetLastWriteTimeUtc( path, new DateTime( 2020, 1, 1 + field.Length, 0, 0, 0, DateTimeKind.Utc ) ); // two builds in one test can be too close
    }
}
