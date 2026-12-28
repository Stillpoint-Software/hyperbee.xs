namespace Hyperbee.XS.Extensions.Tests;

// Initializers inside initializers

public static class CSharpInitializerCases
{
    public static readonly (string Setup, string Result)[] Nested =
    [
        ("", "new NestHost { Part = { Name = \"b\" } }.ToString()"),
        ("", "new NestHost { Part = { Name = \"b\", Size = 3 }, Extra = 4 }.ToString()"),
        ("", "new NestHost { Part = { Inner = { Name = \"c\", Size = 5 } } }.ToString()"),
        ("", "new NestHost { Items = { 1, 2, 3 } }.ToString()"),
        ("", "new NestHost { Items = { 1 } }.ToString()"),
        ("", "new NestHost { Items = { 1, 2, }, }.ToString()"),
        ("", "new NestHost { Items = { } }.ToString()"),
        ("", "new NestHost { Part = { } }.ToString()"),
        ("", "new NestHost { Map = { { \"a\", 1 }, { \"b\", 2 } } }.ToString()"),
        ("", "new NestHost { Map = { { \"a\", 1 } } }.ToString()"),
        ("", "new NestHost { Map = { [\"a\"] = 1, [\"b\"] = 2 } }.ToString()"),
        ("", "new NestHost { Field = { X = 1, Y = 2 } }.ToString()"),
        ("", "new NestHost { Field = { X = 1 }, Part = { Size = 9 } }.ToString()"),
        ("var c = true;", "new NestHost { Items = { c ? 1 : 2 } }.ToString()"),
        ("", "new NestHost { Pairs = { (1, \"a\"), (2, null) } }.Pairs.Count"),
        ("var i = 5;", "new NestHost { Items = { i++, i++ }, Extra = i }.ToString()"),
        ("var d = new Dictionary<string, NestPart> { [\"a\"] = new NestPart(), [\"b\"] = new NestPart { Inner = { Size = 7 } } };", "d[\"b\"].ToString()"),
        ("var i = 0;", "new NestRow { [i++] = { Name = \"x\", Size = i }, [i++] = { Size = i } }.ToString() + i"),
        ("", "new NestRow { [0] = { Inner = { Name = \"y\" } }, First = { Size = 3 } }.ToString()"),
        ("", "new NestHost( 6 ) { Part = { Size = 1 }, Items = { 8 } }.ToString()"),
        ("Func<int, NestHost> f = x => new NestHost { Part = { Size = x }, Items = { x, x + 1 } };", "f( 4 ).ToString()"),
        ("System.Linq.Expressions.Expression<Func<int, NestHost>> f = x => new NestHost { Part = { Size = x }, Items = { x } };", "f.Compile()( 4 ).ToString()"),
        ("var l = new NestHost { Items = { 1 } }.Items; var h = new NestHost { Items = l };", "h.ToString()"),
    ];
}

public struct NestPoint { public int X; public int Y; }

public class NestPart
{
    private NestPart _inner;

    public string Name { get; set; } = "a";
    public int Size { get; set; }
    public NestPart Inner => _inner ??= new NestPart();
    public override string ToString() => $"{Name}{Size}{(_inner == null ? "" : $"({_inner})")}";
}

public class NestHost( int start = 0 )
{
    public NestPoint Field;

    public NestPoint Point { get; set; }
    public NestPart Part { get; } = new();
    public NestPart Nothing { get; set; }
    public int Number { get; set; } = 1;
    public List<int> Items { get; set; } = [start];
    public Dictionary<string, int> Map { get; } = [];
    public List<(int Id, string Text)> Pairs { get; } = [];
    public int Extra { get; set; }
    public override string ToString() => $"{Part}|{string.Join( ",", Items )}|{string.Join( ",", Map )}|{Field.X},{Field.Y}|{Extra}";
}

public class NestRow
{
    private readonly NestPart[] _parts = [new(), new(), new()];

    public NestPart First => _parts[0];
    public NestPart this[int index] => _parts[index];
    public override string ToString() => string.Join( ";", (object[]) _parts );
}
