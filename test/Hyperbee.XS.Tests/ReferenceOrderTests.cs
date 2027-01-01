using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.Tests;

/// <summary>
/// Two assemblies can have a type or an extension method with the same name. The one that was added first is found.
/// </summary>
[TestClass]
public class ReferenceOrderTests
{
    private const int Count = 12;

    [TestMethod]
    [DataRow( "Twin.Number();" )]
    [DataRow( "First.Twin.Number();" )]
    [DataRow( "using First; Twin.Number();" )]
    [DataRow( "typeof( Twin ).Assembly.GetName().Name == \"Order0\" ? 0 : 1;" )]
    public void Type_ShouldComeFromTheFirstReference( string script )
    {
        // The last one is another in each run, when the order comes from a hash code

        for ( var i = 0; i < 5; i++ )
            Assert.AreEqual( 0, Run( script, ReferenceManager.Create( CreateAssemblies() ) ) );
    }

    [TestMethod]
    public void References_ShouldKeepTheirOrder()
    {
        var assemblies = CreateAssemblies();
        var manager = new ReferenceManager().AddReference( assemblies[0] ).AddReference( assemblies[1], assemblies[2] ).AddReference( assemblies.Skip( 3 ) );

        // A second time changes nothing
        manager.AddReference( assemblies[5] ).AddReference( assemblies[1], assemblies[0] );

        var expected = string.Join( ", ", [.. new[] { typeof( string ), typeof( Enumerable ), typeof( Console ) }.Select( type => type.Assembly.GetName().Name ), .. assemblies.Select( assembly => assembly.GetName().Name )] );

        Assert.AreEqual( expected, string.Join( ", ", manager.ReferenceAssemblies.Select( assembly => assembly.GetName().Name ) ) );
        Assert.AreEqual( expected, string.Join( ", ", manager.Assemblies.Select( assembly => assembly.GetName().Name ) ) );
    }

    [TestMethod]
    [DataRow( false )]
    [DataRow( true )]
    public void LoadedFiles_ShouldKeepTheirOrder( bool reverse )
    {
        // Any files that nothing has loaded yet, the same as when a package or a file is a reference

        var names = Directory.GetFiles( Path.GetDirectoryName( typeof( object ).Assembly.Location )!, "System.*.dll" ).Order( StringComparer.Ordinal ).Where( IsAssembly ).Take( 25 ).ToArray();

        if ( reverse )
            Array.Reverse( names );

        var manager = new ReferenceManager();
        var loaded = Array.ConvertAll( names, manager.LoadFromAssemblyPath );

        Assert.AreEqual( string.Join( ", ", loaded.Distinct() ), string.Join( ", ", manager.PackageAssemblies ) );

        static bool IsAssembly( string file )
        {
            try
            {
                return AssemblyName.GetAssemblyName( file ).Name is not ("System.Private.CoreLib" or "System.Linq" or "System.Console");
            }
            catch ( BadImageFormatException )
            {
                return false;
            }
        }
    }

    [TestMethod]
    public void Reference_ShouldBeAdded_WhileOthersAreRead()
    {
        var assemblies = CreateAssemblies();
        var manager = new ReferenceManager();

        Parallel.For( 0, 200, i =>
        {
            manager.AddReference( assemblies[i % Count] );
            Assert.IsTrue( manager.Assemblies.All( assembly => assembly != null ) );
        } );

        Assert.AreEqual( Count + 3, manager.Assemblies.Count() );
    }

    [TestMethod]
    public void ExtensionMethods_ShouldKeepTheOrderOfTheReferences()
    {
        for ( var i = 0; i < 5; i++ )
        {
            var assemblies = CreateAssemblies();
            var resolver = TypeResolver.Create( assemblies );

            var names = resolver.GetParameterNames( typeof( int ), "Numbered" ).Select( parameters => parameters[0] ).ToArray();
            CollectionAssert.AreEqual( Enumerable.Range( 0, Count ).Select( n => $"p{n}" ).ToArray(), names );
        }
    }

    private static object Run( string script, ReferenceManager references ) =>
        System.Linq.Expressions.Expression.Lambda( new XsParser( new XsConfig( TypeResolver.Create( references ) ) ).Parse( script ) ).Compile().DynamicInvoke();

    // Each has a First.Twin, whose Number() is the position of the assembly, and an extension method Numbered( int, int )

    private static Assembly[] CreateAssemblies() => [.. Enumerable.Range( 0, Count ).Select( CreateAssembly )];

    private static Assembly CreateAssembly( int number )
    {
        var extension = new CustomAttributeBuilder( typeof( ExtensionAttribute ).GetConstructor( Type.EmptyTypes )!, [] );

        var assembly = AssemblyBuilder.DefineDynamicAssembly( new AssemblyName( $"Order{number}" ), AssemblyBuilderAccess.Run );
        var type = assembly.DefineDynamicModule( "Order" ).DefineType( "First.Twin", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed );
        type.SetCustomAttribute( extension );

        Return( type.DefineMethod( "Number", MethodAttributes.Public | MethodAttributes.Static, typeof( int ), Type.EmptyTypes ) );

        var method = type.DefineMethod( "Numbered", MethodAttributes.Public | MethodAttributes.Static, typeof( int ), [typeof( int ), typeof( int )] );
        method.DefineParameter( 1, ParameterAttributes.None, "value" );
        method.DefineParameter( 2, ParameterAttributes.None, $"p{number}" );
        method.SetCustomAttribute( extension );
        Return( method );

        type.CreateType();
        return assembly;

        void Return( MethodBuilder body )
        {
            var code = body.GetILGenerator();
            code.Emit( OpCodes.Ldc_I4, number );
            code.Emit( OpCodes.Ret );
        }
    }
}
