using Hyperbee.XS.LanguageServer;

// The messages go over the standard output, so nothing else may write to it

using var input = Console.OpenStandardInput();
using var output = Console.OpenStandardOutput();

Console.SetOut( Console.Error );
Console.SetIn( TextReader.Null );

return await new LanguageServer( input, output ).RunAsync();
