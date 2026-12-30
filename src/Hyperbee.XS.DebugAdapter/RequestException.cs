namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// A request that can't be done, with a message for the person who debugs.
/// </summary>
internal sealed class RequestException( string message ) : Exception( message );
