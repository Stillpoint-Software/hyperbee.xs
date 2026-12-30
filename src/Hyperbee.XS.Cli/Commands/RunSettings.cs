using System.ComponentModel;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Hyperbee.Xs.Cli.Commands;

internal class RunSettings : CommandSettings
{
    [Description( "Assembly files to load, separated by semicolons" )]
    [CommandOption( "-r|--references" )]
    public string References { get; init; }

    [Description( "NuGet packages to load, separated by semicolons" )]
    [CommandOption( "-p|--packages" )]
    public string Packages { get; init; }

    [Description( "Type names of parser extensions to add, separated by semicolons" )]
    [CommandOption( "-e|--extensions" )]
    public string Extensions { get; init; }

    public XsConfig CreateConfig()
    {
        var referenceManager = new ReferenceManager();
        TypeResolver typeResolver = null;
        IEnumerable<IParseExtension> extensions = null;

        Output.Notes.Status()
            .Spinner( Spinner.Known.Default )
            .StartAsync( "Loading", async ctx =>
            {
                ctx.Status( "Loading References..." );
                RunSettingsHelper.LoadReferences( References, referenceManager );

                ctx.Status( "Loading Packages..." );
                await RunSettingsHelper.LoadPackages( Packages, referenceManager );

                ctx.Status( "Loading Extensions..." );
                typeResolver = TypeResolver.Create( referenceManager );
                extensions = RunSettingsHelper.GetExtensions( Extensions, typeResolver );

            } ).GetAwaiter().GetResult();

        return new XsConfig( typeResolver )
        {
            Extensions = [
                new StringFormatParseExtension(),
                new ForEachParseExtension(),
                new ForParseExtension(),
                new WhileParseExtension(),
                new UsingParseExtension(),
                new AsyncParseExtension(),
                new AwaitParseExtension(),
                //new DebugParseExtension(),
                new PackageParseExtension(),
                new EnumerableParseExtension(),
                new YieldBreakParseExtension(),
                new YieldReturnParseExtension(),
                ..extensions ?? []
            ]
        };
    }

}
