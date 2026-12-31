using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

// Where .NET can't compile code while it runs, its interpreter is all there is. This writes a script so that the
// interpreter runs it right, without what it does wrong, see CompiledScript. Only what needs the variable itself
// can't be written in another way, so the parser refuses it.

internal sealed class InterpretedScript : DeepVisitor
{
    // Whether the code of the lambda that is being visited has a "catch" with a "when"
    private bool _hasFilter;

    // Whether a delegate can have more than one lambda
    private readonly bool _isCombined;

    private InterpretedScript( bool isCombined ) => _isCombined = isCombined;

    public static Expression Create( Expression script ) => new InterpretedScript( new CombineFinder().IsIn( script ) ).VisitBody( script );

    /// <summary>
    /// What is wrong with a call to a method that has to change the variable itself, and not a copy. Null when it works here.
    /// </summary>
    public static string FindMistake( MethodInfo method ) =>
        RuntimeFeature.IsDynamicCodeSupported || !NeedsVariable( method )
            ? null
            : $"'{method.DeclaringType!.Name}.{method.Name}' can't change the variable itself here, only a copy. This app can't compile code while it runs, " +
              "and .NET's interpreter gives a method with 'ref' a copy. Use 'lock', a type such as 'ConcurrentQueue', or a method of a class of the app.";

    private static bool NeedsVariable( MethodInfo method )
    {
        var type = method.DeclaringType;

        return (type == typeof( Interlocked ) || type == typeof( Volatile ) || type == typeof( LazyInitializer ) || type == typeof( Thread ) ||
                type?.FullName == "System.Collections.Immutable.ImmutableInterlocked") &&
            Array.Exists( method.GetParameters(), parameter => parameter.ParameterType.IsByRef );
    }

    /// <summary>
    /// Whether a place is inside a struct that isn't a variable itself, as in a[0].X. The interpreter changes a copy of it.
    /// </summary>
    public static bool IsInStruct( Expression place ) =>
        place is MemberExpression { Member: FieldInfo, Expression: { Type.IsValueType: true } and not ParameterExpression } member && CanAssign( member );

    /// <summary>
    /// Whether a method can change the struct that it is called on.
    /// </summary>
    public static bool ChangesStruct( MethodCallExpression call ) =>
        call.Object is { Type: { IsValueType: true, IsPrimitive: false, IsEnum: false } } target && call.Method.DeclaringType == target.Type &&
        !IsReadOnly( target.Type ) && !IsReadOnly( call.Method );

    private static bool IsReadOnly( MemberInfo member ) =>
        member.GetCustomAttributesData().Any( data => data.AttributeType.FullName == "System.Runtime.CompilerServices.IsReadOnlyAttribute" );

    private static bool CanAssign( Expression place ) => place switch
    {
        ParameterExpression => true,
        MemberExpression { Member: FieldInfo { IsInitOnly: false, IsLiteral: false } } member => member.Expression is not { Type.IsValueType: true } owner || CanAssign( owner ),
        IndexExpression index => index.Indexer is null or { CanWrite: true },
        _ => place.NodeType == ExpressionType.ArrayIndex
    };

    // The rest is only for the interpreter, so it takes the parts of an extension's expression

    protected override Expression VisitExtension( Expression node ) => node.CanReduce ? Visit( node.ReduceAndCheck() )! : node;

    protected override Expression VisitLambda<T>( Expression<T> node ) => node.Update( VisitBody( node.Body ), node.Parameters );

    // The interpreter runs a "when" on the stack of the code around it, on top of what the "try" left there. It reserves
    // no room for that, and takes the error for a false. So this reserves enough, with code that never runs.

    private Expression VisitBody( Expression node )
    {
        var hadFilter = _hasFilter;
        _hasFilter = false;

        var body = Visit( node )!;

        if ( _hasFilter )
        {
            var room = Enumerable.Repeat( Constant( 0 ), 2 * StackDepth.Of( body ) + 10 );
            body = Block( body.Type, IfThen( Constant( false ), NewArrayInit( typeof( int ), room ) ), body );
        }

        _hasFilter = hadFilter;
        return body;
    }

    protected override CatchBlock VisitCatchBlock( CatchBlock node )
    {
        _hasFilter |= node.Filter != null;

        var block = base.VisitCatchBlock( node );

        if ( Environment.Is64BitProcess )
            return block;

        // In 32-bit, an exception of a method in the "when" makes the interpreter skip the next "catch" of the same
        // "try". Compiled code can catch it. The lambda can use the exception of this catch, or of one around it.

        var filter = block.Filter == null || !VariableCounter.CanBeInLambda( block.Filter, block.Variable )
            ? block.Filter
            : Call( FilterMethod, Lambda<Func<bool>>( block.Filter ) );

        return CapturedExceptions.MakeCatch( block.Test, block.Variable, block.Body, filter );
    }

