using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

// Places from the end, as in a[^1], and parts, as in a[1..3]

public partial class XsParser
{
    private static readonly ConstructorInfo NewIndex = typeof( Index ).GetConstructor( [typeof( int ), typeof( bool )] )!;
    private static readonly ConstructorInfo NewRange = typeof( Range ).GetConstructor( [typeof( Index ), typeof( Index )] )!;
    private static readonly MethodInfo IndexOfNumber = typeof( Index ).GetMethod( "op_Implicit", [typeof( int )] )!;

    // ^1

    private static Expression FromEnd( Expression value ) =>
        ImplicitConversion.TryConvert( value, typeof( int ), out var number )
            ? New( NewIndex, number, Constant( true ) )
            : throw new SyntaxException( $"'^' needs a whole number, but found a '{value.Type}'." );

    // 1..3, 1.., ..3 and ..

    private sealed class RangeParser( Parser<Expression> operand ) : Parser<Expression>, ISeekable
    {
        public bool CanSeek => SeekHints.Of( operand ).CanSeek;
        public char[] ExpectedChars => [.. SeekHints.Of( operand ).ExpectedChars, '.'];
        public bool SkipWhitespace => SeekHints.Of( operand ).SkipWhitespace;

        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;
            var hasStart = !context.StartsWith( ".." );

            if ( hasStart && !operand.Parse( context, ref result ) )
            {
                context.ExitParser( this );
                return false;
            }

            if ( !hasStart || !context.IsAfterBody() && context.StartsWith( ".." ) )
            {
                var first = hasStart ? ToIndex( result.Value ) : Constant( 0 );

                TryReadDots( context );
                context.SetOperand( ".." );

                var end = new ParseResult<Expression>();
                var hasEnd = operand.Parse( context, ref end );

                result.Set( start.Offset, cursor.Offset, New( NewRange, AsIndex( first ), AsIndex( hasEnd ? ToIndex( end.Value ) : FromEnd( Constant( 0 ) ) ) ) );
            }

            context.ExitParser( this );
            return true;
        }

        private static Expression AsIndex( Expression value ) => value.Type == typeof( Index ) ? value : Convert( value, typeof( Index ), IndexOfNumber );

        private static Expression ToIndex( Expression value ) =>
            value.Type == typeof( Index ) || ImplicitConversion.TryConvert( value, typeof( int ), out value ) ? value
                : throw new SyntaxException( $"'..' needs a whole number or a '^' on each side, but found a '{value.Type}'." );
    }

    // An element whose place is worked out first, as in Load()[^1]. It is a block, and this is what it holds.

    private sealed record ElementPlace( IReadOnlyList<ParameterExpression> Variables, IReadOnlyList<Expression> Body, Expression Element )
    {
        private static readonly ConditionalWeakTable<Expression, ElementPlace> Places = new();

        public static ElementPlace Find( Expression value ) => Places.TryGetValue( value, out var place ) ? place : null;

        /// <summary>
        /// Does something with the element in the same block, so that the place is worked out once.
        /// </summary>
        public Expression With( Func<Expression, Expression> use ) => Block( Variables, [.. Body, use( Element )] );

        public static Expression Create( List<ParameterExpression> variables, List<Expression> body, Expression element, bool canAssign )
        {
            if ( variables.Count == 0 )
                return element;

            var block = TupleNames.Set( Block( variables, [.. body, element] ), TupleNames.Of( element ) );

            if ( canAssign )
                Places.Add( block, new ElementPlace( variables, body, element ) );

            return block;
        }
    }

    // a[^1] is a[a.Length - 1], and a[1..3] is a.Slice( 1, 2 ), unless the type has an indexer for them. Null for any other index.

    private static Expression GetFromEnd( ParseContext context, Expression list, IReadOnlyList<Expression> indexes )
    {
        if ( indexes is not [{ } index] || index.Type != typeof( Index ) && index.Type != typeof( Range ) || HasIndexer() )
            return null;

        if ( index.Type == typeof( Range ) && list.Type.IsSZArray )
            return TupleNames.Set( Call( typeof( RuntimeHelpers ), nameof( RuntimeHelpers.GetSubArray ), [list.Type.GetElementType()!], list, index ), TupleNames.Of( list ) );

        var (_, resolver) = context;
        var variables = new List<ParameterExpression>();
        var body = new List<Expression>();
        var held = Hold( list );

        if ( index.Type == typeof( Index ) )
        {
            var place = PlaceOf( HoldIndex( index ), GetLength );
            return ElementPlace.Create( variables, body, resolver.RewriteIndexerExpression( held, [place] ), canAssign: true );
        }

        Expression first, last;

        if ( index is NewExpression { Arguments: [var one, var other] } )
        {
            (first, last) = (HoldIndex( one ), HoldIndex( other ));
        }
        else
        {
            var range = Hold( index );
            (first, last) = (Property( range, nameof( Range.Start ) ), Property( range, nameof( Range.End ) ));
        }

        Expression length = null;

        var start = Hold( PlaceOf( first, HoldLength ) );
        var end = PlaceOf( last, HoldLength );

        var count = start is ConstantExpression { Value: 0 } ? end
            : start is ConstantExpression { Value: int from } && end is ConstantExpression { Value: int to } ? Constant( to - from )
            : Subtract( end, start );

        return Slice( held, start, count ) is { } slice
            ? ElementPlace.Create( variables, body, slice, canAssign: false )
            : throw new InvalidOperationException( $"A '{list.Type}' can't give a part of its items." );

        bool HasIndexer() => list.Type.GetProperties().Any( property =>
            property.GetIndexParameters() is [var parameter] && ImplicitConversion.TryConvert( index, parameter.ParameterType, out _ ) );

        // A place that is read more than once is worked out once. A struct stays where it is.

        Expression Hold( Expression value )
        {
            if ( value is ParameterExpression or ConstantExpression || value.Type.IsValueType && value is MemberExpression { Member: FieldInfo } )
                return value;

            var variable = TupleNames.Variable( value );
            variables.Add( variable );
            body.Add( Assign( variable, value ) );
            return variable;
        }

        Expression HoldIndex( Expression value ) => value switch
        {
            NewExpression { Arguments: [var number, ConstantExpression { Value: true }] } => New( NewIndex, Hold( number ), Constant( true ) ),
            UnaryExpression { Method: { } method } from when method == IndexOfNumber => from.Update( Hold( from.Operand ) ),
            _ => Hold( value )
        };

        static Expression PlaceOf( Expression value, Func<Expression> length ) => value switch
        {
            NewExpression { Arguments: [ConstantExpression { Value: 0 }, _] } => length(),
            NewExpression { Arguments: [var number, _] } => Subtract( length(), number ),
            UnaryExpression { Method: { } method } from when method == IndexOfNumber => from.Operand,
            _ => Call( value, nameof( Index.GetOffset ), null, length() )
        };

        Expression HoldLength() => length ??= Hold( GetLength() );

        Expression GetLength() => FindLength( context, held, out _ )
            ?? throw new InvalidOperationException( $"A '{list.Type}' has no 'Length' or 'Count' to count from." );
    }
}
