using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.Expressions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Where an exception came out of a statement, with the variables there. They are a copy.
/// </summary>
internal sealed record ErrorPlace( DebugFrame Frame, IReadOnlyDictionary<string, ParameterExpression> Definitions, IReadOnlyDictionary<string, object> Values )
{
    private static readonly ReadOnlyDictionary<string, ParameterExpression> NoDefinitions = new( new Dictionary<string, ParameterExpression>() );

    /// <summary>
    /// A place whose variables nobody knows.
    /// </summary>
    public static ErrorPlace Of( DebugFrame frame ) => new( frame, NoDefinitions, new Dictionary<string, object>() );
}

/// <summary>
/// An exception that the script stands still at.
/// </summary>
internal sealed record ScriptError( Exception Exception, ErrorPlace Place, bool IsUncaught );

/// <summary>
/// Hears of each exception that comes out of a statement of the script. Compiled scripts call this.
/// </summary>
internal interface IErrorListener
{
    /// <summary>
    /// Whether <see cref="Stop"/> is needed. The variables are collected only then.
    /// </summary>
    bool Wants( Exception exception );

    /// <summary>
    /// Runs while the statement still stands where it threw, before any catch or finally. Always false, so that the exception goes on.
    /// </summary>
    bool Stop( Exception exception, IReadOnlyDictionary<string, ParameterExpression> definitions, Dictionary<string, object> values );
}

/// <summary>
/// Lets the debugger look at an exception where it leaves a statement. The stop before a statement already
/// knows its variables, so this needs nothing else from the parser:
/// <c>try { statement } catch ( Exception e ) when ( listener.Wants( e ) &amp;&amp; listener.Stop( e, ... ) ) { throw; }</c>
/// </summary>
internal sealed class ErrorStops : DeepVisitor
{
    private static readonly MethodInfo WantsMethod = typeof( IErrorListener ).GetMethod( nameof( IErrorListener.Wants ) );
    private static readonly MethodInfo StopMethod = typeof( IErrorListener ).GetMethod( nameof( IErrorListener.Stop ) );
    private static readonly MethodInfo AddMethod = typeof( Dictionary<string, object> ).GetMethod( nameof( Dictionary<string, object>.Add ) );

    // The JIT of .NET takes much longer for each try inside another one: 20 loops inside each other took seconds. So a
    // script with more levels than people write has only its outer statements watched, and those that something else would miss.
    private const int ManyLevels = 10;
    private const int OuterLevels = 4;

    private readonly IErrorListener _listener;
    private readonly int _mostLevels;
    private readonly HashSet<Expression> _entered;
    private readonly Stack<LambdaExpression> _lambdas = new();

    private int _levels; // the statements around this one
    private bool _hasStatements; // whether the code that was visited last has any
    private bool _isInCatch; // whether a catch is nearer than any watched statement
    private Expression _called; // a function that is called right where it is

    private ErrorStops( IErrorListener listener, HashSet<Expression> entered, int mostLevels )
    {
        _mostLevels = mostLevels;
        _listener = listener;
        _entered = entered;
    }

    public static Expression AddTo( Expression script, IErrorListener listener )
    {
        var jumps = new JumpFinder();
        jumps.Visit( script );

        return new ErrorStops( listener, jumps.FindEntered(), jumps.Levels > ManyLevels ? OuterLevels : int.MaxValue ).Visit( script );
    }

    protected override Expression VisitLambda<T>( Expression<T> node )
    {
        _lambdas.Push( node );

        try
        {
            return node == _called ? base.VisitLambda( node ) : VisitApart( () => base.VisitLambda( node ) );
        }
        finally
        {
            _lambdas.Pop();
        }
    }

    protected override Expression VisitInvocation( InvocationExpression node )
    {
        _called = node.Expression;
        return base.VisitInvocation( node );
    }

    // A task keeps the exception of its code

    protected override Expression VisitExtension( Expression node ) =>
        node is AsyncBlockExpression or EnumerableBlockExpression ? VisitApart( () => base.VisitExtension( node ) ) : base.VisitExtension( node );

    // The JIT compiles this code apart from the code around it

    private T VisitApart<T>( Func<T> visit )
    {
        var levels = _levels;
        _levels = 0;

        var result = VisitInCatch( visit );

        _levels = levels;
        return result;
    }

    // A catch ends an exception before a statement around it can see it. Code that runs from elsewhere can have one there.

    private T VisitInCatch<T>( Func<T> visit )
    {
        var wasInCatch = _isInCatch;
        _isInCatch = true;

        var result = visit();

        _isInCatch = wasInCatch;
        return result;
    }

    // A stop, and the statement after it

    protected override Expression VisitBlock( BlockExpression node )
    {
        if ( !IsStatement( node, out var stop ) )
            return base.VisitBlock( node );

        var statement = VisitWatched( node.Expressions[1], () => VariablesOf( stop ), canWatch: !_entered.Contains( node ) );

        return Expression.Block( node.Type, node.Variables, stop, statement );
    }

    // A statement with others inside is left out when there are many around it. An error in it, such as in the condition
    // of a loop, then has the variables of a statement around it. Its line stays right.

