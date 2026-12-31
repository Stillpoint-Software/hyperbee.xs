using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using Microsoft.Extensions.DependencyInjection;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// The interpreter of .NET gives a "ref" parameter a copy, misses exceptions in a "catch" with a "when", and runs
/// a lambda for each call to its delegate.
/// A script gives the same result there as in a compiler.
/// </summary>
[TestClass]
public class InterpreterTests
{
    private static readonly XsParser Xs = new( new XsConfig( TypeResolver.Create( typeof( Enumerable ).Assembly, typeof( List<> ).Assembly, typeof( Interlocked ).Assembly, typeof( InterpreterTests ).Assembly ) )
    {
        Extensions = [.. XsExtensions.Extensions()]
    } );

    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    private const int Threads = 8;
    private const int Times = 2000;

    [TestMethod]
    [DataRow( "var r = 0;", "Interlocked.Increment( ref r );", "r;", 1 )]
    [DataRow( "var r = 0;", "Interlocked.Decrement( ref r );", "-r;", 1 )]
    [DataRow( "var r = 0L;", "Interlocked.Add( ref r, 3L );", "(int) r;", 3 )]
    [DataRow( "var r = 0;", "var o = r; while ( Interlocked.CompareExchange( ref r, o + 1, o ) != o ) { o = r; }", "r;", 1 )]
    [DataRow( "var r = 0; var t = 0;", "Interlocked.Add( ref t, Interlocked.Exchange( ref r, 1 ) == 0 ? 1 : 0 ); Volatile.Write( ref r, 0 );", "t > 0 ? 16000 : 0;", 1 )]
    [DataRow( "var h = new RefHost();", "Interlocked.Increment( ref h.Count );", "h.Count;", 1 )]
    [DataRow( "var h = new RefHost();", "Interlocked.Increment( ref h.Pair.Inner.Z );", "h.Pair.Inner.Z;", 1 )]
    [DataRow( "var a = new int[3];", "Interlocked.Add( ref a[1], 2 );", "a[1];", 2 )]
    [DataRow( "var a = new int[2, 2];", "Interlocked.Increment( ref a[1, 1] );", "a[1, 1];", 1 )]
    [DataRow( "var t = ( 0, 0 );", "Interlocked.Increment( ref t.Item2 );", "t.Item2;", 1 )]
    [DataRow( "var a = new ( int, int )[2];", "Interlocked.Increment( ref a[1].Item2 );", "a[1].Item2;", 1 )]
    [DataRow( "void F( ref int n ) { Interlocked.Increment( ref n ); } var r = 0;", "F( ref r );", "r;", 1 )]
    public void Interlocked_ShouldLoseNoChange( string before, string step, string after, int each )
    {
        var script = $"{before} RefHost.Many( () => {{ {step} }} ); {after}";

        foreach ( var result in RunAll( script ) )
            Assert.AreEqual( Threads * Times * each, result );
    }

    [TestMethod]
    public void Interlocked_ShouldLoseNoChange_InAnAsyncBlock()
    {
        const string script = "async { var r = 0; await Task.WhenAll( Enumerable.Range( 0, 8 ).Select( i => Task.Run( () => { for ( var k = 0; k < 2000; k++ ) Interlocked.Increment( ref r ); } ) ) ); r; }.Result;";

        foreach ( var result in RunAll( script ) )
            Assert.AreEqual( Threads * Times, result );
    }

    [TestMethod]
    [DataRow( "var a = new ( int, int )[1]; RefHost.Bump( ref a[0].Item2 ); a[0].Item2;", 1 )]
    [DataRow( "var a = new RefPair[1]; RefHost.Bump( ref a[0].Inner.Z ); a[0].Inner.Z;", 1 )]
    [DataRow( "var a = new RefPair[1]; RefHost.Set( out a[0].X ); a[0].X;", 9 )]
    [DataRow( "var p = new RefPair(); RefHost.Bump( ref p.Inner.Z ); p.Inner.Z;", 1 )]
    [DataRow( "var h = new RefHost(); RefHost.Bump( ref h.Pair.X ); h.Pair.X;", 1 )]
    [DataRow( "var n = 1; RefHost.AddAndRead( ref n, () => n );", 6 )]
    [DataRow( "var a = new int[1]; RefHost.AddAndRead( ref a[0], () => a[0] );", 5 )]
    [DataRow( "void F( ref int n ) { n += 2; } var a = new ( int, int )[1]; F( ref a[0].Item1 ); a[0].Item1;", 2 )]
    [DataRow( "int F( ref int n, Func<int> g ) { n += 2; return g(); } var n = 1; F( ref n, () => n );", 3 )]
    [DataRow( "var a = new RefPair[1]; new RefHost( ref a[0].X ); a[0].X;", 1 )]
    [DataRow( "enumerable { var a = new RefPair[1]; RefHost.Bump( ref a[0].Inner.Z ); yield a[0].Inner.Z; }.Sum();", 1 )]
    [DataRow( "if ( int.TryParse( \"5\", out var n ) ) return n; 0;", 5 )]
    [DataRow( "var gate = new object(); var t = 0; lock ( gate ) { t++; } t;", 1 )]
    public void Ref_ShouldBeTheVariableItself( string script, int expected )
    {
        foreach ( var result in RunAll( script ) )
            Assert.AreEqual( expected, result );
    }

