using SampleWebHost;

var builder = WebApplication.CreateBuilder( args );
XsServices.Configure( builder.Services );
builder.Build().Run();