    private Expression VisitWatched( Expression code, Func<Dictionary<string, ParameterExpression>> findVariables, bool canWatch = true, bool isFunction = false )
    {
        // The first statement in a function knows more variables than the function

        var isNeeded = _levels < _mostLevels || _isInCatch && !isFunction;
        var wasInCatch = _isInCatch;

        _levels++;
        _hasStatements = false;
        _isInCatch = wasInCatch && (!canWatch || isFunction);

        var result = Visit( code );
        var isWatched = canWatch && (isNeeded || !_hasStatements);

        _levels--;
        _hasStatements = true;
        _isInCatch = wasInCatch;

        return isWatched ? Watch( result, findVariables() ) : result;
    }

    // A function without a block has no statement, but its parameters say what went wrong

    protected override Expression VisitTry( TryExpression node )
    {
        if ( !IsFunction( node ) || _lambdas.Count == 0 )
            return VisitOwnTry( node );

        var parameters = _lambdas.Peek().Parameters.Where( parameter => parameter.Name != null && !parameter.Type.IsByRefLike ).DistinctBy( parameter => parameter.Name ).ToDictionary( parameter => parameter.Name );

        return node.Update( VisitWatched( node.Body, () => parameters, isFunction: true ), null, node.Finally, null );
    }

    private Expression VisitOwnTry( TryExpression node ) => node.Handlers.Count == 0
        ? base.VisitTry( node )
        : node.Update( VisitInCatch( () => Visit( node.Body ) ), Visit( node.Handlers, VisitCatchBlock ), Visit( node.Finally ), Visit( node.Fault ) );

    private TryExpression Watch( Expression statement, Dictionary<string, ParameterExpression> variables )
    {
        var error = Expression.Parameter( typeof( Exception ), "error" );
        var listener = Expression.Constant( _listener, typeof( IErrorListener ) );
        var values = Expression.New( typeof( Dictionary<string, object> ) );

        var collected = variables.Count == 0
            ? (Expression) values
            : Expression.ListInit( values, variables.Select( item => Expression.ElementInit( AddMethod, Expression.Constant( item.Key ), Expression.Convert( item.Value, typeof( object ) ) ) ) );

        var filter = Expression.AndAlso(
            Expression.Call( listener, WantsMethod, error ),
            Expression.Call( listener, StopMethod, error, Expression.Constant( variables, typeof( IReadOnlyDictionary<string, ParameterExpression> ) ), collected ) );

        // The catch never runs. It must not look as if the script goes on after it, because a span that the statement
        // sets would then have an older value there, and none can live across an await or a yield. Hyperbee.Expressions
        // sees that for a loop without an end, and not for a "throw" alone.

        var never = Expression.Loop( Expression.Throw( error ), Expression.Label( statement.Type ) );

        return Expression.MakeTry( statement.Type, statement, null, null, [Expression.Catch( error, never, filter )] );
    }

    private static bool IsStatement( BlockExpression node, out ConditionalExpression stop )
    {
        stop = node.Expressions is [ConditionalExpression { Test: MethodCallExpression { Method: { Name: nameof( StopPoint.Stops ) } method } } first, _] && method.DeclaringType == typeof( StopPoint ) ? first : null;
        return stop != null;
    }

    private static bool IsFunction( TryExpression node ) => node is { Handlers.Count: 0, Finally: MethodCallExpression { Method: var method } } && method.DeclaringType == typeof( FunctionPoint );

    private static Dictionary<string, ParameterExpression> VariablesOf( ConditionalExpression stop )
    {
        var finder = new VariableFinder();
        finder.Visit( stop.IfTrue );
        return finder.Variables;
    }

    // new Dictionary<string, object> { { "x", (object) x } }

    private sealed class VariableFinder : DeepVisitor
    {
        public Dictionary<string, ParameterExpression> Variables { get; } = [];

        protected override ElementInit VisitElementInit( ElementInit node )
        {
            if ( node.Arguments is [ConstantExpression { Value: string name }, UnaryExpression { Operand: ParameterExpression variable }] )
                Variables[name] = variable;

            return node;
        }
    }

    // A goto can enter a statement from outside, but .NET lets none enter a try

    private sealed class JumpFinder : DeepVisitor
    {
        private readonly List<Expression> _path = [];
        private readonly Dictionary<LabelTarget, Expression[]> _labels = [];
        private readonly List<(LabelTarget Target, Expression[] Path)> _jumps = [];

        /// <summary>
        /// The most statements and functions inside each other.
        /// </summary>
        public int Levels { get; private set; }

        public HashSet<Expression> FindEntered()
        {
            var entered = new HashSet<Expression>();

            foreach ( var (target, path) in _jumps )
            {
                if ( _labels.TryGetValue( target, out var to ) )
                    entered.UnionWith( to.Except( path ) );
            }

            return entered;
        }

        protected override Expression VisitBlock( BlockExpression node )
        {
            if ( !IsStatement( node, out _ ) )
                return base.VisitBlock( node );

            VisitInside( node, node.Expressions[1] );
            return node;
        }

        protected override Expression VisitTry( TryExpression node )
        {
            if ( !IsFunction( node ) )
                return base.VisitTry( node );

            VisitInside( node, node.Body );
            return node;
        }

        private void VisitInside( Expression node, Expression code )
        {
            _path.Add( node );
            Levels = Math.Max( Levels, _path.Count );
            Visit( code );
            _path.RemoveAt( _path.Count - 1 );
        }

        protected override Expression VisitLabel( LabelExpression node )
        {
            _labels[node.Target] = [.. _path];
            return base.VisitLabel( node );
        }

        protected override Expression VisitGoto( GotoExpression node )
        {
            _jumps.Add( (node.Target, [.. _path]) );
            return base.VisitGoto( node );
        }
    }
}