    [TestMethod]
    [DataRow( "var t = 0; try { t += int.Parse( \"x\" ); } catch ( FormatException ) when ( t == 0 ) { t = 7; } t;", 7 )]
    [DataRow( "var t = 0; try { t = 1 + 2 * ( 3 + int.Parse( \"x\" ) ); } catch ( FormatException e ) when ( e.Message.Length > 3 ) { t = 7; } t;", 7 )]
    [DataRow( "var t = 0; try { t += int.Parse( \"x\" ); } catch ( FormatException ) when ( t > 0 ) { t = 7; } catch { t = 8; } t;", 8 )]
    [DataRow( "async { var t = 1; try { t += int.Parse( \"x\" ); } catch ( FormatException ) when ( t > 0 ) { t = 7; } t; }.Result;", 7 )]
    public void When_ShouldCatch_FromTheMiddleOfAnExpression( string script, int expected )
    {
        foreach ( var result in RunAll( script ) )
            Assert.AreEqual( expected, result );
    }

    [TestMethod]
    public void When_ShouldLetAnotherExceptionPass()
    {
        var lambda = Xs.ParseLambda<Func<int>>( "var t = 0; try { t += int.Parse( \"x\" ); } catch ( FormatException ) when ( t > 0 ) { t = 7; } t;" );

        Assert.ThrowsExactly<FormatException>( () => lambda.Compile( preferInterpretation: true )() );
    }

    [TestMethod]
    [DataRow( "var l = new List<int>(); Action a = () => l.Add( 1 ); Action b = () => l.Add( 2 ); var both = (Action) Delegate.Combine( a, b ); both(); string.Join( \",\", l );", "1,2" )]
    [DataRow( "var l = new List<int>(); Action a = () => l.Add( 1 ); Action b = () => l.Add( 2 ); var all = (Action) Delegate.Combine( new Delegate[] { a, b, a } ); all = (Action) Delegate.Remove( all, b ); all.Invoke(); string.Join( \",\", l );", "1,1" )]
    [DataRow( "var f = () => { }; f(); f.GetType().Name;", "Action" )]
    [DataRow( "object f = (Predicate<int>) ( x => x > 1 ); f.GetType().Name;", "Predicate`1" )]
    [DataRow( "Delegate f = (Predicate<int>) ( x => x > 1 ); f.DynamicInvoke( new object[] { 2 } ).ToString();", "True" )]
    [DataRow( "var f = (Predicate<int>) ( x => x > 1 ); f.Method.ReturnType.Name;", "Boolean" )]
    [DataRow( "var f = ( (Predicate<int>) ( x => x > 1 ), 2 ); f.Item1.ToString();", "System.Predicate`1[System.Int32]" )]
    [DataRow( "var n = 0; Func<int> f = () => ++n; var same = f.Equals( f ); $\"{same} {n}\";", "True 0" )]
    [DataRow( "var n = 0; Func<int> f = () => ++n; f.GetHashCode(); f.GetInvocationList().Length + n + \"\";", "1" )]
    [DataRow( "int F( int n ) => n + 1; Func<int, int> f = F; f.GetType().Name + f( 1 );", "Func`22" )]
    public void Delegate_ShouldBeItself_AndNotRunItsLambda( string script, string expected )
    {
        foreach ( var result in RunAll<string>( script ) )
            Assert.AreEqual( expected, result );
    }

    public delegate int RefDelegate( ref int count, string text );

    [TestMethod]
    public void Input_ShouldKeepItsChange()
    {
        const string script = "var a = new RefPair[1]; RefHost.Bump( ref a[0].X ); count += a[0].X; Interlocked.Add( ref count, text.Length ); count;";

        var lambda = Xs.ParseLambda<RefDelegate>( script, ["count", "text"] );

        foreach ( var run in new[] { lambda.Compile(), HyperbeeCompiler.Compile( lambda ), lambda.Compile( preferInterpretation: true ) } )
        {
            for ( var i = 0; i < 2; i++ )
            {
                var count = 1;
                Assert.AreEqual( 5, run( ref count, "abc" ) );
                Assert.AreEqual( 5, count );
            }
        }
    }

