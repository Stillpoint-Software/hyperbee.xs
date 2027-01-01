using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

// Arguments with a name: f( 1, name: 2 )

public partial class XsParser
{
    /// <summary>
    /// Makes a call with its arguments in the order of the parameters. Methods with the same name can have
    /// them in different orders, so each order is tried, and one has to fit.
    /// </summary>
    private static Expression CallInOrder( NamedArguments args, string name, IReadOnlyList<string[]> candidates, Func<IReadOnlyList<Expression>, Expression> call, bool isDelegate = false )
    {
        var orders = candidates
            .Select( args.FindPlaces )
            .Where( places => places != null )
            .GroupBy( places => string.Join( ",", places ) )
            .Select( group => args.InOrder( group.First() ) )
            .ToArray();

        if ( orders.Length == 0 )
        {
            if ( candidates.Count == 0 )
                return call( args ); // says that there is no such method

            var unknown = Array.Find( args.Names, given => given != null && !candidates.Any( names => names.Contains( given ) ) );

            var known = string.Join( " or ", candidates.Take( 3 ).Select( names => $"( {string.Join( ", ", names )} )" ) );

            throw new SyntaxException( unknown != null
                ? $"{(name == null ? "This function" : $"'{name}'")} has no parameter '{unknown}'.{(isDelegate ? $" A delegate has names of its own: {known}." : "")}"
                : $"The names of the arguments don't fit the parameters{(name == null ? "" : $" of '{name}'")}: {known}." )
            { Place = args.FindWrongName( unknown ) };
        }

        Expression result = null;
        OrderedArguments best = null;
        Exception mistake = null;
        var isAmbiguous = false;

        foreach ( var order in orders )
        {
            Expression made;

            try
            {
                made = call( order );
            }
            catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
            {
                if ( exception is System.Reflection.AmbiguousMatchException || mistake == null )
                    mistake = exception;

                continue;
            }

            var compare = best == null ? 1 : CompareOrders( args, (result, best), (made, order) );

            if ( compare > 0 )
                (result, best) = (made, order);

            isAmbiguous = compare == 0 || isAmbiguous && compare < 0;
        }

        if ( isAmbiguous )
            throw new System.Reflection.AmbiguousMatchException( $"Ambiguous match for '{name}'." );

        if ( best == null )
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture( mistake! ).Throw();

        return KeepOrder( result, best!.Places );
    }

    // Positive when the second call is the better one: no argument fits it worse, and one fits it better.
    // If they are equal in that, the one with fewer defaults wins.

    private static int CompareOrders( NamedArguments args, (Expression Call, OrderedArguments Order) one, (Expression Call, OrderedArguments Order) other )
    {
        var (parameters1, parameters2) = (ParametersOf( one.Call ), ParametersOf( other.Call ));
        var (isBetter1, isBetter2) = (false, false);

        for ( var i = 0; i < args.Count; i++ )
        {
            var compare = TypeResolver.CompareTargets( args[i], TypeAt( parameters1, one.Order, i ), TypeAt( parameters2, other.Order, i ) );

            isBetter1 |= compare < 0;
            isBetter2 |= compare > 0;
        }

        return isBetter1 != isBetter2 ? isBetter1 ? -1 : 1 : isBetter1 ? 0 : one.Order.Missing.CompareTo( other.Order.Missing );

        static Type TypeAt( System.Reflection.ParameterInfo[] parameters, OrderedArguments order, int i ) => parameters[order.Places[i]].ParameterType;
    }

    // The parameters of what a call runs, without the one that an extension method extends

