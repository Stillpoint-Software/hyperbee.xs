namespace SampleHost.Core;

/// <summary>
/// A service whose type is not in the assembly that sets it up.
/// </summary>
public interface IOrders
{
    string Name { get; }
    int Count( int more );
}
