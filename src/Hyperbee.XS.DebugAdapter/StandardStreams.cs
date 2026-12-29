using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Keeps the standard input and output for the protocol, and gives the process others. What a script, a
/// library or a program that the script starts writes to the standard output then goes to a pipe.
/// </summary>
internal sealed class StandardStreams : IDisposable
{
    private const int StandardInput = -10;
    private const int StandardOutput = -11;
    private const uint InheritFlag = 1;

    private static readonly TimeSpan DrainTime = TimeSpan.FromSeconds( 1 );

    private readonly AnonymousPipeServerStream _pipe;
    private readonly SafeFileHandle _nothing;
    private Thread _reader;

    public Stream Input { get; }
    public Stream Output { get; }

    private StandardStreams( Stream input, Stream output, AnonymousPipeServerStream pipe, SafeFileHandle nothing )
    {
        Input = input;
        Output = output;
        _pipe = pipe;
        _nothing = nothing;
    }

    public static StandardStreams Take()
    {
        var pipe = new AnonymousPipeServerStream( PipeDirection.In, HandleInheritability.Inheritable );
        var writer = pipe.ClientSafePipeHandle.DangerousGetHandle();

        var nothing = File.OpenHandle( OperatingSystem.IsWindows() ? "NUL" : "/dev/null", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Inheritable );

        if ( OperatingSystem.IsWindows() )
        {
            var input = GetStdHandle( StandardInput );
            var output = GetStdHandle( StandardOutput );

            // A program that the script starts would otherwise keep them open after this one ends
            SetHandleInformation( input, InheritFlag, 0 );
            SetHandleInformation( output, InheritFlag, 0 );

            ThrowIfFails( SetStdHandle( StandardInput, nothing.DangerousGetHandle() ) );
            ThrowIfFails( SetStdHandle( StandardOutput, writer ) );

            return new StandardStreams( Open( input, FileAccess.Read ), Open( output, FileAccess.Write ), pipe, nothing );
        }
        else
        {
            var input = Duplicate( 0 );
            var output = Duplicate( 1 );

            ThrowIfFails( Duplicate( (int) nothing.DangerousGetHandle(), 0 ) >= 0 );
            ThrowIfFails( Duplicate( (int) writer, 1 ) >= 0 );

            return new StandardStreams( Open( input, FileAccess.Read ), Open( output, FileAccess.Write ), pipe, nothing );
        }

        static FileStream Open( nint handle, FileAccess access ) => new( new SafeFileHandle( handle, ownsHandle: false ), access, bufferSize: access == FileAccess.Read ? 4096 : 0 );

        static void ThrowIfFails( bool isDone )
        {
            if ( !isDone )
                throw new IOException( $"The standard streams can't be replaced (error {Marshal.GetLastPInvokeError()})." );
        }
    }

    /// <summary>
    /// Gives everything that is written to the standard output of the process to a writer.
    /// </summary>
    public void Forward( Action<string> write )
    {
        _reader = new Thread( () =>
        {
            using var reader = new StreamReader( _pipe, Encoding.UTF8 );
            var buffer = new char[4096];

            try
            {
                for ( var count = reader.Read( buffer ); count > 0; count = reader.Read( buffer ) )
                    write( new string( buffer, 0, count ) );
            }
            catch ( Exception exception ) when ( exception is IOException or ObjectDisposedException )
            {
                // Nothing writes any more
            }
        } )
        { IsBackground = true, Name = "Standard output" };

        _reader.Start();
    }

    /// <summary>
    /// Closes the standard output of the process, and waits until everything in it was forwarded.
    /// </summary>
    public void Drain()
    {
        if ( OperatingSystem.IsWindows() )
            SetStdHandle( StandardOutput, _nothing.DangerousGetHandle() );
        else
            Duplicate( (int) _nothing.DangerousGetHandle(), 1 );

        _pipe.DisposeLocalCopyOfClientHandle();
        _reader?.Join( DrainTime ); // a program that the script started can still hold it
    }

    public void Dispose()
    {
        Output.Dispose();
        _nothing.Dispose();
    }

    [DllImport( "kernel32", SetLastError = true )]
    private static extern nint GetStdHandle( int which );

    [DllImport( "kernel32", SetLastError = true )]
    [return: MarshalAs( UnmanagedType.Bool )]
    private static extern bool SetStdHandle( int which, nint handle );

    [DllImport( "kernel32", SetLastError = true )]
    [return: MarshalAs( UnmanagedType.Bool )]
    private static extern bool SetHandleInformation( nint handle, uint mask, uint flags );

    [DllImport( "libc", EntryPoint = "dup", SetLastError = true )]
    private static extern int Duplicate( int descriptor );

    [DllImport( "libc", EntryPoint = "dup2", SetLastError = true )]
    private static extern int Duplicate( int descriptor, int target );
}
