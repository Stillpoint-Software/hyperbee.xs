using System.Text;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// The console of a script. What it writes becomes output events.
/// </summary>
internal sealed class OutputWriter( ProtocolConnection connection, string category ) : TextWriter
{
    public override Encoding Encoding => Encoding.UTF8;

    public override void Write( char value ) => connection.SendOutput( category, value.ToString() );
    public override void Write( char[] buffer, int index, int count ) => connection.SendOutput( category, new string( buffer, index, count ) );
    public override void Write( ReadOnlySpan<char> buffer ) => connection.SendOutput( category, buffer.ToString() );
    public override void Write( string value ) => connection.SendOutput( category, value );
    public override void WriteLine() => connection.SendOutput( category, NewLine );
    public override void WriteLine( string value ) => connection.SendOutput( category, value + NewLine );
}