    private static System.Reflection.ParameterInfo[] ParametersOf( Expression call ) => call switch
    {
        MethodCallExpression method => ExtensionCalls.TryGetValue( method, out _ ) ? method.Method.GetParameters()[1..] : method.Method.GetParameters(),
        NewExpression create => create.Constructor!.GetParameters(),
        InvocationExpression invoke => invoke.Expression.Type.GetMethod( "Invoke" )!.GetParameters(),
        MemberInitExpression members => ParametersOf( members.NewExpression ),
        ListInitExpression list => ParametersOf( list.NewExpression ),
        BlockExpression { Expressions: [BinaryExpression { NodeType: ExpressionType.Assign } first, ..] } => ParametersOf( first.Right ),
        UnaryExpression convert => ParametersOf( convert.Operand ),
        _ => throw new InvalidOperationException( $"The names of the arguments can't be used with '{call.Type}'." )
    };

    // The arguments run in the order in which the script gives them, whatever the order of the parameters is

    private static Expression KeepOrder( Expression call, int[] places )
    {
        if ( places.Zip( places.Skip( 1 ), ( one, next ) => one < next ).All( isBefore => isBefore ) )
            return call;

        var variables = new List<ParameterExpression>();
        var body = new List<Expression>();
        var result = Visit( call );

        return variables.Count == 0 ? result : TupleNames.Set( Block( variables, [.. body, result] ), TupleNames.Of( result ) );

        Expression Visit( Expression node )
        {
            switch ( node )
            {
                case MethodCallExpression method:
                    var target = method.Object == null || method.Object.Type.IsValueType ? method.Object : Hold( method.Object );
                    var held = method.Arguments.ToArray();

                    // The first argument of an extension method is what stands before the "."

                    var isExtension = target == null && ExtensionCalls.TryGetValue( method, out _ );

                    if ( isExtension )
                        held[0] = Hold( held[0] );

                    return TupleNames.Set( method.Update( target!, HoldAll( held, method.Method.GetParameters(), isExtension ? 1 : 0 ) ), TupleNames.Of( method ) );

                case NewExpression create:
                    return TupleNames.Set( create.Update( HoldAll( [.. create.Arguments], create.Constructor!.GetParameters(), 0 ) ), TupleNames.Of( create ) );

                case InvocationExpression invoke:
                    var function = Hold( invoke.Expression );
                    return TupleNames.Set( invoke.Update( function, HoldAll( [.. invoke.Arguments], invoke.Expression.Type.GetMethod( "Invoke" )!.GetParameters(), 0 ) ), TupleNames.Of( invoke ) );

                case MemberInitExpression members:
                    return TupleNames.Set( members.Update( (NewExpression) Visit( members.NewExpression ), members.Bindings ), TupleNames.Of( members ) );

                case ListInitExpression list:
                    return TupleNames.Set( list.Update( (NewExpression) Visit( list.NewExpression ), list.Initializers ), TupleNames.Of( list ) );

                // new T( ... ) { [key] = value } assigns the new object first

                case BlockExpression { Expressions: [BinaryExpression { NodeType: ExpressionType.Assign } first, ..] } block:
                    return block.Update( block.Variables, [first.Update( first.Left, first.Conversion, Visit( first.Right ) ), .. block.Expressions.Skip( 1 )] );

                case UnaryExpression { NodeType: ExpressionType.Convert } convert:
                    return convert.Update( Visit( convert.Operand ) );

                default:
                    return node;
            }
        }

        Expression[] HoldAll( Expression[] values, System.Reflection.ParameterInfo[] parameters, int offset )
        {
            foreach ( var place in places )
            {
                if ( !parameters[place + offset].ParameterType.IsByRef )
                    values[place + offset] = Hold( values[place + offset] );
            }

            return values;
        }

        Expression Hold( Expression value )
        {
            if ( value is ConstantExpression or DefaultExpression or LambdaExpression or UnaryExpression { NodeType: ExpressionType.Quote } )
                return value;

            var variable = TupleNames.Variable( value );
            variables.Add( variable );
            body.Add( Assign( variable, value ) );
            return variable;
        }
    }

    // The calls of an extension method with what it extends in front, as in list.Take( count: 1 )

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Expression, object> ExtensionCalls = new();
}
