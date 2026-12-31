using System.ComponentModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.Expressions.Compiler;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

// The interpreter of .NET gives a "ref" parameter a copy, and writes it back after the call. So
// Interlocked.Increment( ref n ) isn't atomic there, and the change of F( ref a[0].Item2 ) is lost. A "catch"
// with a "when" there can miss an exception. A call to any member of a delegate
// there runs the lambda that it was made from, and only the last one of a combined delegate. A method that changes a
// struct inside another one there changes a copy. A script that needs one
// of these is compiled when it runs, also when the host asked for the interpreter. Compiled code runs the script as it is.
// Where .NET can't compile, InterpretedScript writes it in another way.

internal sealed class CompiledScript : Expression
{
    private readonly Expression[] _inputs;
    private Expression _reduced;

    private CompiledScript( Expression body, Expression[] inputs )
    {
        Body = body;
        _inputs = inputs;
    }

    public Expression Body { get; }

    public override ExpressionType NodeType => ExpressionType.Extension;
    public override Type Type => Body.Type;
    public override bool CanReduce => true;

    public override Expression Reduce() => _reduced ??= Create();

    /// <summary>
    /// Wraps a script that the interpreter would run wrong. Any other script stays as it is.
    /// </summary>
    /// <param name="script">The script.</param>
    /// <param name="inputs">The variables that the script can use and doesn't declare.</param>
    public static Expression Wrap( Expression script, IEnumerable<ParameterExpression> inputs )
    {
        var finder = new Finder();
        finder.Visit( script );

        if ( !finder.IsNeeded || script.Type.IsByRefLike )
            return script;

        var used = inputs.Where( finder.Used.Contains ).Distinct().ToArray();

        return Array.Exists( used, input => input.Type.IsByRefLike )
            ? script
            : new CompiledScript( script, used ).WithTupleNames( script );
    }

    /// <summary>
    /// The script as it was read, to write it as text.
    /// </summary>
    public static Expression Unwrap( Expression node ) => node switch
    {
        CompiledScript script => script.Body,
        LambdaExpression { Body: CompiledScript script } lambda => Lambda( lambda.Type, script.Body, lambda.Name, lambda.TailCall, lambda.Parameters ),
        _ => node
    };

    protected override Expression VisitChildren( ExpressionVisitor visitor )
    {
        var body = visitor.Visit( Body )!;
        var inputs = Array.ConvertAll( _inputs, visitor.Visit );

        return body == Body && inputs.SequenceEqual( _inputs )
            ? this
            : new CompiledScript( body, inputs ).WithTupleNames( body );
    }

    private Expression Create()
    {
        if ( !RuntimeFeature.IsDynamicCodeSupported )
            return InterpretedScript.Create( Body );

        // The script is found by the text itself, and not by its characters. The interpreter keeps the text
        // for as long as the delegate lives, and a text can be saved to a file, which an object can't.

        var key = new string( [.. nameof( CompiledScript )] );
        var probe = Variable( typeof( int ), "probe" );

        CompiledScripts.Add( key, new CompiledScripts.Source( Body, _inputs ) );

        var values = Variable( typeof( object[] ), "values" );
        var result = Variable( typeof( object ), "result" );

        List<Expression> run =
        [
            Assign( values, NewArrayInit( typeof( object ), _inputs.Select( input => Convert( input, typeof( object ) ) ) ) ),
            TryFinally(
                Assign( result, Call( RunMethod, Constant( key ), values ) ),
                Block( typeof( void ), [.. _inputs.Select( ( input, i ) => Assign( input, Convert( ArrayIndex( values, Constant( i ) ), input.Type ) ) ), Empty()] )
            ),
            Type == typeof( void ) ? Empty() : Convert( result, Type )
        ];

        return Condition( Block( [probe], Call( IsCompiledMethod, probe, probe ) ), Body, Block( Type, [values, result], run ), Type );
    }

    private static readonly MethodInfo RunMethod = typeof( CompiledScripts ).GetMethod( nameof( CompiledScripts.Run ) )!;
    private static readonly MethodInfo IsCompiledMethod = typeof( CompiledScripts ).GetMethod( nameof( CompiledScripts.IsCompiled ) )!;

    private sealed class Finder : DeepVisitor
    {
        public HashSet<ParameterExpression> Used { get; } = [];
        public bool IsNeeded { get; private set; }

        protected override Expression VisitParameter( ParameterExpression node )
        {
            Used.Add( node );
            return node;
        }

        protected override CatchBlock VisitCatchBlock( CatchBlock node )
        {
            IsNeeded |= node.Filter != null;
            return base.VisitCatchBlock( node );
        }

        protected override Expression VisitMethodCall( MethodCallExpression node )
        {
            // The variable of a lock is read only after the call
            if ( node.Method.DeclaringType != typeof( Monitor ) )
                Check( node.Method, node.Arguments );

            IsNeeded |= InterpretedScript.IsCombine( node.Method ) ||
                node.Method.Name != "Invoke" && InterpretedScript.CanBeDelegate( node.Object ) ||
                InterpretedScript.IsInStruct( node.Object ) && InterpretedScript.ChangesStruct( node );

            return base.VisitMethodCall( node );
        }

