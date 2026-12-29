using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;

namespace Hyperbee.Xs.Extensions;

/// <summary>
/// A <c>foreach</c> over a span, which has no enumerator that an expression tree can use.
/// </summary>
public class SpanForEachExpression : Expression
{
    public Expression Span { get; }
    public ParameterExpression Element { get; }
    public Expression Body { get; }

    public LabelTarget BreakLabel { get; }
    public LabelTarget ContinueLabel { get; }

    private SpanForEachExpression( Expression span, ParameterExpression element, Expression body, LabelTarget breakLabel, LabelTarget continueLabel )
    {
        Span = span;
        Element = element;
        Body = body;
        BreakLabel = breakLabel;
        ContinueLabel = continueLabel;
    }

    public static SpanForEachExpression ForEach( Expression span, ParameterExpression element, Expression body, LabelTarget breakLabel, LabelTarget continueLabel )
    {
        if ( SpanItems.TypeOf( span.Type ) is not { } itemType )
            throw new ArgumentException( $"'{span.Type.Name}' is not a span.", nameof( span ) );

        return element.Type == itemType
            ? new( span, element, body, breakLabel, continueLabel )
            : throw new ArgumentException( $"An item of the span is a '{itemType.Name}', not a '{element.Type.Name}'.", nameof( element ) );
    }

    public override Type Type => typeof( void );
    public override ExpressionType NodeType => ExpressionType.Extension;
    public override bool CanReduce => true;

    // The span is worked out once, and its length can't change

    public override Expression Reduce()
    {
        var span = Variable( Span.Type, XsParsers.SpanOfForEach );
        var index = Variable( typeof( int ), "index" );

        return Block(
            [span, index],
            Assign( span, Span ),
            Assign( index, Constant( 0 ) ),
            Loop(
                IfThenElse(
                    LessThan( index, Property( span, "Length" ) ),
                    Block(
                        [Element], // a lambda keeps the item of its own turn
                        Assign( Element, SpanItems.Item( span, index ) ),
                        Body,
                        Label( ContinueLabel ),
                        PreIncrementAssign( index )
                    ),
                    Break( BreakLabel )
                ),
                BreakLabel
            )
        );
    }

    protected override Expression VisitChildren( ExpressionVisitor visitor )
    {
        var span = visitor.Visit( Span );
        var body = visitor.Visit( Body );

        return span == Span && body == Body ? this : new SpanForEachExpression( span, Element, body, BreakLabel, ContinueLabel );
    }
}
