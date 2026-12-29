using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.XS.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// The method of an application that sets up its services.
/// </summary>
internal sealed record ServiceSettings( string Assembly, string Method );

/// <summary>
/// What the "config" and "inject" of a script get, from the files and the application in the launch settings.
/// </summary>
internal sealed class ScriptServices : IServiceProvider, IKeyedServiceProvider, IDisposable
{
    private const string NoConfiguration = "The script uses 'config', so the launch configuration needs \"configuration\", a list of JSON files such as \"appsettings.json\", or \"services\" with a configuration.";
    private const string NoServices = "The script uses 'inject', so the launch configuration needs \"services\", with the \"assembly\" of your application and the \"method\" that sets up its services.";

    private readonly IConfiguration _configuration; // null without files
    private readonly IServiceProvider _services; // null without an application
    private readonly List<object> _owned = [];
    private readonly HostLoadContext _context;

    public ScriptServices( LaunchSettings settings )
    {
        if ( settings.Configuration.Count > 0 )
            _configuration = ReadConfiguration( settings );

        if ( settings.Services is not { } services )
            return;

        if ( services.Method.LastIndexOf( '.' ) <= 0 )
            throw new RequestException( $"The method '{services.Method}' has to be given with its type, as in \"MyApp.XsServices.Configure\"." );

        var path = Path.GetFullPath( services.Assembly, settings.Folder );

        if ( !File.Exists( path ) )
            throw new RequestException( $"The application '{services.Assembly}' does not exist. Build the application first." );

        try
        {
            _context = new HostLoadContext( path );
            Application = _context.LoadApplication();
            _context.ShareWithPackages();
        }
        catch ( Exception exception ) when ( exception is IOException or BadImageFormatException or InvalidOperationException )
        {
            throw new RequestException( $"The application '{services.Assembly}' can't be loaded. {exception.Message}" );
        }

        var method = FindMethod( services );
        IServiceProvider provider;

        try
        {
            provider = Call( method );
        }
        catch ( Exception exception ) when ( exception is not RequestException )
        {
            var cause = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
            throw new RequestException( $"The method '{services.Method}' failed. {cause.GetType().Name}: {_context.Problem ?? cause.Message}" );
        }

        if ( provider == null )
            throw new RequestException( $"The method '{services.Method}' gave no services." );

        _owned.Add( provider );

        // A script runs like one request of the application, and that has a scope

        if ( provider.GetService( typeof( IServiceScopeFactory ) ) is IServiceScopeFactory factory )
        {
            var scope = factory.CreateScope();
            _owned.Add( scope );
            provider = scope.ServiceProvider;
        }

        _services = provider;
    }

    public Assembly Application { get; }

    /// <summary>
    /// The assemblies whose types a script can name: the application, and the ones that it uses itself.
    /// </summary>
    public IEnumerable<Assembly> Assemblies
    {
        get
        {
            if ( _configuration != null || Application != null )
                yield return typeof( IConfiguration ).Assembly;

            if ( Application == null )
                yield break;

            yield return Application;

            foreach ( var name in Application.GetReferencedAssemblies() )
            {
                Assembly assembly;

                try
                {
                    assembly = _context.LoadFromAssemblyName( name );
                }
                catch ( Exception exception ) when ( exception is IOException or BadImageFormatException )
                {
                    continue; // The application didn't need it either, up to here
                }

                // The System assemblies of .NET itself are known without this, and packages can have such names too

                if ( !name.Name!.StartsWith( "System.", StringComparison.Ordinal ) || Path.GetDirectoryName( assembly.Location ) != Path.GetDirectoryName( typeof( object ).Assembly.Location ) )
                    yield return assembly;
            }
        }
    }

    /// <summary>
    /// The assembly of a file, when it is one of the application.
    /// </summary>
    public Assembly Find( string file ) => _context?.Find( file );

    // Compiling

    /// <summary>
    /// Compiles code, with these services when it uses any.
    /// </summary>
    /// <exception cref="RequestException">The launch settings don't have what the code uses.</exception>
    public Delegate Compile( Expression code )
    {
        var lambda = Expression.Lambda( code );
        var finder = new Finder();

        finder.Visit( code );

        if ( finder.Services.Count == 0 && !finder.UsesConfiguration )
            return HyperbeeCompiler.Compile( lambda );

        // A service is looked for when its line runs, which is late to hear of a missing setting

        if ( _services == null && finder.Services.Any( type => type != typeof( IConfiguration ) ) )
            throw new RequestException( NoServices );

        return lambda.Compile( this, HyperbeeExpressionCompiler.Instance );
    }

