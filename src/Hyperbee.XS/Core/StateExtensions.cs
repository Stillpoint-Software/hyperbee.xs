using System.Collections;
using System.Linq.Expressions;
using Hyperbee.Collections;

namespace Hyperbee.XS.Core;

public static class StateExtensions
{
    public static Expression ParseWithState( this XsParser parser, string script, ParseScope scope, Dictionary<string, object> state ) =>
        parser.ParseWithState( script, scope, state, null );

    public static Expression ParseWithState( this XsParser parser, string script, ParseScope scope, Dictionary<string, object> state, XsCompileOptions options )
    {
        // push new local scope
        var depth = scope.Depth;
        scope.Variables.Push();

        try
        {
            var parsed = CompiledScript.Unwrap( parser.Parse( script, scope, options ) );

            return CompiledScript.Wrap( parsed.WithState( scope, state ).WithTupleNames( parsed ), [] );
        }
        catch
        {
            // A script that does not parse leaves nothing behind

            while ( scope.Depth > depth )
                scope.ExitScope();

            scope.Variables.Pop();
            throw;
        }
    }

    public static object InvokeWithState( this Expression expression, ParseScope scope )
    {
        try
        {
            if ( expression.Type.IsByRefLike )
                throw new NotSupportedException( "The result of the script is a span, which can't be shown. Copy its items first, as in 'ToArray()'." );

            var delegateType = expression.Type == typeof( void )
                ? typeof( Action )
                : typeof( Func<> ).MakeGenericType( expression.Type );

            return Expression
                .Lambda( delegateType, expression )
                .Compile()
                .DynamicInvoke();
        }
        finally
        {
            scope.PopWithState();
        }
    }

    /// <summary>
    /// The text that shows a result to a person. A collection shows its items, as in [1, 2, 3].
    /// </summary>
    public static string Describe( object result )
    {
        const int MaxItems = 100;
        const int MaxDepth = 4;

        return result is string text ? text : DescribeItem( result, 0 );

        static string DescribeItem( object value, int depth )
        {
            switch ( value )
            {
                case null:
                    return "null";

                case string text:
                    return $"\"{text}\"";

                case IEnumerable items when !HasText( value.GetType() ):
                    if ( depth == MaxDepth )
                        return "[...]";

                    var texts = new List<string>();

                    foreach ( var item in items )
                    {
                        // It can be endless
                        if ( texts.Count == MaxItems )
                        {
                            texts.Add( "..." );
                            break;
                        }

                        texts.Add( DescribeItem( item, depth + 1 ) );
                    }

                    return $"[{string.Join( ", ", texts )}]";

                default:
                    return value.ToString();
            }
        }

        // Whether the type says what it is itself
        static bool HasText( Type type )
        {
            var declaring = type.GetMethod( nameof( ToString ), Type.EmptyTypes )?.DeclaringType;
            return declaring != typeof( object ) && declaring != typeof( ValueType );
        }
    }

    /// <summary>
    /// Waits for the result of a script that ends in an <c>async</c> block, and returns what the
    /// block returned, or null when it returned nothing. Any other result is returned as it is.
    /// </summary>
    public static async Task<object> WaitForResultAsync( object result )
    {
        if ( result is not Task task )
            return result;

        await task.ConfigureAwait( false );

        // A task with no result can still be a Task<T>, over a type that is private to .NET

        for ( var type = task.GetType(); type != null; type = type.BaseType )
        {
            if ( type.IsGenericType && type.GetGenericTypeDefinition() == typeof( Task<> ) )
                return type.GetGenericArguments()[0].IsVisible ? type.GetProperty( "Result" )!.GetValue( task ) : null;
        }

        return null;
    }

    /// <summary>
    /// Writes what the variables are now to the state. A lambda or an async block of an earlier
    /// command can have changed them since that command ended.
    /// </summary>
    public static void RefreshState( this ParseScope scope, Dictionary<string, object> state ) =>
        SharedVariable.Refresh( state, scope.Variables.EnumerateItems( LinkedNode.All ).Select( item => item.Value ) );

    private static BlockExpression WithState(
        this Expression userExpression,
        ParseScope scope,
        Dictionary<string, object> state )
    {
        var localVariables = new Dictionary<ParameterExpression, Expression>();
        var finder = new SharedVariableFinder();
        finder.Visit( userExpression );

        var names = new HashSet<string>();
        var initExpressions = new List<Expression>();
        var updateExpressions = new List<Expression>();

        var stateConst = Expression.Constant( state );
        var indexerProperty = typeof( Dictionary<string, object> ).GetProperty( "Item" )!;

        // The nearest variable of a name comes first. One that it hides can still be read: var x = x + 1
        // Nothing can keep a span, so it stays a variable of its command

        foreach ( var (name, parameter) in scope.Variables.EnumerateItems( LinkedNode.All ) )
        {
            if ( scope.IsDeclared( parameter ) || localVariables.ContainsKey( parameter ) || parameter.Type.IsByRefLike )
                continue;

            if ( SharedVariable.Find( state, parameter, create: finder.Found.Contains( parameter ) ) is { } shared )
            {
                localVariables[parameter] = shared.Place;
                initExpressions.Add( Expression.Call( Expression.Constant( shared, typeof( SharedVariable ) ), nameof( SharedVariable.Load ), null, stateConst ) );

                if ( names.Add( name ) )
                    updateExpressions.Add( Expression.Call( Expression.Constant( shared, typeof( SharedVariable ) ), nameof( SharedVariable.Store ), null, stateConst ) );

                continue;
            }

            var local = Expression.Variable( parameter.Type, name );
            localVariables[parameter] = local;

            var keyExpr = Expression.Constant( name );

            // Assign the local variable to the value from the dictionary if it exists and is the correct type.
            initExpressions.Add(
                (state.TryGetValue( name, out var value ) && parameter.Type.IsInstanceOfType( value ))
                    ? Expression.Assign( local, Expression.Convert( Expression.Property( stateConst, indexerProperty, keyExpr ), parameter.Type ) )
                    : Expression.Assign( local, Expression.Default( parameter.Type ) )
            );

            if ( !names.Add( name ) )
                continue;

            var localAsObject = parameter.Type.IsValueType
                ? Expression.Convert( local, typeof( object ) )
                : (Expression) local;

            updateExpressions.Add(
                Expression.Assign( Expression.Property( stateConst, indexerProperty, keyExpr ), localAsObject )
            );
        }

        var locals = localVariables.Values.OfType<ParameterExpression>().ToArray();
        var replacer = new VariableReplacer( localVariables );

        // Capture the user expression result and wrap in a try-finally block.
        var tryBlock = replacer.Visit( userExpression );

        // The top level block leaves its variables to the one below, except for those without a name in the scope
        if ( tryBlock is BlockExpression block )
            tryBlock = Expression.Block( block.Type, block.Variables.Except( locals ), block.Expressions );

        var tryFinally = Expression.TryFinally( tryBlock, Expression.Block( updateExpressions ) );

        // Create the wrapping block.
        var blockExpressions = new List<Expression>();
        blockExpressions.AddRange( initExpressions );
        blockExpressions.Add( tryFinally );

        return Expression.Block(
            locals,
            blockExpressions
        );
    }

    private static void PopWithState( this ParseScope scope )
    {
        var newVariables = scope.Variables.Pop().Dictionary;
        foreach ( var variable in newVariables )
        {
            if ( !scope.IsDeclared( variable.Value ) && !variable.Value.Type.IsByRefLike )
                scope.Variables[variable.Key] = variable.Value;
        }
    }
}
