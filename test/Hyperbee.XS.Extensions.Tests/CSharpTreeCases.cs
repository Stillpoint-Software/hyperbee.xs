using System.Linq.Expressions;

namespace Hyperbee.XS.Extensions.Tests;

// Lambdas that a method or a variable takes as a tree, to read them and not to run them

public static class CSharpTreeCases
{
    public static readonly (string Setup, string Result)[] Trees =
    [
        ("Expression<Func<int, int>> e = x => x + 1;", "e.ToString()"),
        ("Expression<Func<int, int>> e = x => x + 1;", "e.Compile()( 41 )"),
        ("Expression<Func<int, int>> e = ( int x ) => x + 1;", "e.ToString()"),
        ("Expression<Func<int, long>> e = x => x;", "e.Compile()( 41 )"),
        ("Expression<Func<string, int, bool>> e = ( s, n ) => s.Length > n;", "e.ToString()"),
        ("Expression<Func<int>> e = () => 42;", "e.Compile()()"),
        ("Expression<Func<int, int>> e; e = x => x * 2;", "e.Compile()( 21 )"),
        ("Expression<Func<Holder, int>> e = h => h.Number;", "( (MemberExpression) e.Body ).Member.Name"),
        ("Expression<Func<Holder, bool>> e = h => h.Next.Number > 1 && h.Number == 2;", "e.ToString()"),
        ("Expression<Func<int[], bool>> e = x => x.Any( y => y > 1 );", "e.ToString()"),
        ("Expression<Func<int, Func<int, int>>> e = x => y => x + y;", "e.Compile()( 40 )( 2 )"),
        ("var n = 40; Expression<Func<int, int>> e = x => x + n; n = 41;", "e.Compile()( 1 )"),
        ("var e = (Expression<Func<int, int>>) ( x => x + 1 );", "e.Compile()( 41 )"),
        ("var t = new TreeHost();", "t.Text( x => x.Number > 1 )"),
        ("var t = new TreeHost();", "t.Name( x => x.Number )"),
        ("var t = new TreeHost();", "t.Name( x => x.Next )"),
        ("var t = new TreeHost();", "t.Count( x => x.Number > 1, 5 )"),
        ("IQueryable<int> q = new[] { 1, 2, 3 }.AsQueryable();", "q.Where( x => x > 1 )"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable();", "q.Where( x => x > 1 ).Expression.ToString()"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable(); var n = 2;", "q.Where( x => x >= n ).Select( x => x * 10 ).Sum()"),
        ("var q = new List<string> { \"b\", \"a\", \"cc\" }.AsQueryable();", "q.OrderByDescending( x => x.Length ).ThenBy( x => x ).ToList()"),
        ("var q = new List<string> { \"b\", \"a\", \"cc\" }.AsQueryable();", "q.GroupBy( x => x.Length ).Select( g => g.Key * 10 + g.Count() ).ToArray()"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable();", "q.Count( x => x > 1 )"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable();", "q.Sum( x => x * 2 )"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable();", "q.Average( x => x * 2 )"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable();", "q.Max( x => -x )"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable();", "q.First( x => x > 1 )"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable();", "q.Any( x => x > 5 )"),
        ("var q = new[] { 1, 2, 3 }.AsQueryable();", "q.Aggregate( 0, ( a, b ) => a + b )"),
        ("var q = new[] { 1, 2 }.AsQueryable();", "q.SelectMany( x => new[] { x, x } ).Count()"),
        ("var q = new[] { 1, 2 }.AsQueryable();", "q.Join( new[] { 2, 3 }, a => a, b => b, ( a, b ) => a * b ).First()"),
        ("var q = new[] { 1, 2 }.AsQueryable();", "q.Select( x => new { Id = x } ).First( x => x.Id > 1 ).Id"),
        ("var q = new[] { 1, 2 }.AsQueryable();", "q.Select( x => new Holder { Number = x } ).First( h => h.Number > 1 ).Number"),
        ("var q = new[] { ( id: 1, n: 2 ) }.AsQueryable();", "q.Select( x => x.n ).First()"),
    ];
}

public class TreeHost
{
    public string Text( Expression<Func<Holder, bool>> test ) => test.ToString();
    public string Name<T>( Expression<Func<Holder, T>> member ) => $"{typeof( T ).Name} {((MemberExpression) member.Body).Member.Name}";
    public int Count( Expression<Func<Holder, bool>> test, int number ) => test.Compile()( new Holder { Number = number } ) ? 1 : 0;
    public string Either( Func<int, int> run ) => "runs";
    public string Either( Expression<Func<int, int>> read ) => "reads";
}
