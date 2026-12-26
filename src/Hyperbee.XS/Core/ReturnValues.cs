using System.Linq.Expressions;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

// The values that a lambda, a script or an async block can end with: those of its returns, and the last
// one. They get one type at the end, because the first return is read before the others are known.
//
// The type is the one that C# infers: one of the types of the values, that all the others convert to. A
// lambda that goes to a delegate converts each value to what that returns instead.

internal sealed class ReturnValues
{
    private const string ReturnLabelName = "ReturnLabel";

    private readonly record struct Item( Expression Value, int Offset ); // -1: the last value, which has no return

    private readonly ParseContext _context;
    private readonly HashSet<LabelTarget> _labels;
    private readonly List<Item> _items;

    private ReturnValues( ParseContext context, IEnumerable<KeyValuePair<int, (LabelTarget Label, Expression Value)>> returns, Expression last )
    {
        var ordered = returns.OrderBy( item => item.Key ).ToArray();

        _context = context;
        _labels = [.. ordered.Select( item => item.Value.Label )];
        _items = [.. ordered.Select( item => new Item( item.Value.Value, item.Key ) )];

        if ( last != null )
            _items.Add( new Item( ValueOf( last ), -1 ) );
    }

    /// <summary>
    /// The values of the lambda, script or block that ends here, or null when no return gives one.
    /// </summary>
    public static ReturnValues Find( ParseContext context, Expression last )
    {
        var method = context.Scope().Frame.Method;

        if ( method.ReturnLabel is not { } label || label.Type == typeof( void ) )
            return null;

        var hasLast = !context.AlwaysLeaves( last );

        return hasLast && last.Type == typeof( void ) ? null : new ReturnValues( context, method.Returns, hasLast ? last : null );
    }

    /// <summary>
    /// The same for a block, which can also have no return and give only its last value.
    /// </summary>
    public static ReturnValues FindOfBlock( ParseContext context, Expression last )
    {
        if ( context.Scope().Frame.Method.ReturnLabel != null )
            return Find( context, last );

        return last.Type == typeof( void ) || context.AlwaysLeaves( last ) ? null : new ReturnValues( context, [], last );
    }

    /// <summary>
    /// Whether the values have different types, or one that has none until it is known where it goes.
    /// </summary>
    public bool AreMixed => _items.Exists( item => item.Value.Type != _items[0].Value.Type || TargetTypedExpression.Find( item.Value ) != null );

    public IReadOnlyList<Expression> Values => [.. _items.Select( item => item.Value )];

    /// <summary>
    /// The type that C# infers from the values, or null when there is none.
    /// </summary>
    public Type FindType() =>
        FindBestType( _items ) is { } type && _items.TrueForAll( item => ImplicitConversion.TryConvertExactly( item.Value, type, out _ ) ) ? type : null;

    /// <summary>
    /// What is wrong with values that have no common type, at the first one that does not fit.
    /// </summary>
    public Exception FindMistake()
    {
        if ( FindBestType( _items ) is { } type )
        {
            var misfit = _items.Find( item => !ImplicitConversion.TryConvertExactly( item.Value, type, out _ ) );

            return At( misfit, misfit.Value is TargetTypedExpression target
                ? target.CannotBe( type )
                : TargetTypedExpression.Find( misfit.Value )?.NoTarget() ?? Mismatch( type, misfit.Value ) );
        }

        type = null;

        for ( var i = 0; i < _items.Count; i++ )
        {
            var next = FindBestType( _items.GetRange( 0, i + 1 ) );

            if ( type != null && next == null )
                return At( _items[i], Mismatch( type, _items[i].Value ) );

            type = next;
        }

        var untyped = _items.Find( item => TargetTypedExpression.Find( item.Value ) != null );
        return At( untyped, TargetTypedExpression.Find( untyped.Value ).NoTarget() );

        Exception At( Item item, Exception mistake ) => item.Offset < 0 ? mistake : ScriptError.At( _context, item.Offset, mistake );

        static Exception Mismatch( Type expected, Expression value ) =>
            new SyntaxException( $"Mismatched return types: Expected {expected}, found {(ImplicitConversion.IsNull( value ) ? "null" : value.Type)}." );
    }

