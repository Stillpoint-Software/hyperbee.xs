using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hyperbee.XS.LanguageServer.Protocol;

// JSON-RPC messages, each after a header with its size, as the Language Server Protocol sends them

internal sealed class MessageReader( Stream stream )
{
    private const int MaxHeader = 8 * 1024;

    private readonly byte[] _buffer = new byte[16 * 1024];
    private int _start;
    private int _end;

    /// <summary>
    /// Reads a message, or returns null at the end of the stream.
    /// </summary>
    public async ValueTask<JsonNode?> ReadAsync( CancellationToken cancellation = default )
    {
        var size = -1;

        while ( true )
        {
            if ( await ReadLineAsync( cancellation ).ConfigureAwait( false ) is not { } line )
                return null;

            if ( line.Length == 0 )
                break;

            var parts = line.Split( ':', 2 );

            if ( parts[0].Trim().Equals( "Content-Length", StringComparison.OrdinalIgnoreCase ) && parts.Length == 2 )
                size = int.Parse( parts[1].Trim() );
        }

        if ( size < 0 )
            throw new InvalidDataException( "A message has no Content-Length." );

        var content = new byte[size];

        for ( var read = 0; read < size; )
        {
            if ( _start == _end && !await FillAsync( cancellation ).ConfigureAwait( false ) )
                return null;

            var count = Math.Min( size - read, _end - _start );
            _buffer.AsSpan( _start, count ).CopyTo( content.AsSpan( read ) );
            _start += count;
            read += count;
        }

        return JsonNode.Parse( content );
    }

    private async ValueTask<string?> ReadLineAsync( CancellationToken cancellation )
    {
        var line = new ArrayBufferWriter<byte>();

        while ( line.WrittenCount < MaxHeader )
        {
            if ( _start == _end && !await FillAsync( cancellation ).ConfigureAwait( false ) )
                return null;

            var current = _buffer[_start++];

            if ( current == '\n' )
                return Encoding.ASCII.GetString( line.WrittenSpan ).TrimEnd( '\r' );

            line.Write( [current] );
        }

        throw new InvalidDataException( "The header of a message is too long." );
    }

    private async ValueTask<bool> FillAsync( CancellationToken cancellation )
    {
        _start = 0;
        _end = await stream.ReadAsync( _buffer.AsMemory(), cancellation ).ConfigureAwait( false );
        return _end > 0;
    }
}

internal sealed class MessageWriter( Stream stream )
{
    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SemaphoreSlim _turn = new( 1 );

    public async Task WriteAsync( JsonNode message, CancellationToken cancellation = default )
    {
        var content = Encoding.UTF8.GetBytes( message.ToJsonString( Options ) );
        var header = Encoding.ASCII.GetBytes( $"Content-Length: {content.Length}\r\n\r\n" );

        await _turn.WaitAsync( cancellation ).ConfigureAwait( false );

        try
        {
            await stream.WriteAsync( (byte[]) [.. header, .. content], cancellation ).ConfigureAwait( false );
            await stream.FlushAsync( cancellation ).ConfigureAwait( false );
        }
        finally
        {
            _turn.Release();
        }
    }
}