    private static readonly MethodInfo FilterMethod = typeof( CompiledScripts ).GetMethod( nameof( CompiledScripts.IsTrue ) )!;

    // How many values the code of a lambda can have on the stack at a time, or more

    private sealed class StackDepth : DeepVisitor
    {
        private int _depth;
        private int _deepest;

        public static int Of( Expression body )
        {
            var visitor = new StackDepth();
            visitor.Visit( body );
            return visitor._deepest;
        }

        public override Expression Visit( Expression node )
        {
            if ( node == null )
                return null;

            var depth = _depth;
            base.Visit( node );
            Leave( depth + 1 );

            return node;
        }

        protected override Expression VisitBlock( BlockExpression node )
        {
            var depth = _depth;

            foreach ( var expression in node.Expressions )
            {
                Visit( expression );
                _depth = depth;
            }

            return node;
        }

        // A lambda takes the variables that it uses from the stack

        protected override Expression VisitLambda<T>( Expression<T> node )
        {
            Leave( _depth + new VariableCounter().Count( node ) );
            return node;
        }

        private void Leave( int depth )
        {
            _depth = depth;
            _deepest = Math.Max( _deepest, depth );
        }
    }

    private sealed class VariableCounter : DeepVisitor
    {
        private readonly HashSet<ParameterExpression> _variables = [];
        private readonly HashSet<Expression> _assigned = [];

        public int Count( Expression node )
        {
            Visit( node );
            return _variables.Count;
        }

        // A lambda can't use a variable with a span, and it changes only its own copy of the exception

        public static bool CanBeInLambda( Expression filter, ParameterExpression exception )
        {
            var counter = new VariableCounter();
            counter.Visit( filter );

            return !counter._variables.Any( variable => variable.IsByRef || variable.Type.IsByRefLike ) && !counter._assigned.Contains( exception );
        }

        protected override Expression VisitBinary( BinaryExpression node )
        {
            if ( node.NodeType == ExpressionType.Assign )
                _assigned.Add( node.Left );

            return base.VisitBinary( node );
        }

        protected override Expression VisitParameter( ParameterExpression node )
        {
            _variables.Add( node );
            return node;
        }
    }

    // F( ref a[0].X )

    protected override Expression VisitMethodCall( MethodCallExpression node )
    {
        if ( HoldPlaces( node.Object, node.Method, node.Arguments, ( instance, arguments ) => node.Update( instance, arguments ) ) is { } held )
            return Visit( held )!;

        if ( ChangesStruct( node ) && IsInStruct( node.Object ) )
            return Visit( ChangeStruct( node ) )!;

        var isInvoke = node.Object != null && typeof( Delegate ).IsAssignableFrom( node.Object.Type ) && node.Method.Name == "Invoke";

        if ( isInvoke ? !_isCombined : !CanBeDelegate( node.Object ) )
            return base.VisitMethodCall( node );

        return CallOnObject( node.Object, node.Method, node.Arguments ) ?? base.VisitMethodCall( node );
    }

    protected override Expression VisitNew( NewExpression node )
    {
        if ( node.Constructor != null && HoldPlaces( null, node.Constructor, node.Arguments, ( _, arguments ) => node.Update( arguments ) ) is { } held )
            return Visit( held )!;

        return base.VisitNew( node );
    }

    protected override Expression VisitInvocation( InvocationExpression node )
    {
        if ( node.Expression is not LambdaExpression && typeof( Delegate ).IsAssignableFrom( node.Expression.Type ) && node.Expression.Type.GetMethod( "Invoke" ) is { } invoke )
        {
            if ( HoldPlaces( node.Expression, invoke, node.Arguments, node.Update ) is { } held )
                return Visit( held )!;

            if ( _isCombined && CallOnObject( node.Expression, invoke, node.Arguments ) is { } call )
                return call;
        }

        return base.VisitInvocation( node );
    }

    // Gives the method a variable for each place in a struct, and puts the values back. Everything runs once, and in
    // the order of the script. Null when there is no such place.

    private static BlockExpression HoldPlaces( Expression instance, MethodBase method, IReadOnlyList<Expression> arguments, Func<Expression, Expression[], Expression> update )
    {
        var parameters = method.GetParameters();

        if ( parameters.Length != arguments.Count || !Enumerable.Range( 0, parameters.Length ).Any( i => IsReference( i ) && IsInStruct( arguments[i] ) ) )
            return null;

        if ( arguments.Any( argument => argument.Type.IsByRefLike ) || instance is { Type.IsByRefLike: true } )
            return null;

        var holder = new Holder();

        var target = instance == null ? null : instance.Type.IsValueType ? holder.HoldPlace( instance ) : holder.Hold( instance );
        var values = new Expression[arguments.Count];
        var stores = new List<Expression>();

        for ( var i = 0; i < values.Length; i++ )
        {
            if ( !IsReference( i ) )
            {
                values[i] = holder.Hold( arguments[i] );
                continue;
            }

            values[i] = holder.HoldPlace( arguments[i] );

            if ( !IsInStruct( values[i] ) )
                continue;

            var place = values[i];
            values[i] = holder.Read( place );
            stores.Add( Store( place, values[i] ) );
        }

        return holder.With( TryFinally( update( target, values ), Block( typeof( void ), stores ) ) );

        bool IsReference( int i ) => parameters[i].ParameterType.IsByRef && !parameters[i].IsIn;
    }