        protected override Expression VisitMember( MemberExpression node )
        {
            IsNeeded |= InterpretedScript.CanBeDelegate( node.Expression );
            return base.VisitMember( node );
        }

        protected override Expression VisitInvocation( InvocationExpression node )
        {
            var type = node.Expression is LambdaExpression lambda ? lambda.Type : node.Expression.Type;

            if ( typeof( Delegate ).IsAssignableFrom( type ) && type.GetMethod( "Invoke" ) is { } invoke )
                Check( invoke, node.Arguments );

            return base.VisitInvocation( node );
        }

        protected override Expression VisitNew( NewExpression node )
        {
            if ( node.Constructor != null )
                Check( node.Constructor, node.Arguments );

            return base.VisitNew( node );
        }

        // The interpreter writes an "out" to a variable, an array item and a field of an object right, but only
        // after the call. An "in" can be a copy, because the method doesn't change it.

        private void Check( MethodBase method, IReadOnlyList<Expression> arguments )
        {
            if ( IsNeeded )
                return;

            var parameters = method.GetParameters();

            for ( var i = 0; i < parameters.Length && i < arguments.Count; i++ )
            {
                var parameter = parameters[i];

                IsNeeded |= parameter.ParameterType.IsByRef && !parameter.IsIn &&
                    arguments[i] is not ConstantExpression and not DefaultExpression &&
                    !(parameter.IsOut && arguments[i] is ParameterExpression);
            }
        }
    }
}

/// <summary>
/// What the tree of a script calls to run compiled in .NET's interpreter. Not for use in other code.
/// </summary>
[EditorBrowsable( EditorBrowsableState.Never )]
public static class CompiledScripts
{
    private static readonly ConditionalWeakTable<string, Source> Sources = new();

    internal static void Add( string key, Source source ) => Sources.Add( key, source );

    /// <summary>
    /// Whether the caller is compiled. Both parameters get the same variable, and the interpreter makes two copies of it.
    /// </summary>
    public static bool IsCompiled( ref int one, ref int other )
    {
        one = 0;
        other = 0;
        one = 1;

        return other == 1;
    }

    /// <summary>
    /// Runs a script, with the values of its inputs. They have their new values after the call.
    /// </summary>
    public static object Run( string key, object[] values ) =>
        Sources.TryGetValue( key, out var source )
            ? source.Run( values )
            : throw new InvalidOperationException( "The script is no longer there." );

    /// <summary>
    /// Calls a method of an object that can be a delegate. The interpreter would run the lambda of the delegate.
    /// </summary>
    public static object CallOnObject( object target, MethodInfo method, object[] arguments ) =>
        target == null
            ? throw new NullReferenceException()
            : method.Invoke( target, BindingFlags.DoNotWrapExceptions, null, arguments, null );

    /// <summary>
    /// Runs the condition of a "when". An exception in it counts as false.
    /// </summary>
    public static bool IsTrue( Func<bool> condition )
    {
        try
        {
            return condition();
        }
        catch
        {
            return false;
        }
    }

    internal sealed class Source( Expression body, Expression[] inputs )
    {
        private readonly Lazy<Func<object[], object>> _run = new( () => Compile( body, inputs ) );

        public object Run( object[] values ) => _run.Value( values );

        private static Func<object[], object> Compile( Expression body, Expression[] inputs )
        {
            var values = Parameter( typeof( object[] ), "values" );
            var places = inputs.Select( input => input as ParameterExpression ).ToArray();

            // The input of a delegate with a "ref" parameter can't be a variable of a block

            for ( var i = 0; i < places.Length; i++ )
            {
                if ( places[i] is not { IsByRef: true } input )
                    continue;

                places[i] = Variable( input.Type, input.Name );
                body = new Replacer( input, places[i] ).Visit( body )!;
            }

            // A place that isn't a variable, such as a field of an object, is the same one in both

            var variables = places.Where( place => place != null ).ToArray();
            var loads = places.Select( ( place, i ) => place == null ? null : Assign( place, Convert( ArrayIndex( values, Constant( i ) ), place.Type ) ) );
            var stores = inputs.Select( ( input, i ) => Assign( ArrayAccess( values, Constant( i ) ), Convert( places[i] ?? input, typeof( object ) ) ) );

            Expression run = body.Type == typeof( void ) ? Block( body, Constant( null ) ) : Convert( body, typeof( object ) );

            if ( inputs.Length > 0 )
                run = Block( variables, [.. loads.Where( load => load != null ), TryFinally( run, Block( stores ) )] );

            var lambda = Lambda<Func<object[], object>>( run, values );

            return HyperbeeCompiler.Compile( lambda );
        }
    }

    private sealed class Replacer( ParameterExpression from, ParameterExpression to ) : DeepVisitor
    {
        protected override Expression VisitParameter( ParameterExpression node ) => node == from ? to : node;
    }
}
