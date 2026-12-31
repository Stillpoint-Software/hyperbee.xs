using System.Collections;
using Hyperbee.XS.Internal;

namespace Hyperbee.XS.Core;

/// <summary>
/// A set that keeps the order in which its items were added. Several threads can use it at once.
/// </summary>
internal sealed class OrderedSet<T> : IEnumerable<T>
{
    private readonly HashSet<T> _known = [];
    private readonly List<T> _items = [];
    private T[] _snapshot = [];

    public bool Add( T item )
    {
        ThrowIf.Null( item );

        lock ( _known )
        {
            if ( !_known.Add( item ) )
                return false;

            _items.Add( item );
            _snapshot = null;
            return true;
        }
    }

    public void AddRange( IEnumerable<T> items )
    {
        foreach ( var item in items )
            Add( item );
    }

    // What the set has now, also when another thread adds an item in the meantime

    private T[] Snapshot()
    {
        lock ( _known )
            return _snapshot ??= [.. _items];
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>) Snapshot()).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
