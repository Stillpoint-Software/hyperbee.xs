namespace Hyperbee.XS.DebugAdapter.Tests;

/// <summary>
/// What a script reads from a reference.
/// </summary>
public class TestLibrary
{
    public int Number { get; set; } = 5;
    public string Text = "abc";
    public int Fixed { get; init; } = 7;
    public int[] Numbers { get; } = [1, 2, 3];
    public string Broken => throw new InvalidOperationException( "Not now." );

    public string Slow
    {
        get
        {
            Thread.Sleep( Timeout.Infinite );
            return "";
        }
    }

    public static int Twice( int x ) => x * 2;

    /// <summary>
    /// Writes to the standard output without the console of .NET, as a native library does.
    /// </summary>
    public static void WriteRaw( string text )
    {
        using var output = Console.OpenStandardOutput();
        output.Write( System.Text.Encoding.UTF8.GetBytes( text ) );
    }

    /// <summary>
    /// Starts a program that writes to the output that it gets from this process.
    /// </summary>
    public static void RunProgram()
    {
        using var program = System.Diagnostics.Process.Start( new System.Diagnostics.ProcessStartInfo( "dotnet", "--version" ) { UseShellExecute = false } );
        program!.WaitForExit();
    }

    public static void FailOnAThread()
    {
        new Thread( () => throw new InvalidOperationException( "On a thread." ) ).Start();
        Thread.Sleep( Timeout.Infinite );
    }

    public static System.Runtime.CompilerServices.ITuple Tuple( int x, string y ) => (x, y);
}
