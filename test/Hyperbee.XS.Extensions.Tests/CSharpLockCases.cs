namespace Hyperbee.XS.Extensions.Tests;

public static class CSharpLockCases
{
    public static readonly (string Setup, string Result)[] Locks =
    [
        ("var o = new object(); var x = 0; lock ( o ) { x = 5; }", "x"),
        ("var o = new object(); var x = 0; lock ( o ) x++;", "x"),
        ("var o = new object(); var x = 0; lock ( o ) { lock ( o ) { x++; } x++; }", "x"),
        ("var o = new object(); var x = false; lock ( o ) { x = System.Threading.Monitor.IsEntered( o ); }", "x"),
        ("var o = new object(); var x = false; lock ( o ) { x = true; }", "System.Threading.Monitor.IsEntered( o )"),
        ("var o = new object(); try { lock ( o ) { throw new InvalidOperationException(); } } catch ( InvalidOperationException ) { }", "System.Threading.Monitor.IsEntered( o )"),
        ("object o = null; var x = \"\"; try { lock ( o ) { x = \"in\"; } } catch ( ArgumentNullException ) { x += \"none\"; }", "x"),
        ("var o = new object(); var x = 0; for ( var i = 0; i < 5; i++ ) { lock ( o ) { if ( i == 1 ) continue; if ( i == 3 ) break; x += i; } }", "x + \" \" + System.Threading.Monitor.IsEntered( o )"),
        ("var o = new object(); Func<int> f = () => { lock ( o ) { return 5; } };", "f() + \" \" + System.Threading.Monitor.IsEntered( o )"),
        ("var o = new object(); var p = o; var x = false; lock ( o ) { o = new object(); x = System.Threading.Monitor.IsEntered( p ); }", "x + \" \" + System.Threading.Monitor.IsEntered( p )"),
        ("var o = new System.Threading.Lock(); var x = false; lock ( o ) { x = o.IsHeldByCurrentThread; }", "x + \" \" + o.IsHeldByCurrentThread"),
    ];
}
