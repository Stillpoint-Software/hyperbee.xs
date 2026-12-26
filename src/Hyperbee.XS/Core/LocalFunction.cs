using System.Linq.Expressions;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

/// <summary>
/// A function of a script: a variable that holds a lambda, and can't be changed.
/// </summary>
internal sealed record LocalFunction( string Name, ParameterExpression Variable, (string Name, Type Type, TupleShape Shape)[] Parameters, Type ReturnType, TupleShape ReturnShape, int Offset );

// The declaration of a function. A block runs its declarations first, so that the statements above
// them can call the functions.

internal sealed class FunctionDeclaration( LocalFunction function, LambdaExpression lambda ) : Expression
{
    public override ExpressionType NodeType => ExpressionType.Extension;
    public override Type Type => typeof( void );
    public override bool CanReduce => true;
    public override Expression Reduce() => Block( typeof( void ), Assign( function.Variable, lambda ) );

    protected override Expression VisitChildren( ExpressionVisitor visitor ) => this;

    /// <summary>
    /// Takes the declarations out of the statements of a block.
    /// </summary>
    public static IReadOnlyList<Expression> TakeFrom( IReadOnlyList<Expression> statements, out IReadOnlyList<FunctionDeclaration> functions )
    {
        functions = statements.OfType<FunctionDeclaration>().ToArray();
        return functions.Count == 0 ? statements : [.. statements.Where( statement => statement is not FunctionDeclaration )];
    }

    /// <summary>
    /// Puts the declarations at the start, or after the last "using var" whose variable they use.
    /// </summary>
    public static IReadOnlyList<Expression> Place( IReadOnlyList<Expression> statements, IReadOnlyList<FunctionDeclaration> functions )
    {
        if ( functions.Count == 0 )
            return statements;

        var first = statements.TakeWhile( statement => statement is DirectiveExpression ).Count();
        var uses = functions.Select( function => VariableFinder.Find( function.Value ) ).ToArray();
        var places = uses.Select( FindPlace ).ToArray();

        // A function that calls another one needs what that one uses

        for ( var isDone = false; !isDone; )
        {
            isDone = true;

            for ( var i = 0; i < places.Length; i++ )
            {
                for ( var j = 0; j < places.Length; j++ )
                {
                    if ( places[j] <= places[i] || !uses[i].Contains( functions[j].Function.Variable ) )
                        continue;

                    places[i] = places[j];
                    isDone = false;
                }
            }
        }

        for ( var i = 0; i < places.Length; i++ )
        {
            if ( statements.Take( places[i] ).Any( statement => VariableFinder.Find( statement ).Contains( functions[i].Function.Variable ) ) )
                throw new SyntaxException( $"The function '{functions[i].Function.Variable.Name}' is used above a 'using' whose variable it needs." );
        }

        var result = new List<Expression>();

        for ( var at = 0; at <= statements.Count; at++ )
        {
            result.AddRange( functions.Where( ( _, i ) => places[i] == at ).Select( function => Assign( function.Function.Variable, function.Value ) ) );

            if ( at < statements.Count )
                result.Add( statements[at] );
        }

        // A function is not the value of its block

        if ( statements.Count == 0 || places.Contains( statements.Count ) )
            result.Add( Empty() );

        return result;

        int FindPlace( HashSet<ParameterExpression> used )
        {
            for ( var i = statements.Count - 1; i >= first; i-- )
            {
                if ( statements[i] is RestOfBlockExpression statement && statement.Variables.Any( used.Contains ) )
                    return i + 1;
            }

            return first;
        }
    }

    private LocalFunction Function => function;
    private LambdaExpression Value => lambda;

    private sealed class VariableFinder : ExpressionVisitor
    {
        private readonly HashSet<ParameterExpression> _found = [];

        public static HashSet<ParameterExpression> Find( Expression expression )
        {
            var finder = new VariableFinder();
            finder.Visit( expression );
            return finder._found;
        }

        protected override Expression VisitParameter( ParameterExpression node )
        {
            _found.Add( node );
            return node;
        }

        protected override Expression VisitExtension( Expression node )
        {
            if ( node is not (RestOfBlockExpression or FunctionDeclaration) )
                return base.VisitExtension( node );

            Visit( node.Reduce() );
            return node;
        }
    }
}
