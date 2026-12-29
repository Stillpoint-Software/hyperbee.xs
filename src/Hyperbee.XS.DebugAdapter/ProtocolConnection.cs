using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Reads and writes the messages of the Debug Adapter Protocol: a Content-Length header and JSON.
/// </summary>
internal sealed class ProtocolConnection : IDisposable
{
    private const int MaxPending = 16 * 1024;
    private static readonly TimeSpan OutputDelay = TimeSpan.FromMilliseconds( 20 );

    private readonly Stream _input;
    private readonly Stream _output;
    private readonly Lock _gate = new();
    private readonly StringBuilder _pending = new();
    private readonly Timer _timer;
    private string _pendingCategory;
    private int _sequence;

    public ProtocolConnection( Stream input, Stream output )
    {
        _input = input;
        _output = output;
        _timer = new Timer( _ => FlushOutput() );
    }

    /// <summary>
    /// The next message, or null when the client has gone.
    /// </summary>
    public JsonObject Read()
    {
        var length = ReadHeader();

        if ( length < 0 )
            return null;

        var content = new byte[length];

        return _input.ReadAtLeast( content, length, throwOnEndOfStream: false ) == length
            ? JsonNode.Parse( content ) as JsonObject ?? throw new InvalidDataException( "A message has to be a JSON object." )
            : null;
    }

    private int ReadHeader()
    {
        const string LengthName = "Content-Length:";
        var length = -1;

        while ( true )
        {
            var line = new StringBuilder();

            for ( var next = _input.ReadByte(); next != '\n'; next = _input.ReadByte() )
            {
                if ( next < 0 )
                    return -1;

                if ( next != '\r' )
                    line.Append( (char) next );
            }

            var text = line.ToString();

            if ( text.Length == 0 )
                return length >= 0 ? length : throw new InvalidDataException( "A message has no Content-Length." );

            if ( text.StartsWith( LengthName, StringComparison.OrdinalIgnoreCase ) &&
                 !(int.TryParse( text[LengthName.Length..], out length ) && length >= 0) )
                throw new InvalidDataException( $"'{text}' is no valid Content-Length." );
        }
    }

    public void SendResponse( JsonObject request, JsonObject body = null )
    {
        var response = CreateResponse( request, success: true );

        if ( body != null )
            response["body"] = body;

        Send( response );
    }

    public void SendError( JsonObject request, string message )
    {
        var response = CreateResponse( request, success: false );

        response["message"] = message;
        response["body"] = new JsonObject
        {
            ["error"] = new JsonObject
            {
                ["id"] = 1,
                ["format"] = message,
                ["showUser"] = (string) request["command"] != "evaluate" // it has a place for the message
            }
        };

        Send( response );
    }

    public void SendEvent( string name, JsonObject body = null )
    {
        var message = new JsonObject { ["type"] = "event", ["event"] = name };

        if ( body != null )
            message["body"] = body;

        Send( message );
    }

    /// <summary>
    /// Sends text of the script. Small pieces are sent together, but always before the next message.
    /// </summary>
    public void SendOutput( string category, string text )
    {
        if ( string.IsNullOrEmpty( text ) )
            return;

        lock ( _gate )
        {
            if ( _pendingCategory != category )
                FlushOutput();

            _pendingCategory = category;

            if ( _pending.Length == 0 )
                _timer.Change( OutputDelay, Timeout.InfiniteTimeSpan );

            _pending.Append( text );

            if ( _pending.Length >= MaxPending )
                FlushOutput();
        }
    }

    private void FlushOutput()
    {
        lock ( _gate )
        {
            if ( _pending.Length == 0 )
                return;

            var text = _pending.ToString();
            _pending.Clear();

            Write( new JsonObject
            {
                ["type"] = "event",
                ["event"] = "output",
                ["body"] = new JsonObject { ["category"] = _pendingCategory, ["output"] = text }
            } );
        }
    }

    private static JsonObject CreateResponse( JsonObject request, bool success ) => new()
    {
        ["type"] = "response",
        ["request_seq"] = request["seq"]?.DeepClone(),
        ["command"] = request["command"]?.DeepClone(),
        ["success"] = success
    };

    private void Send( JsonObject message )
    {
        lock ( _gate )
        {
            FlushOutput();
            Write( message );
        }
    }

    private void Write( JsonObject message )
    {
        message["seq"] = ++_sequence;

        var content = JsonSerializer.SerializeToUtf8Bytes( message );

        try
        {
            _output.Write( Encoding.ASCII.GetBytes( $"Content-Length: {content.Length}\r\n\r\n" ) );
            _output.Write( content );
            _output.Flush();
        }
        catch ( Exception exception ) when ( exception is IOException or ObjectDisposedException )
        {
            // The client has gone, which Read reports
        }
    }

    public void Dispose()
    {
        FlushOutput();
        _timer.Dispose();
    }
}
