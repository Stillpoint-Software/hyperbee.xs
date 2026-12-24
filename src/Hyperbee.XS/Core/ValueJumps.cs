using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace Hyperbee.XS.Core;

// Finds a goto to a label inside a value, as in "goto a; x = { a: 5; };". .NET can jump into a
// statement, but not into the middle of an expression. The rules are the ones of its compiler: these
// expressions are statements, and the parts of any other are values.
//
// An async or enumerable block takes a value that waits out of its expression, so a jump can enter it.

internal sealed class ValueJumps : ExpressionVisitor
{
    private static readonly ConditionalWeakTable<Expression, object> Kinds = new();

    private readonly Dictionary<LabelTarget, Value> _labels = [];
    private readonly Dictionary<Expression, Value> _gotos = [];
    private readonly Waits _waits;

    private Value _value; // the value that is being visited
    private bool _isPart; // whether that is one right around the expression, with no statement between
    private Parts _parts; // of the expression around this one, when they are values

    private ValueJumps( bool isAsync, bool isEnumerable ) => _waits = new Waits( isAsync, isEnumerable );

    public static void SetKind( Expression expression, WaitKind kind ) => Kinds.GetValue( expression, _ => kind );

    /// <summary>
    /// The first of the jumps that enters a value, or null.
    /// </summary>
    public static Jump Find( IEnumerable<Expression> code, IReadOnlyList<Jump> jumps, bool isAsync, bool isEnumerable )
    {
        var visitor = new ValueJumps( isAsync, isEnumerable );

        foreach ( var expression in code )
            visitor.Visit( expression );

        return jumps.FirstOrDefault( jump =>
            jump.Goto is GotoExpression to &&
            visitor._gotos.TryGetValue( to, out var from ) &&
            visitor._labels.TryGetValue( to.Target, out var target ) &&
            target != null && !target.IsAround( from ) );
    }

    public override Expression Visit( Expression node )
    {
        if ( node is null or ParameterExpression or ConstantExpression or LambdaExpression )
            return node;

        var kind = KindOf( node );

        if ( kind is WaitKind.AsyncBlock or WaitKind.EnumerableBlock )
            return node;

        var (value, isPart, parts) = (_value, _isPart, _parts);

        if ( parts != null && !isPart && !_waits.IsIn( node ) )
            (_value, _isPart) = (parts.Value ??= new Value( value ), true);

        _parts = null;

        if ( node.NodeType == ExpressionType.Extension && kind == null )
        {
            if ( node.CanReduce )
                Visit( node.Reduce() );
        }
        else if ( IsStatement( node ) )
        {
            _isPart = false;

            if ( node is LabelExpression label )
                _labels[label.Target] = _value;
            else if ( node is GotoExpression )
                _gotos[node] = _value;

            base.Visit( node );
        }
        else
        {
            _parts = new Parts();
            base.Visit( node );
        }

        (_value, _isPart, _parts) = (value, isPart, parts);
        return node;
    }

    private static bool IsStatement( Expression node ) =>
        node is BlockExpression or ConditionalExpression or LoopExpression or SwitchExpression or LabelExpression or GotoExpression or TryExpression ||
        node.NodeType == ExpressionType.Convert && node.Type == typeof( void );

    private static WaitKind? KindOf( Expression node ) => Kinds.TryGetValue( node, out var kind ) ? (WaitKind) kind : null;

    private sealed class Parts
    {
        public Value Value;
    }

    private sealed class Value( Value outer )
    {
        public bool IsAround( Value inner )
        {
            for ( ; inner != null; inner = inner.Outer )
            {
                if ( ReferenceEquals( inner, this ) )
                    return true;
            }

            return false;
        }

        private Value Outer { get; } = outer;
    }

    // Whether an expression has a wait in it

    private sealed class Waits( bool isAsync, bool isEnumerable ) : ExpressionVisitor
    {
        private readonly Dictionary<Expression, bool> _known = [];
        private int _count;

        public bool IsIn( Expression node )
        {
            if ( !isAsync && !isEnumerable )
                return false;

            if ( !_known.ContainsKey( node ) )
                Visit( node );

            return _known[node];
        }

        public override Expression Visit( Expression node )
        {
            if ( node == null )
                return null;

            var before = _count;

            switch ( KindOf( node ) )
            {
                case WaitKind.AsyncBlock:
                case WaitKind.Await:
                case WaitKind.Yield when isEnumerable:
                    _count++;
                    break;
            }

            if ( node is not LambdaExpression && KindOf( node ) != WaitKind.AsyncBlock )
            {
                if ( node.NodeType != ExpressionType.Extension || node.CanReduce )
                    base.Visit( node );
            }

            _known[node] = _count > before;
            return node;
        }
    }
}
