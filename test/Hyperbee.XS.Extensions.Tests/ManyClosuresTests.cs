using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// Version 1.7.13 of Hyperbee.Expressions.Compiler makes the first closures of a lambda in another way than the
/// later ones. These scripts make 100 closures from one lambda, and check the values on both sides of that switch.
/// </summary>
[TestClass]
public class ManyClosuresTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    // "@all" is true when the closure at each index of the list gives that index

    private const string Fs = "var fs = new List<Func<int>>();";

    private static Expression<Func<T>> Parse<T>( string script ) => Expression.Lambda<Func<T>>( Xs.Parse( script
        .Replace( "@fs", Fs )
        .Replace( "@all", "Enumerable.Range( 0, 100 ).All( k => fs[k]() == k )" ) ) );

    private static Func<T> Compile<T>( Expression<Func<T>> lambda, bool hyperbee ) =>
        hyperbee ? HyperbeeCompiler.Compile( lambda ) : lambda.Compile();

    public static IEnumerable<object[]> Scripts =>
    [
        // loops
        ["@fs for ( var i = 0; i < 100; i++ ) { var x = i; fs.Add( () => x ); } @all;"],
        ["@fs for ( var i = 0; i < 100; i++ ) { fs.Add( () => i ); } fs.All( f => f() == 100 );"],
        ["@fs foreach ( var i in Enumerable.Range( 0, 100 ) ) { fs.Add( () => i ); } @all;"],
        ["@fs var n = 0; while ( n < 100 ) { var x = n; fs.Add( () => x ); n++; } @all;"],
        ["@fs var n = 0; while ( n < 100 ) { fs.Add( () => n ); n++; } fs.All( f => f() == 100 );"],
        ["@fs for ( var i = 0; i < 10; i++ ) { for ( var j = 0; j < 10; j++ ) { var a = i; var b = j; fs.Add( () => a * 10 + b ); } } @all;"],
        ["@fs for ( var i = 0; i < 200; i++ ) { if ( i % 2 == 1 ) continue; var x = i / 2; fs.Add( () => x ); } @all;"],

        // local functions
        ["@fs Func<int> Make( int x ) => () => x; for ( var i = 0; i < 100; i++ ) { fs.Add( Make( i ) ); } @all;"],
        ["@fs for ( var i = 0; i < 100; i++ ) { var x = i; int F() => x; fs.Add( F ); } @all;"],
        ["@fs void Fill( int x ) { if ( x == 100 ) return; fs.Add( () => x ); Fill( x + 1 ); } Fill( 0 ); @all;"],
        ["@fs for ( var i = 0; i < 100; i++ ) { var x = i; int F() { int G() => x; return G(); } fs.Add( () => F() ); } @all;"],
        ["@fs for ( var i = 0; i < 100; i++ ) { var x = i; int Down( int n ) => n == 0 ? x : Down( n - 1 ); fs.Add( () => Down( 5 ) ); } @all;"],
        ["@fs for ( var i = 0; i < 100; i++ ) { var x = i; bool Even( int n ) => n == 0 ? x >= 0 : Odd( n - 1 ); bool Odd( int n ) => n == 0 ? x < 0 : Even( n - 1 ); fs.Add( () => Even( 4 ) ? x : -1 ); } @all;"],

        // closures that make closures, and closures with many variables
        ["@fs var make = ( int x ) => { var y = x * 2; () => y - x; }; for ( var i = 0; i < 100; i++ ) { fs.Add( make( i ) ); } @all;"],
        ["Func<int> f = () => 0; for ( var i = 0; i < 100; i++ ) { var last = f; f = () => last() + 1; } f() == 100;"],
        ["@fs for ( var i = 0; i < 100; i++ ) { var x = i; "
            + string.Join( " ", Enumerable.Range( 1, 20 ).Select( n => $"var v{n} = {n};" ) )
            + " fs.Add( () => x + " + string.Join( " + ", Enumerable.Range( 1, 20 ).Select( n => $"v{n}" ) ) + " - 210 ); } @all;"],

        // closures that change the same variable
        ["var t = 0; var adds = new List<Action>(); for ( var i = 0; i < 100; i++ ) { var x = i; adds.Add( () => { t += x; } ); } foreach ( var a in adds ) { a(); } t == 4950;"],
        ["@fs var t = 0; for ( var i = 0; i < 100; i++ ) { fs.Add( () => t++ ); } @all && t == 100;"],
        ["var ok = true; for ( var i = 0; i < 100; i++ ) { var t = i; var inc = () => { t++; }; var get = () => t; inc(); inc(); t += 1; ok = ok && get() == i + 3 && t == i + 3; } ok;"],
        ["@fs var sets = new List<Action<int>>(); for ( var i = 0; i < 100; i++ ) { var x = -1; fs.Add( () => x ); sets.Add( v => { x = v; } ); } for ( var i = 0; i < 100; i++ ) { sets[i]( i ); } @all;"],

        // values of other types
        ["var fs = new List<Func<string>>(); for ( var i = 0; i < 100; i++ ) { var s = $\"n{i}\"; fs.Add( () => s ); } Enumerable.Range( 0, 100 ).All( k => fs[k]() == $\"n{k}\" );"],
        ["var fs = new List<Func<long, double, decimal>>(); for ( var i = 0; i < 100; i++ ) { decimal m = i; fs.Add( ( a, b ) => m + (decimal) a + (decimal) b ); } Enumerable.Range( 0, 100 ).All( k => fs[k]( 1L, 0.5 ) == k + 1.5M );"],
        ["var fs = new List<Func<(int A, string B)>>(); for ( var i = 0; i < 100; i++ ) { var x = i; fs.Add( () => (A: x, B: \"b\") ); } Enumerable.Range( 0, 100 ).All( k => fs[k]().A == k && fs[k]().B == \"b\" );"],

        // LINQ
        ["var ok = true; for ( var i = 0; i < 100; i++ ) { var x = i; ok = ok && new int[] { 1, 2, 3 }.Select( a => a + x ).Where( a => a > x + 1 ).Sum() == 2 * x + 5; } ok;"],
        ["var fs = Enumerable.Range( 0, 100 ).Select( x => { Func<int> f = () => x; f; } ).ToList(); @all;"],
        ["var qs = new List<IEnumerable<int>>(); for ( var i = 0; i < 100; i++ ) { var x = i; qs.Add( new int[] { 0, 1 }.Select( a => a + x ) ); } Enumerable.Range( 0, 100 ).All( k => qs[k].Sum() == 2 * k + 1 );"],
        ["Enumerable.Range( 0, 100 ).SelectMany( x => new int[] { 1, 2 }.Select( a => a * x ) ).Sum() == 14850;"],

        // async and enumerable blocks
        ["( async { @fs for ( var i = 0; i < 100; i++ ) { var x = i; if ( i % 10 == 0 ) await Task.Yield(); fs.Add( () => x ); } await Task.Yield(); @all; } ).Result;"],
        ["( async { @fs var t = 0; for ( var i = 0; i < 100; i++ ) { fs.Add( () => t++ ); await Task.Yield(); } @all && t == 100; } ).Result;"],
        ["var ok = true; for ( var i = 0; i < 100; i++ ) { var x = i; var f = () => async { await Task.Yield(); x; }; ok = ok && f().Result == i; } ok;"],
        ["var fs = enumerable { for ( var i = 0; i < 100; i++ ) { var x = i; Func<int> f = () => x; yield f; } }.ToList(); @all;"],
        ["var ok = true; for ( var i = 0; i < 100; i++ ) { var x = i; var f = () => enumerable { yield x; yield x + 1; }; ok = ok && f().Sum() == 2 * i + 1; } ok;"],

        // errors, and delegates as values
        ["var ok = 0; for ( var i = 0; i < 100; i++ ) { var x = i; Func<int> f = () => { if ( x >= 0 ) throw new ArgumentException( $\"e{x}\" ); x; }; try { f(); } catch ( ArgumentException e ) { if ( e.Message == $\"e{i}\" ) ok++; } } ok == 100;"],
        ["var ok = true; for ( var i = 0; i < 100; i++ ) { var x = i; Func<int, int> f = a => a + x; ok = ok && f.Invoke( 1 ) == i + 1 && (int) f.DynamicInvoke( new object[] { 2 } ) == i + 2 && f.GetType() == typeof( Func<int, int> ); } ok;"],
        ["var t = 0; Action all = () => { }; for ( var i = 0; i < 100; i++ ) { var x = i; Action a = () => { t += x; }; all = (Action) Delegate.Combine( all, a ); if ( x % 2 == 1 ) all = (Action) Delegate.Remove( all, a ); } all(); t == 2450;"],
    ];

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void Closures_ShouldKeepTheirValues( string script )
    {
        var lambda = Parse<bool>( script );

        Assert.IsTrue( Compile( lambda, hyperbee: false )(), "the .NET compiler" );

        // the later runs start after the switch

        var run = Compile( lambda, hyperbee: true );

        for ( var i = 0; i < 5; i++ )
            Assert.IsTrue( run(), $"run {i}" );
    }

    [TestMethod]
    [DynamicData( nameof( Scripts ) )]
    public void Closures_ShouldKeepTheirValues_OnManyThreads( string script )
    {
        var run = Compile( Parse<bool>( script ), hyperbee: true );

        AssertOnThreads( _ => run() );
    }

    public static IEnumerable<object[]> Shapes =>
        from count in Enumerable.Range( 0, 19 )
        from type in new[] { "int", "string", "decimal", "int?" }
        from action in new[] { false, true }
        select new object[] { count, type, action };

    [TestMethod]
    [DynamicData( nameof( Shapes ) )]
    public void Closures_ShouldWork_WithAnyNumberOfParameters( int count, string type, bool action )
    {
        // each parameter gets its own value, so that a wrong order shows

        var names = Enumerable.Range( 1, count ).Select( n => $"a{n}" ).ToArray();
        var parameters = string.Join( ", ", names.Select( n => $"{type} {n}" ) );
        var text = $"$\"{{x}}{string.Concat( names.Select( n => $",{{{n}}}" ) )}\"";
        var values = string.Join( ", ", Enumerable.Range( 1, count ).Select( n => type == "string" ? $"\"{n}\"" : type == "int" ? $"{n}" : $"({type}) {n}" ) );
        var expected = string.Concat( Enumerable.Range( 1, count ).Select( n => $",{n}" ) );

        var body = action ? $"{{ result = {text}; }}" : text;
        var call = action ? $"f( {values} );" : $"result = f( {values} );";

        var lambda = Parse<bool>( $$"""
            var ok = true;
            for ( var i = 0; i < 100; i++ )
            {
                var x = i;
                var result = "";
                var f = ( {{parameters}} ) => {{body}};
                {{call}}
                ok = ok && result == $"{i}{{expected}}";
            }
            ok;
            """ );

        Assert.IsTrue( Compile( lambda, hyperbee: false )(), "the .NET compiler" );
        Assert.IsTrue( Compile( lambda, hyperbee: true )() );
    }

    [TestMethod]
    [DataRow( "Predicate<int> f = a => a == x; ok = ok && f( i ) && !f( -1 );" )]
    [DataRow( "Comparison<string> f = ( a, b ) => a.Length - b.Length + x; ok = ok && f( \"abc\", \"a\" ) == i + 2;" )]
    [DataRow( "Converter<int, long> f = a => (long) a + x; ok = ok && f( 1 ) == i + 1;" )]
    [DataRow( "var seen = -1; EventHandler f = ( s, e ) => { seen = x; }; f( null, EventArgs.Empty ); ok = ok && seen == i;" )]
    [DataRow( "var seen = -1; System.Threading.ThreadStart f = () => { seen = x; }; var t = new System.Threading.Thread( f ); t.Start(); t.Join(); ok = ok && seen == i;" )]
    [DataRow( "Func<object, object> f = a => a ?? (object) x; ok = ok && (int) f( null ) == i;" )]
    [DataRow( "Func<DateTime, TimeSpan, DateTime> f = ( d, s ) => d.Add( s ).AddDays( x ); ok = ok && f( DateTime.UnixEpoch, TimeSpan.FromDays( 1 ) ) == DateTime.UnixEpoch.AddDays( i + 1 );" )]
    [DataRow( "Func<int?> f = () => x % 2 == 0 ? (int?) x : null; ok = ok && f() == ( i % 2 == 0 ? (int?) i : null );" )]
    [DataRow( "Func<Func<int>> f = () => () => x; ok = ok && f()() == i;" )]
    public void Closures_ShouldWork_WithOtherDelegateTypes( string body )
    {
        var lambda = Parse<bool>( $"var ok = true; for ( var i = 0; i < 100; i++ ) {{ var x = i; {body} }} ok;" );

        Assert.IsTrue( Compile( lambda, hyperbee: false )(), "the .NET compiler" );
        Assert.IsTrue( Compile( lambda, hyperbee: true )() );
    }

    [TestMethod]
    [DataRow( false )]
    [DataRow( true )]
    public void Closures_ShouldNotShareVariables_BetweenRuns( bool hyperbee )
    {
        // one closure in each run, so that the switch comes between two runs

        var run = Compile( Parse<Func<int>>( "var n = 0; Func<int> f = () => ++n; f;" ), hyperbee );
        var counters = Enumerable.Range( 0, 100 ).Select( _ => run() ).ToArray();

        for ( var i = 0; i < counters.Length; i++ )
        {
            for ( var n = 1; n <= i; n++ )
                Assert.AreEqual( n, counters[i](), $"closure {i}" );
        }

        Assert.IsTrue( counters.Select( ( f, i ) => f() == i + 1 ).All( ok => ok ) );
    }

    [TestMethod]
    [DataRow( false )]
    [DataRow( true )]
    public void Closures_ShouldKeepTheirValues_WhenThreadsMakeThemFromOneScript( bool hyperbee )
    {
        for ( var round = 0; round < 20; round++ )
        {
            var make = Compile( Parse<Func<int, Func<int>>>( "Func<int, Func<int>> make = x => () => x; make;" ), hyperbee )();

            AssertOnThreads( thread =>
            {
                var fs = Enumerable.Range( thread * 1000, 100 ).Select( x => (x, f: make( x )) ).ToArray();
                return fs.All( p => p.f() == p.x );
            } );
        }
    }

    [TestMethod]
    public void Closures_ShouldBeEqual_AsWithTheNetCompiler()
    {
        const string Script = "var fs = new List<Func<int>>(); for ( var i = 0; i < 100; i++ ) { var x = i; fs.Add( () => x ); } fs;";

        foreach ( var hyperbee in new[] { false, true } )
        {
            var fs = Compile( Parse<List<Func<int>>>( Script ), hyperbee )();

            Assert.AreEqual( 100, fs.Distinct().Count(), $"Hyperbee: {hyperbee}" );
            Assert.IsTrue( fs.All( f => f.Equals( f ) && f.GetInvocationList().Length == 1 ), $"Hyperbee: {hyperbee}" );
        }
    }

    // version 1.7.14 of the compiler gives an object[]

    [TestMethod]
    [DataRow( false )]
    [DataRow( true )]
    public void Closures_ShouldHaveAClosureAsTarget( bool hyperbee )
    {
        var fs = Compile( Parse<List<Delegate>>(
            "var fs = new List<Delegate>(); for ( var i = 0; i < 3; i++ ) { var x = i; Func<int> f = () => x; fs.Add( f ); } fs;" ), hyperbee )();

        for ( var i = 0; i < fs.Count; i++ )
        {
            var type = fs[i].Target!.GetType();
            Assert.AreEqual( "System.Runtime.CompilerServices.Closure", type.FullName );

            var locals = (object[]) type.GetField( "Locals" )!.GetValue( fs[i].Target )!;
            Assert.IsTrue( locals.OfType<StrongBox<int>>().Any( box => box.Value == i ), $"closure {i}" );
        }
    }

    [TestMethod]
    [DataRow( "Func<int>", "() => x", false )]
    [DataRow( "Func<int>", "() => x", true )]
    [DataRow( "Func<int, string, int>", "( a, s ) => a + x", false )]
    [DataRow( "Func<int, string, int>", "( a, s ) => a + x", true )]
    [DataRow( "Action<string>", "s => { t = x; }", false )]
    [DataRow( "Action<string>", "s => { t = x; }", true )]
    [DataRow( "Predicate<int>", "a => a == x", false )]
    [DataRow( "Predicate<int>", "a => a == x", true )]
    public void Closures_ShouldHaveTheSameMethod( string type, string closure, bool hyperbee )
    {
        var fs = Compile( Parse<List<Delegate>>(
            $"var t = 0; var fs = new List<Delegate>(); for ( var i = 0; i < 100; i++ ) {{ var x = i; {type} f = {closure}; fs.Add( f ); }} fs;" ), hyperbee )();

        var invoke = fs[0].GetType().GetMethod( "Invoke" )!;
        var expected = invoke.GetParameters().Select( p => p.ParameterType ).ToArray();
        var first = fs[0].Method;

        for ( var i = 0; i < fs.Count; i++ )
        {
            var method = fs[i].Method;
            var parameters = method.GetParameters().Select( p => p.ParameterType ).ToArray();

            Assert.AreEqual( first, method, $"closure {i}" );
            Assert.AreEqual( first.Name, method.Name, $"closure {i}" );
            Assert.AreEqual( invoke.ReturnType, method.ReturnType, $"closure {i}" );
            Assert.IsTrue( method.IsStatic, $"closure {i}" );

            // the first parameter is the object that holds the variables

            Assert.AreEqual( expected.Length + 1, parameters.Length, $"closure {i}" );
            CollectionAssert.AreEqual( expected, parameters[1..], $"closure {i}" );
            Assert.IsInstanceOfType( fs[i].Target, parameters[0], $"closure {i}" );
        }

        Assert.AreEqual( 100, fs.Select( f => f.Target ).Distinct( ReferenceEqualityComparer.Instance ).Count() );
    }

    [TestMethod]
    [DataRow( false )]
    [DataRow( true )]
    public void Closures_ShouldKeepTheirValues_ThroughGarbageCollection( bool hyperbee )
    {
        var fs = Make();

        for ( var round = 0; round < 5; round++ )
        {
            Collect();

            for ( var i = 0; i < fs.Length; i++ )
                Assert.AreEqual( $"n{i}:{round + 1}", fs[i](), $"closure {i}" );
        }

        // the compiled script itself is gone after this

        [MethodImpl( MethodImplOptions.NoInlining )]
        Func<string>[] Make() => Compile( Parse<List<Func<string>>>(
            "var fs = new List<Func<string>>(); for ( var i = 0; i < 5000; i++ ) { var s = $\"n{i}\"; var n = 0; fs.Add( () => { n++; $\"{s}:{n}\"; } ); } fs;" ), hyperbee )().ToArray();
    }

    [TestMethod]
    [DataRow( 0, false )]
    [DataRow( 0, true )]
    [DataRow( 31, true )]
    [DataRow( 32, true )]
    [DataRow( 33, true )]
    [DataRow( 99, false )]
    [DataRow( 99, true )]
    public void Closure_ShouldWork_WhenItIsTheOnlyOneLeft( int index, bool hyperbee )
    {
        var f = Make();

        for ( var i = 1; i <= 5; i++ )
        {
            Collect();
            Assert.AreEqual( index + i, f() );
        }

        [MethodImpl( MethodImplOptions.NoInlining )]
        Func<int> Make() => Compile( Parse<List<Func<int>>>(
            "var fs = new List<Func<int>>(); for ( var i = 0; i < 100; i++ ) { var x = i; fs.Add( () => ++x ); } fs;" ), hyperbee )()[index];
    }

    [TestMethod]
    [DataRow( false )]
    [DataRow( true )]
    public void Closures_ShouldLetGoOfTheirVariables( bool hyperbee )
    {
        // the function that makes the closures stays alive, and none of the closures does

        var make = Compile( Parse<Func<object, Func<object>>>( "Func<object, Func<object>> make = x => () => x; make;" ), hyperbee )();
        var values = Fill();

        Collect();

        var alive = Enumerable.Range( 0, values.Length ).Where( i => values[i].IsAlive ).ToArray();

        Assert.AreEqual( "", string.Join( ",", alive ), "the closures with these numbers keep their variable" );
        Assert.AreEqual( 5, make( 5 )() );

        [MethodImpl( MethodImplOptions.NoInlining )]
        WeakReference[] Fill() => Enumerable.Range( 0, 100 ).Select( _ =>
        {
            var value = new byte[1000];
            Assert.AreSame( value, make( value )() );
            return new WeakReference( value );
        } ).ToArray();
    }

    private static void Collect()
    {
        for ( var i = 0; i < 3; i++ )
        {
            GC.Collect( GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true );
            GC.WaitForPendingFinalizers();
        }
    }

    private static void AssertOnThreads( Func<int, bool> action )
    {
        using var start = new Barrier( 8 );
        var results = new object[8];

        var threads = Enumerable.Range( 0, 8 ).Select( n => new Thread( () =>
        {
            start.SignalAndWait();

            try
            {
                results[n] = Enumerable.Range( 0, 5 ).All( _ => action( n ) );
            }
            catch ( Exception e )
            {
                results[n] = e;
            }
        } ) ).ToArray();

        foreach ( var thread in threads )
            thread.Start();

        foreach ( var thread in threads )
            thread.Join();

        foreach ( var result in results )
            Assert.AreEqual( true, result );
    }
}
