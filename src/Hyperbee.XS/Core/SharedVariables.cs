using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Hyperbee.XS.Core;

// Each command of a prompt is a script of its own, with its own copy of the variables. A lambda, a
// function or an async block can go on after its command, so a variable that one uses has a single
// place, which all the commands share.

internal abstract class SharedVariable
{
    private static readonly ConditionalWeakTable<Dictionary<string, object>, Dictionary<ParameterExpression, SharedVariable>> States = new();

    private object _known; // what the state had last
    private bool _isKnown;

    private string Name { get; init; }

    public abstract Expression Place { get; }

    protected abstract object Value { get; set; }

    /// <summary>
    /// The shared place of a variable, or null when it has none and the script doesn't need one.
    /// </summary>
    public static SharedVariable Find( Dictionary<string, object> state, ParameterExpression variable, bool create )
    {
        var shared = States.GetOrCreateValue( state );

        if ( !shared.TryGetValue( variable, out var found ) && create && !variable.Type.IsByRefLike )
            shared[variable] = found = (SharedVariable) Activator.CreateInstance( typeof( Shared<> ).MakeGenericType( variable.Type ), variable.Name );

        return found;
    }

    /// <summary>
    /// Writes what the variables of a prompt are now to its state.
    /// </summary>
    public static void Refresh( Dictionary<string, object> state, IEnumerable<ParameterExpression> variables )
    {
        if ( !States.TryGetValue( state, out var shared ) )
            return;

        foreach ( var variable in variables )
        {
            if ( shared.TryGetValue( variable, out var found ) && !found.IsChanged( state ) )
                found.Store( state );
        }
    }

    // A host can change the state between two commands

    private bool IsChanged( Dictionary<string, object> state ) =>
        !_isKnown || !state.TryGetValue( Name, out var value ) || !ReferenceEquals( value, _known );

    public void Load( Dictionary<string, object> state )
    {
        if ( !IsChanged( state ) )
            return;

        Value = state.TryGetValue( Name, out var value ) ? value : null;
        (_known, _isKnown) = (value, true);
    }

    public void Store( Dictionary<string, object> state ) => (state[Name], _isKnown) = (_known = Value, true);

    private sealed class Shared<T> : SharedVariable
    {
        private readonly StrongBox<T> _box = new();

        public Shared( string name )
        {
            Name = name;
            Place = Expression.Field( Expression.Constant( _box ), nameof( StrongBox<T>.Value ) );
        }

        public override Expression Place { get; }

        protected override object Value
        {
            get => _box.Value;
            set => _box.Value = value is T typed ? typed : default;
        }
    }
}

/// <summary>
/// Finds the variables that code uses which can go on after the script: a lambda or an async block.
/// </summary>
internal sealed class SharedVariableFinder : DeepVisitor
{
    private int _depth;

    public HashSet<ParameterExpression> Found { get; } = [];

    public override Expression Visit( Expression node )
    {
        if ( node == null || !ValueJumps.RunsOnItsOwn( node ) )
            return base.Visit( node );

        _depth++;
        base.Visit( node );
        _depth--;

        return node;
    }

    protected override Expression VisitLambda<T>( Expression<T> node )
    {
        _depth++;
        base.VisitLambda( node );
        _depth--;

        return node;
    }

    protected override Expression VisitParameter( ParameterExpression node )
    {
        if ( _depth > 0 )
            Found.Add( node );

        return node;
    }
}

/// <summary>
/// Puts another expression in the place of each variable: a variable, or a shared place.
/// </summary>
internal sealed class VariableReplacer( Dictionary<ParameterExpression, Expression> places ) : DeepVisitor
{
    protected override Expression VisitParameter( ParameterExpression node ) => places.GetValueOrDefault( node, node );

    protected override Expression VisitBlock( BlockExpression node )
    {
        // A shared variable is not a variable of the block

        return node.Variables.Any( IsShared )
            ? base.VisitBlock( Expression.Block( node.Type, node.Variables.Where( variable => !IsShared( variable ) ), node.Expressions ) )
            : base.VisitBlock( node );
    }

    private bool IsShared( ParameterExpression variable ) => places.TryGetValue( variable, out var place ) && place is not ParameterExpression;

    // The interpreter of .NET changes a copy of a struct that isn't a variable itself. A shared struct
    // is therefore changed in a variable, and then put back.

