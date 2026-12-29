using System.Linq.Expressions;
using Hyperbee.Expressions.Compiler;

namespace Hyperbee.XS.Extensions.Tests;

/// <summary>
/// A <c>Task&lt;T&gt;</c> is a <c>Task</c> too. A call takes the method that keeps the result, as C# does.
/// </summary>
[TestClass]
public class TaskOverloadTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( "Task.Run( () => Task.FromResult( 5 ) ).Result;" )]
    [DataRow( "Task.WhenAll( new List<Task<int>> { Task.FromResult( 5 ) } ).Result[0];" )]
    [DataRow( "Task.WhenAll( new[] { Task.FromResult( 5 ) } ).Result[0];" )]
    [DataRow( "Task.WhenAll<int>( Task.FromResult( 4 ), Task.FromResult( 5 ) ).Result[1];" )]
    [DataRow( "Task.WhenAll( new[] { 4, 5 }.Select( x => async { await Task.Yield(); return x; } ) ).Result[1];" )]
    [DataRow( "Task.WhenAny( Task.FromResult( 5 ), Task.FromResult( 5 ) ).Result.Result;" )]
    [DataRow( "async { await Task.Run( () => Task.FromResult( 5 ) ); }.Result;" )]

    // Without a result

    [DataRow( "Task.WhenAll( Task.FromResult( 5 ), Task.CompletedTask ).Wait(); 5;" )]
    [DataRow( "Task.WaitAll( Task.FromResult( 4 ), Task.FromResult( 5 ) ); 5;" )]
    [DataRow( "Task.WaitAny( Task.FromResult( 4 ), Task.FromResult( 5 ) ) >= 0 ? 5 : 1;" )]
    [DataRow( "Task.Run( () => Task.CompletedTask ).Wait(); 5;" )]
    public void Call_ShouldKeepTheResultOfATask( string script )
    {
        var lambda = Expression.Lambda<Func<int>>( Xs.Parse( script ) );

        Assert.AreEqual( 5, HyperbeeCompiler.Compile( lambda )() );
        Assert.AreEqual( 5, lambda.Compile()() );
        Assert.AreEqual( 5, lambda.Compile( preferInterpretation: true )() );
    }
}
