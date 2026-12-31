#if !NETSTANDARD_ASSET
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using Hyperbee.XS.Tests.PackageRestore;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Scripts, and their async and enumerable blocks, that use a library of another load context than the default one.
/// </summary>
[TestClass]
public class LibraryBlockTests
{
    public enum Source
    {
        File,
        Package,
        Host,
        CollectibleHost
    }

    public enum Compiler
    {
        Hyperbee,
        System,
        Interpreter
    }

    // Each script gives 20 with version 1 of the library and 30 with version 2. The assembly of 2.0.1 says it is
    // version 1.0.0, as many libraries keep the version of their assembly.

    private static readonly string[] Scripts =
    [
        "Tools.Scale( 10 );",
        "var a = new int[1]; System.Threading.Interlocked.Add( ref a[0], Tools.Scale( 10 ) ); a[0];",
        "var t = 1; try { t += int.Parse( \"x\" ); } catch when ( t > 0 ) { t = Tools.Make( 10 ).Value; } t;",
        "async { Tools.Scale( 10 ); };",
        "async { await Task.Delay( 1 ); Tools.Scale( 10 ); };",
        "async { var item = Tools.Make( 10 ); await Task.Delay( 1 ); item.Value; };",
        "async { (await Task.FromResult( Tools.Make( 10 ) )).Value; };",
        "async { await Task.Delay( 1 ); Tools.Make( 10 ); };",
        "async { var items = new List<Item>(); await Task.Delay( 1 ); items.Add( Tools.Make( 10 ) ); items[0].Value; };",
        "async { await async { await Task.Delay( 1 ); Tools.Make( 10 ); }; };",
        "async { var sum = 0; foreach( var item in enumerable { yield Tools.Make( 10 ); } ) { await Task.Delay( 1 ); sum += item.Value; } sum; };",
        "var f = ( int x ) => async { await Task.Delay( 1 ); Tools.Make( x ); }; f( 10 );",
        "enumerable { yield Tools.Scale( 10 ); };",
        "enumerable { var item = Tools.Make( 10 ); yield item.Value; };",
        "enumerable { yield Tools.Make( 10 ); };",
        "enumerable { var task = async { await Task.Delay( 1 ); Tools.Make( 10 ); }; yield task.Result; };"
    ];

    private static readonly string Root = Path.Combine( Path.GetTempPath(), "xs-library-blocks", Guid.NewGuid().ToString( "N" ) );
    private static readonly PackageFeed Feed = new( Path.Combine( Root, "feed" ) );

    [ClassInitialize]
    public static void Initialize( TestContext _ )
    {
        AddLibrary( "Tools", "1.0.0", GetToolsSource( 2 ) );
        AddLibrary( "Tools", "2.0.0", GetToolsSource( 3 ) );
        AddLibrary( "Tools", "2.0.1", GetToolsSource( 3 ), assemblyVersion: "1.0.0" );
        AddLibrary( "Other", "1.0.0", "public class Part { public int Number => 5; } public static class Others { public static Part Get() => new Part(); }" );
        AddLibrary( "Tools", "3.0.0", "public class Part { public int Number => 5; } public static class Others { public static Part Get() => new Part(); }", assemblyVersion: "1.0.0" );
    }

    [ClassCleanup]
    public static void Cleanup()
    {
        try
        {
            Directory.Delete( Root, true );
        }
        catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
        {
            // The libraries stay in use until the process ends.
        }
    }

    public static IEnumerable<object[]> Cases =>
        from version in new[] { "2.0.0", "2.0.1" }
        from source in Enum.GetValues<Source>()
        from compiler in Enum.GetValues<Compiler>()
        from script in Scripts
        select new object[] { version, source, compiler, script };

    [TestMethod]
    [DynamicData( nameof( Cases ) )]
    public void Block_ShouldUseTheLibraryOfItsScript( string version, Source source, Compiler compiler, string script )
    {
        var first = Load( source, "Tools", "1.0.0" );
        var second = Load( source, "Tools", version );

        Assert.AreEqual( 20, Run( first, compiler, script ) );
        Assert.AreEqual( 30, Run( second, compiler, script ) );
        Assert.AreEqual( 20, Run( first, compiler, script ) );
    }