    private sealed class Finder : ExpressionVisitor
    {
        public List<Type> Services { get; } = [];
        public bool UsesConfiguration { get; private set; }

        public override Expression Visit( Expression node )
        {
            switch ( node )
            {
                case ConfigurationExpression:
                    UsesConfiguration = true;
                    return node;

                case InjectExpression inject:
                    Services.Add( inject.Type );
                    return node;

                default:
                    return base.Visit( node );
            }
        }
    }

    // Services

    public object GetService( Type type )
    {
        var service = _services?.GetService( type );

        if ( service != null )
            return service;

        if ( type == typeof( IConfiguration ) )
            return _configuration ?? throw new RequestException( NoConfiguration );

        throw Missing( type, null );
    }

    public object GetKeyedService( Type type, object key ) =>
        (_services as IKeyedServiceProvider)?.GetKeyedService( type, key ) ?? throw Missing( type, key );

    public object GetRequiredKeyedService( Type type, object key ) => GetKeyedService( type, key );

    private Exception Missing( Type type, object key ) => _services == null
        ? new RequestException( NoServices )
        : new InvalidOperationException( $"The application has no service '{type}'{(key == null ? "" : $" with the key '{key}'")}." );

    /// <summary>
    /// Ends the services, the scope before the application.
    /// </summary>
    public void Dispose()
    {
        for ( var index = _owned.Count - 1; index >= 0; index-- )
        {
            if ( _owned[index] is IAsyncDisposable later )
                later.DisposeAsync().AsTask().GetAwaiter().GetResult();
            else
                (_owned[index] as IDisposable)?.Dispose();
        }
    }

    // Setting up

    private static IConfiguration ReadConfiguration( LaunchSettings settings )
    {
        var builder = new ConfigurationBuilder();

        foreach ( var file in settings.Configuration )
        {
            try
            {
                // Read on its own, so that an error names its file

                using var stream = File.OpenRead( Path.GetFullPath( file, settings.Folder ) );
                builder.AddConfiguration( new ConfigurationBuilder().AddJsonStream( stream ).Build() );
            }
            catch ( Exception exception )
            {
                throw new RequestException( $"The configuration '{file}' can't be read. {exception.Message}" );
            }
        }

        return builder.Build();
    }

    private MethodInfo FindMethod( ServiceSettings settings )
    {
        var dot = settings.Method.LastIndexOf( '.' );
        var (typeName, name) = (settings.Method[..dot], settings.Method[(dot + 1)..]);

        try
        {
            var type = Application.GetType( typeName ) ?? throw new RequestException( $"'{settings.Assembly}' has no type '{typeName}'." );
            var methods = type.GetMethods( BindingFlags.Public | BindingFlags.Static ).Where( method => method.Name == name ).ToArray();

            if ( methods.Length == 0 )
                throw new RequestException( $"The type '{typeName}' has no public static method '{name}'." );

            return methods.Where( IsUsable ).MaxBy( method => method.GetParameters().Length )
                ?? throw new RequestException( $"The method '{settings.Method}' has to take an IServiceCollection, or return an IServiceProvider. Both can take an IConfiguration too." );
        }
        catch ( Exception exception ) when ( exception is IOException or TypeLoadException or BadImageFormatException )
        {
            throw new RequestException( $"The method '{settings.Method}' can't be loaded. {_context.Problem ?? exception.Message}" );
        }
    }

    private static bool IsUsable( MethodInfo method )
    {
        var types = method.GetParameters().Select( parameter => parameter.ParameterType ).ToArray();

        return !method.IsGenericMethod
            && types.Distinct().Count() == types.Length
            && types.All( type => type == typeof( IServiceCollection ) || type == typeof( IConfiguration ) )
            && (types.Contains( typeof( IServiceCollection ) ) || ReturnsServices( method ));
    }

    private static bool ReturnsServices( MethodInfo method ) => typeof( IServiceProvider ).IsAssignableFrom( method.ReturnType );

    private IServiceProvider Call( MethodInfo method )
    {
        var services = new ServiceCollection();
        var configuration = _configuration ?? new ConfigurationBuilder().Build();

        // The application can register its own after this one, and then that counts

        if ( _configuration != null )
            services.AddSingleton( _configuration );

        var result = method.Invoke( null, [.. method.GetParameters().Select( parameter => parameter.ParameterType == typeof( IConfiguration ) ? configuration : (object) services )] );

        return ReturnsServices( method ) ? (IServiceProvider) result : services.BuildServiceProvider();
    }
}
