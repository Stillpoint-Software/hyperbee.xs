using System.Text.Json;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Extensions.Tests;

// Runs each script that it reads, and writes the result or the error. A line is a text in JSON.

var output = Console.Out;
Console.SetOut( TextWriter.Null );

var xs = new XsParser( new XsConfig( TypeResolver.Create( [.. RefHost.Assemblies] ) ) { Extensions = [.. XsExtensions.Extensions()] } );

while ( Console.ReadLine() is { } line )
{
    string result;

    try
    {
        result = $"{xs.ParseLambda<Func<object>>( JsonSerializer.Deserialize<string>( line )! ).Compile()()}";
    }
    catch ( SyntaxException exception )
    {
        result = $"{nameof( SyntaxException )} {exception.Column} {exception.Message.Split( '\n' )[0]}";
    }
    catch ( Exception exception )
    {
        result = $"{exception.GetType().Name} {exception.Message}";
    }

    output.WriteLine( JsonSerializer.Serialize( result ) );
    output.Flush();
}