    [TestMethod]
    [DataRow( Compiler.Hyperbee )]
    [DataRow( Compiler.System )]
    [DataRow( Compiler.Interpreter )]
    public void Block_ShouldUseAPackage_OfADirective( Compiler compiler )
    {
        const string script = "using System.Threading.Tasks; async { var item = Tools.Make( 10 ); await Task.Delay( 1 ); item; };";

        foreach ( var (version, expected) in new[] { ("1.0.0", 20), ("2.0.0", 30), ("2.0.1", 30) } )
        {
            var manager = CreateManager();

            manager.AddSource( Feed.Path );
            Assert.AreEqual( expected, Run( manager, compiler, $"package Tools:\"{version}\"; {script}" ) );
        }
    }

    // One block, libraries of two load contexts

    [TestMethod]
    [DataRow( Compiler.Hyperbee, false )]
    [DataRow( Compiler.Hyperbee, true )]
    [DataRow( Compiler.System, false )]
    [DataRow( Compiler.System, true )]
    [DataRow( Compiler.Interpreter, false )]
    [DataRow( Compiler.Interpreter, true )]
    public void Block_ShouldUseTwoLibraries_OfTwoContexts( Compiler compiler, bool collectible )
    {
        foreach ( var (version, expected) in new[] { ("1.0.0", 25), ("2.0.0", 35), ("2.0.1", 35) } )
        {
            var manager = new ReferenceManager().AddReference( LoadInHost( "Tools", version, collectible ), LoadInHost( "Other", "1.0.0", collectible ) );

            Assert.AreEqual( expected, Run( manager, compiler, "async { Tools.Scale( 10 ) + Others.Get().Number; };" ) );
            Assert.AreEqual( expected, Run( manager, compiler, "async { var item = Tools.Make( 10 ); var part = Others.Get(); await Task.Delay( 1 ); item.Value + part.Number; };" ) );
            Assert.AreEqual( expected, Run( manager, compiler, "enumerable { var item = Tools.Make( 10 ); var part = Others.Get(); yield item.Value + part.Number; };" ) );
        }
    }

    // Two libraries with one name can't always be in one block, but then there has to be an error

    [TestMethod]
    [DataRow( Compiler.Hyperbee, false )]
    [DataRow( Compiler.Hyperbee, true )]
    [DataRow( Compiler.System, false )]
    [DataRow( Compiler.System, true )]
    [DataRow( Compiler.Interpreter, false )]
    [DataRow( Compiler.Interpreter, true )]
    public void Block_ShouldNotUseTheWrongLibrary_WhenTwoHaveOneName( Compiler compiler, bool collectible )
    {
        foreach ( var (version, expected) in new[] { ("1.0.0", 25), ("2.0.0", 35), ("2.0.1", 35) } )
        {
            var manager = new ReferenceManager().AddReference( LoadInHost( "Tools", version, collectible ), LoadInHost( "Tools", "3.0.0", collectible ) );

            AssertRightOrError( expected, "async { Tools.Scale( 10 ) + Others.Get().Number; };" );
            AssertRightOrError( expected, "async { var item = Tools.Make( 10 ); var part = Others.Get(); await Task.Delay( 1 ); item.Value + part.Number; };" );
            AssertRightOrError( expected, "enumerable { var item = Tools.Make( 10 ); var part = Others.Get(); yield item.Value + part.Number; };" );

            // The same two, one in each block

            Assert.AreEqual( expected - 5, Run( manager, compiler, "async { var item = Tools.Make( 10 ); await Task.Delay( 1 ); item.Value; };" ) );
            Assert.AreEqual( 5, Run( manager, compiler, "async { var part = Others.Get(); await Task.Delay( 1 ); part.Number; };" ) );

            void AssertRightOrError( int right, string script )
            {
                int result;

                try
                {
                    result = Run( manager, compiler, script );
                }
                catch ( Exception ex ) when ( ex is not UnitTestAssertException )
                {
                    return;
                }

                Assert.AreEqual( right, result, script );
            }
        }
    }

    // Life time

    [TestMethod]
    [DataRow( Compiler.Hyperbee, Source.File )]
    [DataRow( Compiler.Hyperbee, Source.CollectibleHost )]
    [DataRow( Compiler.System, Source.File )]
    [DataRow( Compiler.System, Source.CollectibleHost )]
    public void Delegate_ShouldRun_AfterItsParserIsGone( Compiler compiler, Source source )
    {
        var run = Create();

        Collect();
        Assert.AreEqual( 20, GetNumber( run() ) );

        [MethodImpl( MethodImplOptions.NoInlining )]
        Func<object> Create() => Compile( Load( source, "Tools", "1.0.0" ), compiler, "async { var item = Tools.Make( 10 ); await Task.Delay( 1 ); item; };" );
    }

