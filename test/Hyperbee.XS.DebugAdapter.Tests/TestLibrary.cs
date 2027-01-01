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

    public static int HandleOwnError()
    {
        try
        {
            throw new InvalidOperationException( "Handled inside." );
        }
        catch ( InvalidOperationException )
        {
            return 3;
        }
    }

    public static int CatchErrorOf( Func<int> function )
    {
        try
        {
            return function();
        }
        catch ( DivideByZeroException )
        {
            return -1;
        }
    }

    public static async Task<int> WaitAndReturn( int value )
    {
        await Task.Delay( 1 );
        return value;
    }

    /// <summary>
    /// A result that can be read once, as that of a socket.
    /// </summary>
    public static System.Threading.Tasks.Sources.IValueTaskSource<int> Once( int value ) => new Source( value );

    private sealed class Source( int value ) : System.Threading.Tasks.Sources.IValueTaskSource<int>
    {
        private bool _isRead;

        public int GetResult( short token )
        {
            if ( _isRead )
                throw new InvalidOperationException( "The result was read before." );

            _isRead = true;
            return value;
        }

        public System.Threading.Tasks.Sources.ValueTaskSourceStatus GetStatus( short token ) => System.Threading.Tasks.Sources.ValueTaskSourceStatus.Succeeded;

        public void OnCompleted( Action<object> continuation, object state, short token, System.Threading.Tasks.Sources.ValueTaskSourceOnCompletedFlags flags ) => continuation( state );
    }

    public static System.Runtime.CompilerServices.ITuple Tuple( int x, string y ) => (x, y);
}

/// <summary>
/// A task type of a library.
/// </summary>
public class NamedTask( string label ) : Task<int>( () => 1 )
{
    public string Label => label;
    public override string ToString() => $"NamedTask {label}";
}
