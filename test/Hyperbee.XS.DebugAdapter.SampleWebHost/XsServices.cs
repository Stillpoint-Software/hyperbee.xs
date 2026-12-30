namespace SampleWebHost;

/// <summary>
/// Needs assemblies that are only in the shared framework of ASP.NET Core.
/// </summary>
public static class XsServices
{
    public static void Configure( IServiceCollection services )
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<Greeter>();
    }
}

public class Greeter( IHttpContextAccessor accessor )
{
    public string Greet( string name ) => accessor.HttpContext == null ? $"Hello {name}" : "";
}