    protected override Expression VisitBinary( BinaryExpression node )
    {
        if ( FindStruct( node.Left ) is not { } root || !IsAssignment( node.NodeType ) )
            return base.VisitBinary( node );

        var value = Expression.Variable( node.Right.Type );

        return Hold( root, [value], [Expression.Assign( value, Visit( node.Right ) )], held => node.Update( ReplaceRoot( node.Left, root, held ), node.Conversion, value ) );
    }

    protected override Expression VisitUnary( UnaryExpression node )
    {
        return IsAssignment( node.NodeType ) && FindStruct( node.Operand ) is { } root
            ? Hold( root, [], [], held => node.Update( ReplaceRoot( node.Operand, root, held ) ) )
            : base.VisitUnary( node );
    }

    protected override Expression VisitMethodCall( MethodCallExpression node )
    {
        var parameters = node.Method.GetParameters();

        var root = node.Object != null && !IsReadOnly( node.Object.Type ) ? FindStruct( node.Object, isValue: true ) : null;

        for ( var i = 0; i < parameters.Length && root == null; i++ )
        {
            if ( parameters[i].ParameterType.IsByRef )
                root = FindStruct( node.Arguments[i] );
        }

        if ( root == null )
            return base.VisitMethodCall( node );

        var variables = new List<ParameterExpression>();
        var steps = new List<Expression>();
        var arguments = new Expression[parameters.Length];

        for ( var i = 0; i < parameters.Length; i++ )
        {
            arguments[i] = node.Arguments[i];

            if ( parameters[i].ParameterType.IsByRef )
                continue;

            var argument = Expression.Variable( arguments[i].Type );
            variables.Add( argument );
            steps.Add( Expression.Assign( argument, Visit( arguments[i] ) ) );
            arguments[i] = argument;
        }

        return Hold( root, variables, steps, held => node.Update( ReplaceRoot( node.Object, root, held ), arguments.Select( argument => ReplaceRoot( argument, root, held ) ) ) );
    }

    protected override Expression VisitInvocation( InvocationExpression node )
    {
        var parameters = node.Expression.Type.GetMethod( "Invoke" )?.GetParameters() ?? [];

        for ( var i = 0; i < parameters.Length; i++ )
        {
            // A function is a delegate, so its call is one with a target

            if ( parameters[i].ParameterType.IsByRef && FindStruct( node.Arguments[i] ) != null )
                return VisitMethodCall( Expression.Call( node.Expression, "Invoke", null, [.. node.Arguments] ) );
        }

        return base.VisitInvocation( node );
    }

    private Expression Hold( ParameterExpression root, IEnumerable<ParameterExpression> variables, IEnumerable<Expression> steps, Func<ParameterExpression, Expression> change )
    {
        var held = Expression.Variable( root.Type, root.Name );
        var changed = change( held );
        var put = Expression.Assign( places[root], held );

        if ( changed.Type == typeof( void ) )
            return Expression.Block( typeof( void ), [.. variables, held], [.. steps, Expression.Assign( held, places[root] ), changed, put] );

        var result = Expression.Variable( changed.Type );

        return Expression.Block( [.. variables, held, result], [.. steps, Expression.Assign( held, places[root] ), Expression.Assign( result, changed ), put, result] );
    }

    // x for x.A.B, when all of them are structs. x alone has a place that the interpreter can write to.

    private ParameterExpression FindStruct( Expression target, bool isValue = false )
    {
        for ( var isPart = isValue; ; isPart = true )
        {
            switch ( target )
            {
                case MemberExpression { Expression: { Type.IsValueType: true } owner }:
                    target = owner;
                    break;

                case IndexExpression { Object: { Type.IsValueType: true } owner }:
                    target = owner;
                    break;

                case ParameterExpression { Type: { IsValueType: true, IsPrimitive: false, IsEnum: false } } variable when isPart && IsShared( variable ):
                    return variable;

                default:
                    return null;
            }
        }
    }

    private Expression ReplaceRoot( Expression target, ParameterExpression root, ParameterExpression held ) =>
        target == null ? null : new VariableReplacer( new( places ) { [root] = held } ).Visit( target );

    private static bool IsReadOnly( Type type ) =>
        type.IsPrimitive || type.IsEnum || type.GetCustomAttributesData().Any( data => data.AttributeType.FullName == "System.Runtime.CompilerServices.IsReadOnlyAttribute" );

    private static bool IsAssignment( ExpressionType type ) =>
        type is ExpressionType.Assign or (>= ExpressionType.AddAssign and <= ExpressionType.PostDecrementAssign);
}