    [TestMethod]
    public void Input_ShouldBeItsOwn_InEachCall()
    {
        var lambda = Xs.ParseLambda<Func<int, Func<int>>>( "Interlocked.Increment( ref n ); () => Interlocked.Increment( ref n );", ["n"] );
        var make = lambda.Compile( preferInterpretation: true );
        var (one, other) = (make( 1 ), make( 10 ));

        Assert.AreEqual( "3,4,12", $"{one()},{one()},{other()}" );
    }

    [TestMethod]
    public void VariableOfTheHost_ShouldKeepItsChange()
    {
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );

        var total = Expression.Variable( typeof( int ), "total" );
        scope.Variables.Add( "total", total );
        scope.Variables.Push();

        var script = Xs.Parse( "Interlocked.Add( ref total, 5 ); var own = 1; Interlocked.Add( ref own, 1 );", scope: scope );
        var body = Expression.Block( [total], Expression.Assign( total, Expression.Constant( 2 ) ), script, total );

        Assert.AreEqual( 7, Expression.Lambda<Func<int>>( body ).Compile( preferInterpretation: true )() );
        Assert.AreEqual( 7, Expression.Lambda<Func<int>>( body ).Compile()() );
    }

    [TestMethod]
    public void Script_ShouldWork_WithoutAValue()
    {
        var a = new int[1];
        var run = Xs.ParseLambda<Action<int[]>>( "Interlocked.Increment( ref a[0] ); if ( a[0] > 5 ) { a[0] = 0; }", ["a"] ).Compile( preferInterpretation: true );

        run( a );
        run( a );

        Assert.AreEqual( 2, a[0] );
    }

    [TestMethod]
    public void Script_ShouldStop_WhenInterrupted()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        var lambda = Xs.ParseLambda<Func<CancellationToken, int>>( "var n = 0; while ( true ) { Interlocked.Increment( ref n ); } n;", ["token"], new XsCompileOptions { Interruptible = true } );

        Assert.ThrowsExactly<OperationCanceledException>( () => lambda.Compile( preferInterpretation: true )( source.Token ) );
    }

    [TestMethod]
    public void Services_ShouldBeThoseOfEachCompile()
    {
        var lambda = Xs.ParseLambda<Func<string>>( "var n = 0; Interlocked.Increment( ref n ); var name = inject<string>; $\"{name} {n}\";" );

        foreach ( var name in new[] { "a", "b" } )
        {
            using var provider = new ServiceCollection().AddSingleton( name ).BuildServiceProvider();
            Assert.AreEqual( $"{name} 1", lambda.Compile( provider, preferInterpretation: true )() );
        }
    }

    [TestMethod]
    public void Text_ShouldBeThatOfTheScript()
    {
        const string script = "var r = 0;\nInterlocked.Increment(ref r);\nr;";

        var tree = Xs.Parse( script );
        var text = tree.ToXS( WriterConfig );

        Assert.AreEqual( script, text.ReplaceLineEndings( "\n" ).Trim() );
        Assert.Contains( "Increment", Expression.Block( tree ).ToXS( WriterConfig ) );
        Assert.Contains( "Increment", Xs.ParseLambda<Func<int>>( script ).ToXS( WriterConfig ) );
        Assert.DoesNotContain( "CompiledScript", tree.ToExpressionString() + Expression.Block( tree ).ToExpressionString() );
    }

    [TestMethod]
    public void Script_ShouldStillGoToAFile()
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly( new AssemblyName( "Saved" ), AssemblyBuilderAccess.Run );
        var type = assembly.DefineDynamicModule( "Saved" ).DefineType( "Saved", TypeAttributes.Public );
        var method = type.DefineMethod( "Run", MethodAttributes.Public | MethodAttributes.Static, typeof( int ), Type.EmptyTypes );

        HyperbeeCompiler.CompileToMethod( Xs.ParseLambda<Func<int>>( "var r = 0; Interlocked.Increment( ref r ); r;" ), method );

        Assert.AreEqual( 1, type.CreateType().GetMethod( "Run" )!.Invoke( null, null ) );
    }

    [TestMethod]
    public void Debugger_ShouldStopAtTheSamePlaces()
    {
        const string script = """
            var a = new RefPair[1];
            void Add( ref int n )
            {
                n += 2;
            }
            Add( ref a[0].X );
            var t = a[0].X;
            try { t += int.Parse( "x" ); }
            catch ( FormatException ) when ( t > 0 ) { t = 7; }
            t;
            """;

        var compiled = Trace( lambda => HyperbeeCompiler.Compile( lambda ) );
        var interpreted = Trace( lambda => lambda.Compile( preferInterpretation: true ) );

        Assert.Contains( "t=2", compiled );
        Assert.Contains( "Enter Add", compiled );
        Assert.AreEqual( compiled, interpreted );

        static string Trace( Func<Expression<Func<int>>, Func<int>> compile )
        {
            var stops = new List<string>();

            var debugger = new XsDebugger
            {
                BreakMode = BreakMode.Statements,
                Handler = stop => stops.Add( $"{stop.Line} {string.Join( ",", stop.Variables.Where( x => x.Value is int ).OrderBy( x => x.Key ).Select( x => $"{x.Key}={x.Value}" ) )}" ),
                FunctionHandler = call => stops.Add( $"{call.Kind} {call.Name}" )
            };

            Assert.AreEqual( 7, compile( Xs.ParseLambda<Func<int>>( script, options: new XsCompileOptions { Debugger = debugger } ) )() );
            return string.Join( "|", stops );
        }
    }

    [TestMethod]
    public void Script_ShouldWork_InALargerTree()
    {
        var script = Xs.Parse( "var r = 0; RefHost.Many( () => { Interlocked.Increment( ref r ); } ); r;" );
        var n = Expression.Parameter( typeof( int ), "n" );

        // In a lambda inside the tree, twice in it, and changed by a visitor of the host

        var inner = Expression.Lambda<Func<int>>( Expression.Add( script, n ) );
        var lambda = Expression.Lambda<Func<int, int>>( Expression.Add( Expression.Invoke( inner ), script ), n );
        var copy = (Expression<Func<int, int>>) new Doubler().Visit( lambda );

        foreach ( var interpret in new[] { false, true } )
        {
            Assert.AreEqual( 2 * Threads * Times + 5, lambda.Compile( interpret )( 5 ) );
            Assert.AreEqual( 2 * Threads * Times * 2 + 5, copy.Compile( interpret )( 5 ) );
        }
    }

    // Counts each step as two

    private sealed class Doubler : ExpressionVisitor
    {
        protected override Expression VisitMethodCall( MethodCallExpression node ) =>
            node.Method.Name == nameof( Interlocked.Increment )
                ? Expression.Call( typeof( Interlocked ), nameof( Interlocked.Add ), null, node.Arguments[0], Expression.Constant( 2 ) )
                : base.VisitMethodCall( node );
    }

    // The script lives as long as its delegate, and no longer

    [TestMethod]
    public void Script_ShouldBeCollected_AfterItsDelegate()
    {
        var tree = Run();

        Collect();
        Assert.IsFalse( tree.IsAlive );

        [MethodImpl( MethodImplOptions.NoInlining )]
        static WeakReference Run()
        {
            var (run, tree) = Create();

            Collect();
            Assert.AreEqual( 1, run() );

            return tree;
        }

        [MethodImpl( MethodImplOptions.NoInlining )]
        static (Func<int>, WeakReference) Create()
        {
            var lambda = Xs.ParseLambda<Func<int>>( "var r = 0; Interlocked.Increment( ref r ); r;" );
            return (lambda.Compile( preferInterpretation: true ), new WeakReference( lambda.Body ));
        }

        static void Collect()
        {
            for ( var i = 0; i < 5; i++ )
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
    }

    private static IEnumerable<int> RunAll( string script ) => RunAll<int>( script );

    private static IEnumerable<T> RunAll<T>( string script )
    {
        var lambda = Xs.ParseLambda<Func<T>>( script );

        yield return HyperbeeCompiler.Compile( lambda )();
        yield return lambda.Compile()();
        yield return lambda.Compile( preferInterpretation: true )();
        yield return Xs.ParseLambda<Func<T>>( Xs.Parse( script ).ToXS( WriterConfig ) ).Compile( preferInterpretation: true )();
    }

    public struct RefInner
    {
        public int Z;
    }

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
}

public struct RefPair
{
    public int X;
    public InterpreterTests.RefInner Inner;
}

public class RefHost
{
    public int Count;
    public RefPair Pair;

    public RefHost()
    {
    }

    public RefHost( ref int count ) => count++;

    public static void Many( Action step ) => InterpreterTests.Many( step );
    public static void Bump( ref int n ) => n++;
    public static void Set( out int n ) => n = 9;

    public static int AddAndRead( ref int n, Func<int> read )
    {
        n += 5;
        return read();
    }
}
