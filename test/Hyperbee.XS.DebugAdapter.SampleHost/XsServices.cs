using Humanizer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SampleHost.Core;

namespace SampleHost;

/// <summary>
/// The ways in which an application can give its services to the debugger.
/// </summary>
public class XsServices
{
    public static void Configure( IServiceCollection services )
    {
        Console.WriteLine( "Setting up." );
        AddServices( services, "plain" );
    }

    public static IServiceCollection ConfigureFromSettings( IServiceCollection services, IConfiguration configuration )
    {
        AddServices( services, configuration["name"] ?? "nothing" );
        return services;
    }

    public static IServiceProvider Create()
    {
        // As in development, where a service with a scope can't come from the root

        var builder = Host.CreateApplicationBuilder( new HostApplicationBuilderSettings { EnvironmentName = "Development" } );

        builder.Configuration["name"] = "host";
        AddServices( builder.Services, "built" );

        return builder.Build().Services;
    }

    public static IServiceProvider CreateFromSettings( IConfiguration configuration )
    {
        var services = new ServiceCollection();
        AddServices( services, configuration["name"] );
        return services.BuildServiceProvider();
    }

    public static void ConfigureHanging( IServiceCollection services ) => services.AddScoped<IOrders, HangingOrders>();

    public static IServiceProvider CreateNothing() => null;
    public static void Fail( IServiceCollection services ) => throw new InvalidOperationException( "No database." );
    public static void Wrong( int number ) { }
    public void NotStatic( IServiceCollection services ) { }

    private static void AddServices( IServiceCollection services, string name )
    {
        services.AddLogging();
        services.AddScoped<IOrders>( provider => new Orders( name, provider.GetRequiredService<ILogger<Orders>>() ) );
        services.AddKeyedSingleton<IOrders>( "other", ( provider, _ ) => new Orders( "keyed", provider.GetRequiredService<ILogger<Orders>>() ) );
    }
}

public sealed class Orders( string name, ILogger<Orders> logger ) : IOrders, IDisposable
{
    public string Name => name;
    public LetterCasing Casing => LetterCasing.Title; // a type of a package

    public int Count( int more )
    {
        logger.LogDebug( "Counting" );
        return 40 + more;
    }

    public void Dispose() => Console.WriteLine( $"Disposed {name}." );
}

public sealed class HangingOrders : IOrders, IDisposable
{
    public string Name => "hanging";
    public int Count( int more ) => more;

    public void Dispose()
    {
        Console.WriteLine( "Hanging." );
        Thread.Sleep( Timeout.Infinite );
    }
}