    // .NET's interpreter isn't here, because a library stays loaded after it runs a plain call

    [TestMethod]
    [DataRow( Compiler.Hyperbee, "Tools.Scale( 10 );" )]
    [DataRow( Compiler.Hyperbee, "var item = Tools.Make( 10 ); item.Value;" )]
    [DataRow( Compiler.Hyperbee, "var a = new int[1]; System.Threading.Interlocked.Add( ref a[0], Tools.Scale( 10 ) ); a[0];" )]
    [DataRow( Compiler.Hyperbee, "Tools.Use( null );" )]
    [DataRow( Compiler.Hyperbee, "Tools.UseSize( null );" )]
    [DataRow( Compiler.Hyperbee, "async { await Task.Delay( 1 ); Tools.Scale( 10 ); };" )]
    [DataRow( Compiler.Hyperbee, "async { (await Task.FromResult( Tools.Make( 10 ) )).Value; };" )]
    [DataRow( Compiler.Hyperbee, "enumerable { yield Tools.Make( 10 ); };" )]
    [DataRow( Compiler.System, "Tools.Scale( 10 );" )]
    [DataRow( Compiler.System, "var item = Tools.Make( 10 ); item.Value;" )]
    [DataRow( Compiler.System, "var a = new int[1]; System.Threading.Interlocked.Add( ref a[0], Tools.Scale( 10 ) ); a[0];" )]
    [DataRow( Compiler.System, "Tools.Use( null );" )]
    [DataRow( Compiler.System, "Tools.UseSize( null );" )]
    [DataRow( Compiler.System, "async { await Task.Delay( 1 ); Tools.Scale( 10 ); };" )]
    [DataRow( Compiler.System, "async { (await Task.FromResult( Tools.Make( 10 ) )).Value; };" )]
    [DataRow( Compiler.System, "enumerable { yield Tools.Make( 10 ); };" )]
    public void Library_ShouldUnload_AfterItsScriptIsGone( Compiler compiler, string script )
    {
        var library = RunOnce();

        for ( var i = 0; i < 20 && library.IsAlive; i++ )
            Collect();

        Assert.IsFalse( library.IsAlive );

        [MethodImpl( MethodImplOptions.NoInlining )]
        WeakReference RunOnce()
        {
            var assembly = LoadInHost( "Tools", "1.0.0", collectible: true );

            Assert.AreEqual( 20, Run( new ReferenceManager().AddReference( assembly ), compiler, script ) );
            return new WeakReference( assembly );
        }
    }

    [TestMethod]
    public void TupleNames_ShouldStay_AfterACollection()
    {
        var manager = Load( Source.CollectibleHost, "Tools", "1.0.0" );
        var parser = CreateParser( manager );
        var scope = new ParseScope();
        var state = new Dictionary<string, object>();

        scope.EnterScope( FrameType.Method );

        RunNext( "var pair = ( item: Tools.Make( 10 ), count: 2 );" );
        RunNext( "var pairs = new System.Collections.Generic.List<( Item item, int count )>(); pairs.Add( pair );" );

        Assert.AreEqual( 20, RunNext( "pair.item.Value;" ) );
        Assert.AreEqual( 22, RunNext( "pairs[0].item.Value + pairs[0].count;" ) );

        // A delegate that was compiled before, and one from a tree that was parsed before

        const string script = "var pair = ( item: Tools.Make( 10 ), count: 2 ); var f = () => pair; f().item.Value + f().count;";

        var run = Compile( manager, Compiler.Hyperbee, script );
        var expression = Parse( manager, script );

        Collect();
        Assert.AreEqual( 22, run() );
        Assert.Contains( "count: 2", expression.ToXS( XsText ) );
        Assert.AreEqual( 22, Expression.Lambda<Func<int>>( expression ).Compile()() );

        object RunNext( string next )
        {
            Collect();
            return parser.ParseWithState( next, scope, state ).InvokeWithState( scope );
        }
    }

    // Text

