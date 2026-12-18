using BenchmarkDotNet.Running;

namespace Hyperbee.XS.Benchmark;

internal class Program
{
    static void Main( string[] args )
    {
        // With no args BenchmarkSwitcher prints its menu and waits on stdin,
        // then exits having run nothing, which is no use from a terminal or a
        // script. There is one benchmark class, so default to running it.
        if ( args.Length == 0 )
            args = ["--filter", "*"];

        BenchmarkSwitcher.FromAssembly( typeof( Program ).Assembly ).Run( args, new BenchmarkConfig.Config() );
    }
}
