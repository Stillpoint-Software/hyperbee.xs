using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

// break and continue with the standard extensions loaded. The extensions add
// a yield-break parser under the "break" keyword, which must only take effect
// inside an enumerable block, and the extension loops must give break and
// continue somewhere to go.
[TestClass]
public class LoopControlTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    // A break that does not leave its loop would hang the test run, so the
    // compiled delegate runs on a worker with a deadline.
    private static T RunWithDeadline<T>( Func<T> function )
    {
        var task = Task.Run( function );

        if ( !task.Wait( TimeSpan.FromSeconds( 10 ) ) )
            Assert.Fail( "The script did not finish: break did not leave the loop." );

        return task.Result;
    }

    [TestMethod]
    public void Break_ShouldLeaveLoop_WithExtensions()
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            loop
            {
                x++;
                if ( x == 3 )
                    break;
            }
            x;
            """ );

        var compiled = Lambda<Func<int>>( expression ).Compile();

        Assert.AreEqual( 3, RunWithDeadline( compiled ) );
    }

    [TestMethod]
    public void Break_ShouldLeaveFor_WithExtensions()
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            for ( var i = 0; i < 10; i++ )
            {
                if ( i == 4 )
                    break;
                x += i;
            }
            x;
            """ );

        var compiled = Lambda<Func<int>>( expression ).Compile();

        Assert.AreEqual( 0 + 1 + 2 + 3, RunWithDeadline( compiled ) );
    }

    [TestMethod]
    public void Continue_ShouldSkipRestOfFor_WithExtensions()
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            for ( var i = 0; i < 5; i++ )
            {
                if ( i == 3 )
                    continue;
                x += i;
            }
            x;
            """ );

        var compiled = Lambda<Func<int>>( expression ).Compile();

        Assert.AreEqual( 0 + 1 + 2 + 4, RunWithDeadline( compiled ) );
    }

    [TestMethod]
    public void BreakAndContinue_ShouldWork_InWhile()
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            var i = 0;
            while ( true )
            {
                i++;
                if ( i == 2 )
                    continue;
                if ( i == 5 )
                    break;
                x += i;
            }
            x;
            """ );

        var compiled = Lambda<Func<int>>( expression ).Compile();

        Assert.AreEqual( 1 + 3 + 4, RunWithDeadline( compiled ) );
    }

    [TestMethod]
    public void BreakAndContinue_ShouldWork_InForEach()
    {
        var expression = Xs.Parse(
            """
            var x = 0;
            var items = new int[] { 1, 2, 3, 4, 5 };
            foreach ( var item in items )
            {
                if ( item == 2 )
                    continue;
                if ( item == 4 )
                    break;
                x += item;
            }
            x;
            """ );

        var compiled = Lambda<Func<int>>( expression ).Compile();

        Assert.AreEqual( 1 + 3, RunWithDeadline( compiled ) );
    }

    [TestMethod]
    public void Break_ShouldLeaveLoop_InsideEnumerable()
    {
        // As in a C# iterator, a break inside a loop leaves the loop and the
        // enumerable goes on; only a break outside any loop ends it.
        var expression = Xs.Parse(
            """
            enumerable {
                for ( var i = 0; i < 10; i++ )
                {
                    if ( i == 2 )
                        break;
                    yield i;
                }
                yield 9;
                break;
                yield 10;
            }
            """ );

        var compiled = Lambda<Func<IEnumerable<int>>>( expression ).Compile();
        var result = RunWithDeadline( () => compiled().ToArray() );

        CollectionAssert.AreEqual( new[] { 0, 1, 9 }, result );
    }
}