    [TestMethod]
    public void Block_ShouldStayTheSameText()
    {
        const string script = "async { var item = Tools.Make( 10 ); await Task.Delay( 1 ); item.Value; };";

        var manager = Load( Source.File, "Tools", "1.0.0" );
        var expression = Parse( manager, script );
        var text = expression.ToXS( XsText );
        var code = expression.ToExpressionString( new ExpressionVisitorConfig( "Expression.", "\t", "expression", null, [.. XsExtensions.Extensions().OfType<IExpressionWriter>()] ) );

        Assert.AreEqual( 20, Run( manager, Compiler.Hyperbee, text ) );
        Assert.Contains( "BlockAsync(", code );
        Assert.DoesNotContain( "Options", code );
    }

    // Helpers

    private static XsVisitorConfig XsText => new( "\t", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    private static string GetToolsSource( int factor ) =>
        $$"""
        public interface IItem { }
        public struct Size { }
        public class Item : IItem { public int Value { get; set; } }

        public static class Tools
        {
            public static int Scale( int x ) => x * {{factor}};
            public static Item Make( int x ) => new Item { Value = Scale( x ) };
            public static int Use( IItem item ) => Scale( 10 );
            public static int UseSize( Size? size ) => Scale( 10 );
        }
        """;

    private static string GetFile( string name, string version ) => Path.Combine( Root, version, $"{name}.dll" );

    private static void AddLibrary( string name, string version, string source, string assemblyVersion = null )
    {
        var content = PackageFeed.Compile( name, assemblyVersion ?? version, source );

        Directory.CreateDirectory( Path.GetDirectoryName( GetFile( name, version ) )! );
        File.WriteAllBytes( GetFile( name, version ), content );
        Feed.Add( name, version, new Dictionary<string, byte[]> { [$"lib/netstandard2.0/{name}.dll"] = content } );
    }

    private static ReferenceManager Load( Source source, string name, string version )
    {
        if ( source is Source.Host or Source.CollectibleHost )
            return new ReferenceManager().AddReference( LoadInHost( name, version, source == Source.CollectibleHost ) );

        var manager = CreateManager();

        if ( source == Source.File )
        {
            manager.LoadFromAssemblyPath( GetFile( name, version ) );
            return manager;
        }

        manager.AddSource( Feed.Path );
        manager.LoadPackageAsync( name, version ).GetAwaiter().GetResult();
        return manager;
    }

    private static Assembly LoadInHost( string name, string version, bool collectible ) =>
        new AssemblyLoadContext( "host", collectible ).LoadFromAssemblyPath( GetFile( name, version ) );

    // Its packages go into the folder of these tests

    private static ReferenceManager CreateManager()
    {
        const string variable = "NUGET_PACKAGES";
        var original = Environment.GetEnvironmentVariable( variable );

        Environment.SetEnvironmentVariable( variable, Path.Combine( Root, "packages" ) );

        try
        {
            return new ReferenceManager();
        }
        finally
        {
            Environment.SetEnvironmentVariable( variable, original );
        }
    }

    private static XsParser CreateParser( ReferenceManager manager ) =>
        new( new XsConfig( TypeResolver.Create( manager ) ) { Extensions = [.. XsExtensions.Extensions()] } );

    private static Expression Parse( ReferenceManager manager, string script ) =>
        CreateParser( manager )
            .Parse( script.Contains( "using " ) ? script : $"using System.Threading.Tasks; using System.Collections.Generic; {script}" );

    private static Func<object> Compile( ReferenceManager manager, Compiler compiler, string script )
    {
        var lambda = Expression.Lambda<Func<object>>( Expression.Convert( Parse( manager, script ), typeof( object ) ) );

        return compiler == Compiler.Hyperbee
            ? HyperbeeCompiler.Compile( lambda )
            : lambda.Compile( preferInterpretation: compiler == Compiler.Interpreter );
    }

    private static int Run( ReferenceManager manager, Compiler compiler, string script ) => GetNumber( Compile( manager, compiler, script )() );

    private static int GetNumber( object result )
    {
        if ( result is Task task )
        {
            task.GetAwaiter().GetResult();
            result = task.GetType().GetProperty( "Result" )!.GetValue( task );
        }

        if ( result is System.Collections.IEnumerable items )
            result = items.Cast<object>().Single();

        return result as int? ?? (int) result!.GetType().GetProperty( "Value" )!.GetValue( result )!;
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
#endif