    // h.Pair.Inner.Move()

    private static BlockExpression ChangeStruct( MethodCallExpression node )
    {
        var holder = new Holder();
        var place = holder.HoldPlace( node.Object );
        var arguments = node.Arguments.Select( ( argument, i ) => node.Method.GetParameters()[i].ParameterType.IsByRef ? argument : holder.Hold( argument ) ).ToArray();
        var copy = holder.Read( place );

        return holder.With( TryFinally( node.Update( copy, arguments ), Store( place, copy ) ) );
    }

    private static Expression Store( Expression place, Expression value )
    {
        if ( !IsInStruct( place ) )
            return Assign( place, value );

        var member = (MemberExpression) place;
        var owner = Variable( member.Expression!.Type, "owner" );

        return Block( typeof( void ), [owner], Assign( owner, member.Expression ), Assign( member.Update( owner ), value ), Store( member.Expression, owner ) );
    }

    private sealed class Holder
    {
        private readonly List<ParameterExpression> _variables = [];
        private readonly List<Expression> _body = [];

        public BlockExpression With( Expression last ) => Block( last.Type, _variables, [.. _body, last] );

        public ParameterExpression Read( Expression value )
        {
            var variable = Variable( value.Type, "held" );
            _variables.Add( variable );
            _body.Add( Assign( variable, value ) );

            return variable;
        }

        public Expression Hold( Expression value ) => value is ConstantExpression or DefaultExpression or LambdaExpression ? value : Read( value );

        // Works out where a place is, and leaves the value there

        public Expression HoldPlace( Expression place ) => place switch
        {
            MemberExpression { Expression: { } owner } member => member.Update( owner.Type.IsValueType ? HoldPlace( owner ) : Hold( owner ) ),
            IndexExpression { Object: { } list } index => index.Update( Hold( list ), index.Arguments.Select( Hold ).ToArray() ),
            BinaryExpression { NodeType: ExpressionType.ArrayIndex } item => ArrayAccess( Hold( item.Left ), Hold( item.Right ) ),
            _ => place
        };
    }

    // A call to a delegate, or to an object that can be one

    protected override Expression VisitMember( MemberExpression node ) =>
        CanBeDelegate( node.Expression ) && node.Member is PropertyInfo { GetMethod: { } get }
            ? CallOnObject( node.Expression, get, [] ) ?? base.VisitMember( node )
            : base.VisitMember( node );

    /// <summary>
    /// Whether a value can be a delegate, also one of a type that a delegate converts to, such as object.
    /// </summary>
    public static bool CanBeDelegate( Expression value ) =>
        value != null && (typeof( Delegate ).IsAssignableFrom( value.Type ) || value.Type.IsAssignableFrom( typeof( MulticastDelegate ) ));

    private Expression CallOnObject( Expression target, MethodInfo method, IReadOnlyList<Expression> arguments )
    {
        if ( method.IsStatic || Array.Exists( method.GetParameters(), parameter => parameter.ParameterType.IsByRef || parameter.ParameterType.IsByRefLike ) )
            return null;

        var values = NewArrayInit( typeof( object ), Visit( arguments.ToList().AsReadOnly() ).Select( argument => Convert( argument, typeof( object ) ) ) );
        var call = Call( CallMethod, Convert( Visit( target )!, typeof( object ) ), Constant( method, typeof( MethodInfo ) ), values );

        return method.ReturnType == typeof( void ) ? Block( typeof( void ), call ) : Convert( call, method.ReturnType );
    }

    private static readonly MethodInfo CallMethod = typeof( CompiledScripts ).GetMethod( nameof( CompiledScripts.CallOnObject ) )!;

    private sealed class CombineFinder : DeepVisitor
    {
        private bool _isFound;

        public bool IsIn( Expression script )
        {
            Visit( script );
            return _isFound;
        }

        protected override Expression VisitMethodCall( MethodCallExpression node )
        {
            _isFound |= IsCombine( node.Method );
            return base.VisitMethodCall( node );
        }
    }

    public static bool IsCombine( MethodInfo method ) => method.Name == nameof( Delegate.Combine ) && method.DeclaringType == typeof( Delegate );
}
