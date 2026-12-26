using System.Numerics;

namespace Hyperbee.XS.Tests;

public class TestClass
{
    public int PropertyValue { get; set; }
    public int MethodValue() => PropertyValue;

    public TestClass PropertyThis => this;
    public TestClass MethodThis() => this;
    public TestClass this[string v] { get => this; }

    public int this[int i] { get => i; set => i = value; }
    public int this[int i, int j] { get => i + j; }

    public int AddNumbers( int x, int y ) => x + y;

    public static int StaticAddNumbers( int x, int y ) => x + y;

    public T GenericAdd<T>( T x, T y ) where T : INumber<T> => x + y;

    public TestClass( int value )
    {
        PropertyValue = value;
    }
}

public class HostBase
{
    public object Field = "base";
    public object Value => "base";
    public object this[int index] => "base";

    public object Get() => "base";
    public object Get( int value ) => "base";
    public object All( List<int> values ) => "base";
    public object Of<T>( T value ) => "base";
    public object OfMany<T>( List<T> values, T[] other ) => "base";
    public virtual object Name() => "base";
    public string Pick( int value ) => "int";
    public object Mix<T>( T value ) => "base";
    public object Lists( int[] value ) => "base";
    public object Items( int value ) => "base";
    public object Refs( int[] value ) => "base";
    public object Ranks( int[] value ) => "base";
    public string Pick<T>( T value, T other ) => "generic";
}

// Replaces members of its base with ones that give another type, as Task<T> does with ConfigureAwait

public class HostDerived : HostBase
{
    public new int Field = 2;
    public new int Value => 2;
    public new int this[int index] => 2;

    public new int Get() => 2;
    public new int Get( int value ) => 2;
    public new int All( List<int> values ) => 2;
    public new int Of<TValue>( TValue value ) => 2;
    public new int OfMany<TValue>( List<TValue> values, TValue[] other ) => 2;
    public override string Name() => "derived";
    public string Pick( string value ) => "string";

    // These replace nothing, because they take something else

    public string Mix<T>( string value ) => "derived";
    public string Lists( int value ) => "derived";
    public string Items( int[] value ) => "derived";
    public string Refs( ref int value ) => "derived";
    public string Ranks( int[,] value ) => "derived";
}

public interface IHostLow
{
    object Kind { get; }
    object Get();
    int Low( int value );
}

public interface IHostHigh : IHostLow
{
    new int Kind { get; }
    new int Get();
    int High();
}

public class HostParts : IHostHigh
{
    object IHostLow.Kind => "low";
    object IHostLow.Get() => "low";
    public int Kind => 2;
    public int Get() => 2;
    public int Low( int value ) => value;
    public int High() => 3;
    public override string ToString() => "parts";
}
