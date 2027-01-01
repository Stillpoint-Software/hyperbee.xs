using System.Collections.Concurrent;

namespace Hyperbee.XS.Extensions.Tests;

// What the scripts of the interpreter's tests use. The app Hyperbee.XS.InterpreterHost has them too.

public struct RefInner
{
    public int Z;

    public int Move( int by ) => Z += by;
}

public struct RefPair
{
    public int X;
    public RefInner Inner;

    public readonly int Sum => X + Inner.Z;
}

public class RefCounter
{
    private int _value;

    public int Increment() => Interlocked.Increment( ref _value );
    public int Value => Volatile.Read( ref _value );
}

public class RefHost
{
    public const int Threads = 8;
    public const int Times = 2000;

    public static IEnumerable<System.Reflection.Assembly> Assemblies =>
    [
        typeof( Enumerable ).Assembly, typeof( List<> ).Assembly, typeof( Interlocked ).Assembly, typeof( ConcurrentQueue<> ).Assembly,
        typeof( ConcurrentBag<> ).Assembly, typeof( RefHost ).Assembly
    ];

    public static RefPair Shared;

    public int Count;
    public RefPair Pair;
    public readonly RefPair Fixed;

    public RefHost()
    {
    }

    public RefHost( ref int count ) => count++;

    public static void Many( Action step )
    {
        var threads = Enumerable.Range( 0, Threads ).Select( _ => new Thread( () =>
        {
            for ( var i = 0; i < Times; i++ )
                step();
        } ) ).ToArray();

        Array.ForEach( threads, thread => thread.Start() );
        Array.ForEach( threads, thread => thread.Join() );
    }

    public static void Bump( ref int n ) => n++;
    public static void Set( out int n ) => n = 9;

    public static string Order( int one, ref int n, int other )
    {
        n = n * 10 + 1;
        return $"{one}{other}";
    }

    public static int AddAndRead( ref int n, Func<int> read )
    {
        n += 5;
        return read();
    }
}

/// <summary>
/// An amount with operators of its own, which .NET can't use for a nullable value without a compiler.
/// </summary>
public readonly record struct RefMoney( int Value )
{
    public static RefMoney operator +( RefMoney a, RefMoney b ) => new( a.Value + b.Value );
    public static RefMoney operator *( RefMoney a, int b ) => new( a.Value * b );
    public static RefMoney operator -( RefMoney a ) => new( -a.Value );
    public static RefMoney operator ++( RefMoney a ) => new( a.Value + 1 );
    public static bool operator <( RefMoney a, RefMoney b ) => a.Value < b.Value;
    public static bool operator >( RefMoney a, RefMoney b ) => a.Value > b.Value;
    public static implicit operator RefMoney( int value ) => new( value );
    public override string ToString() => $"{Value}";
}

/// <summary>
/// An amount whose operators take it with "in", and that has its own ones for "checked".
/// </summary>
public readonly record struct InMoney( int Value )
{
    public static InMoney operator <<( in InMoney a, int b ) => new( a.Value << b );
    public static InMoney operator >>( in InMoney a, int b ) => new( a.Value >> b );
    public static InMoney operator +( in InMoney a, in InMoney b ) => new( a.Value + b.Value );
    public static InMoney operator checked +( in InMoney a, in InMoney b ) => new( checked(a.Value + b.Value) );
    public static InMoney operator -( in InMoney a ) => new( -a.Value );
    public static InMoney operator checked -( in InMoney a ) => new( checked(-a.Value) );
    public static InMoney operator ++( in InMoney a ) => new( a.Value + 1 );
    public static InMoney operator checked ++( in InMoney a ) => new( checked(a.Value + 1) );
    public override string ToString() => $"{Value}";
}