    /// <summary>
    /// The code with every value converted to a type, and the label that the returns go to after it.
    /// Returns null when a value can't have the type.
    /// </summary>
    public IReadOnlyList<Expression> Convert( IReadOnlyList<Expression> code, Type type )
    {
        var hasLast = _items[^1].Offset < 0;
        var label = Label( type, ReturnLabelName );
        var converter = new Converter( _labels, label );
        var result = code.Select( converter.Visit ).ToArray();

        foreach ( var item in _items )
            TupleNames.AddReturn( label, item.Value );

        if ( !hasLast )
            return converter.HasFailed ? null : [.. result, Label( label, Default( type ) )];

        if ( ConvertLast( result[^1], type ) is not { } last || converter.HasFailed )
            return null;

        result[^1] = last;

        return XsParser.HasFinalValue( last )
            ? [.. result.SkipLast( 1 ), Label( label, last )]
            : [.. result, Label( label, Default( type ) )];
    }

    // Only the types have a say, as in C#: beside a byte, the constant 1 is an int

    private static Type FindBestType( List<Item> items )
    {
        var typed = items.FindAll( item => !ImplicitConversion.IsNull( item.Value ) && TargetTypedExpression.Find( item.Value ) == null );

        // [1, 2] becomes the array or the list that another return has

        if ( typed.Exists( item => !ListValue.IsList( item.Value ) ) )
            typed.RemoveAll( item => ListValue.IsList( item.Value ) );

        var types = typed.Select( item => item.Value.Type ).Distinct().ToArray();

        return Array.Find( types, type => Array.TrueForAll( types, from => from == type || ImplicitConversion.TryConvert( Parameter( from ), type, out _ ) ) );
    }

    private static Expression ValueOf( Expression last ) => last is BlockExpression block ? ValueOf( block.Expressions[^1] ) : last;

    private static Expression ConvertLast( Expression value, Type type )
    {
        if ( value is BlockExpression block )
        {
            return ConvertLast( block.Expressions[^1], type ) is { } last
                ? Block( type, block.Variables, [.. block.Expressions.SkipLast( 1 ), last] )
                : null;
        }

        return ImplicitConversion.TryConvertExactly( value, type, out var converted ) ? converted : null;
    }

    // Around a return, nothing changes. It keeps the type that it has as an expression, because an "if" or a
    // block around it can have that type too. What has no return in it stays the same object.

    private sealed class Converter( HashSet<LabelTarget> labels, LabelTarget label ) : ExpressionVisitor
    {
        private int _count;

        public bool HasFailed { get; private set; }

        public override Expression Visit( Expression node )
        {
            var before = _count;
            var result = base.Visit( node );

            return _count == before ? node : result;
        }

        protected override Expression VisitGoto( GotoExpression node )
        {
            if ( !labels.Contains( node.Target ) )
                return base.VisitGoto( node );

            _count++;

            if ( ImplicitConversion.TryConvertExactly( Visit( node.Value ), label.Type, out var value ) )
                return Return( label, value, node.Type );

            HasFailed = true;
            return node;
        }

        protected override Expression VisitLambda<T>( Expression<T> node ) => node;
    }
}

/// <summary>
/// A lambda or an async block whose returns have no common type: x => { if ( x > 1 ) return 1; return "a"; }.
/// </summary>
internal sealed class UntypedReturnsExpression( Exception mistake, IReadOnlyList<Expression> values, Func<Type, Expression> bind, bool isBlock = false ) : TargetTypedExpression
{
    public IReadOnlyList<Expression> Values => values;

    /// <summary>
    /// Whether the values are those of a block, which gives them in a type of its own, such as a Task.
    /// </summary>
    public bool IsBlock => isBlock;

    public override Exception NoTarget() => mistake;
    public override Expression Bind( Type type ) => bind( type );
}
