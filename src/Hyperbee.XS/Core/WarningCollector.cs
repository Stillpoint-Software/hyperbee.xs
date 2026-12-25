using System.Linq.Expressions;

namespace Hyperbee.XS.Core;

// The warnings of one parse. The body of x => x + 1 is parsed for each type that x may get, so its
// warnings count only when that lambda is in the result.

internal sealed class WarningCollector
{
    private List<(int Offset, string Message)> _current = [];
    private List<int> _statements = []; // where each one starts, except those inside another one
    private readonly List<(int Offset, string Message)> _all;
    private readonly Dictionary<ParameterExpression, List<(int Offset, string Message)>> _lambdas = [];

    public WarningCollector() => _all = _current;

    /// <summary>
    /// The labels that the script has.
    /// </summary>
    public HashSet<LabelTarget> Labels { get; } = [];

    /// <summary>
    /// Expressions of extensions that always end their block.
    /// </summary>
    public HashSet<Expression> Exits { get; } = [];

    public void Add( int offset, string message ) => _current.Add( (offset, message) );

    /// <summary>
    /// Says that a statement was read, which takes the place of the ones inside it.
    /// </summary>
    public void AddStatement( int offset )
    {
        RemoveStatements( offset );
        _statements.Add( offset );
    }

    /// <summary>
    /// Where the last statements start.
    /// </summary>
    public int[] GetStatements( int count, int end )
    {
        RemoveStatements( end );
        return [.. _statements.Skip( _statements.Count - count )];
    }

    private void RemoveStatements( int start )
    {
        while ( _statements.Count > 0 && _statements[^1] >= start )
            _statements.RemoveAt( _statements.Count - 1 );
    }

    public LambdaExpression CollectApart( Func<LambdaExpression> parse )
    {
        var (outer, outerStatements) = (_current, _statements);
        (_current, _statements) = ([], []);

        try
        {
            var lambda = parse();
            _lambdas[lambda.Parameters[0]] = _current;
            return lambda;
        }
        finally
        {
            (_current, _statements) = (outer, outerStatements);
        }
    }

    public IEnumerable<XsWarning> Finish( string script, Expression result )
    {
        if ( _lambdas.Values.Any( list => list.Count > 0 ) )
            new LambdaFinder( this ).Visit( result );

        foreach ( var (offset, message) in _all.Distinct().OrderBy( warning => warning.Offset ) )
        {
            var (line, column) = SourceText.GetPosition( script, offset );
            yield return new XsWarning( message, line, column, BufferHelper.GetLine( script, offset ).ToString() );
        }
    }

    private sealed class LambdaFinder( WarningCollector warnings ) : ExpressionVisitor
    {
        protected override Expression VisitLambda<T>( Expression<T> node )
        {
            if ( node.Parameters.Count > 0 && warnings._lambdas.Remove( node.Parameters[0], out var found ) )
                warnings._all.AddRange( found );

            return base.VisitLambda( node );
        }
    }
}
