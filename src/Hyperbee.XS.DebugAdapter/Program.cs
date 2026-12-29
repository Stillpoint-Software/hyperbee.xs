using Hyperbee.XS.DebugAdapter;

// Taken before anything can write, so that the output of a script never gets into the protocol

using var streams = StandardStreams.Take();
using var connection = new ProtocolConnection( streams.Input, streams.Output );

return new Adapter( connection, streams ).Run();
