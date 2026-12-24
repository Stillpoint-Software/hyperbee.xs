using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.ImplicitConversion;

namespace Hyperbee.XS;

// Finds a case that can never run, because the ones before it take every value that it matches.
// It knows values, ranges, types and what matches anything. It also adds the cases up: it splits the
// values that the switch can have where the cases do, as in "less than 5, 5, more than 5", and keeps
// the parts that no case has taken yet.

public partial class XsParser
{
    private readonly record struct Reach( Pattern Pattern, bool HasGuard, int Offset );

    private static void ThrowIfNeverRuns( ParseContext context, Type input, Reach[] cases )
    {
        var constants = new Dictionary<Expression, object>();
        var parts = Split();
        var open = new List<Pattern>( parts );

        for ( var i = 0; i < cases.Length; i++ )
        {
            var (pattern, hasGuard, offset) = cases[i];

            if ( i > 0 && (IsTaken( pattern, i ) || parts.Exists( part => CanTake( pattern, part ) ) && !open.Exists( part => CanTake( pattern, part ) )) )
                throw new SyntaxException( "This case never runs, because the ones before it take the same values.", context.Scanner.Cursor, offset );

            if ( !hasGuard )
                open.RemoveAll( part => Takes( pattern, part ) );
        }

        return;

        // Whether a pattern matches every value of a part. When that is not known, it does not.

        bool Takes( Pattern pattern, Pattern part ) => pattern switch
        {
            OrPattern or => Takes( or.Left, part ) || Takes( or.Right, part ),
            AndPattern and => Takes( and.Left, part ) && Takes( and.Right, part ),
            NotPattern not => !CanTake( not.Inner, part ),
            _ => Covers( pattern, part )
        };

        // Whether a pattern matches a value of a part. When that is not known, it does.

        bool CanTake( Pattern pattern, Pattern part ) => pattern switch
        {
            OrPattern or => CanTake( or.Left, part ) || CanTake( or.Right, part ),
            AndPattern and => CanTake( and.Left, part ) && CanTake( and.Right, part ),
            NotPattern not => !Takes( not.Inner, part ),
            NullPattern => part is NullPattern,
            TypePattern => part is not NullPattern,
            ConstantPattern constant => Read( constant.Value ) == null || Covers( pattern, part ),
            RelationalPattern range => Read( range.Value ) == null || Covers( pattern, part ),
            _ => true
        };

        // Null, each value that a case names, and what lies between those

        List<Pattern> Split()
        {
            var type = Underlying( input );
            var split = new List<Pattern>();

            if ( !input.IsValueType || IsNullable( input ) )
                split.Add( new NullPattern() );

            if ( type == typeof( bool ) )
                return [.. split, Is( true ), Is( false )];

            var values = cases.SelectMany( part => Values( part.Pattern ) ).Select( Read ).Where( value => value != null ).Distinct();

            if ( !IsOrdered( type ) )
                return [.. split, .. values.Select( Is ), new TypePattern( null, null, null )];

            var isWhole = type != typeof( float ) && type != typeof( double ) && type != typeof( decimal );
            var limits = isWhole ? new[] { type.GetField( "MinValue" )!.GetValue( null ), type.GetField( "MaxValue" )!.GetValue( null ) } : [];
            var points = values.Where( value => value.GetType() == type && value is not (double.NaN or float.NaN) ).Union( limits ).OrderBy( value => value ).ToArray();

            if ( type == typeof( double ) )
                split.Add( Is( double.NaN ) );
            else if ( type == typeof( float ) )
                split.Add( Is( float.NaN ) );

            if ( points.Length == 0 )
                return [.. split, new TypePattern( null, null, null )];

            if ( !isWhole )
            {
                split.Add( new RelationalPattern( ExpressionType.LessThan, Constant( points[0] ) ) );
                split.Add( new RelationalPattern( ExpressionType.GreaterThan, Constant( points[^1] ) ) );
            }

            for ( var i = 0; i < points.Length; i++ )
            {
                split.Add( Is( points[i] ) );

                if ( i > 0 && !(isWhole && ToDecimal( points[i] ) - ToDecimal( points[i - 1] ) == 1) )
                {
                    split.Add( new AndPattern(
                        new RelationalPattern( ExpressionType.GreaterThan, Constant( points[i - 1] ) ),
                        new RelationalPattern( ExpressionType.LessThan, Constant( points[i] ) ) ) );
                }
            }

            return split;
        }

        static ConstantPattern Is( object value ) => new( Constant( value ) );

        static decimal ToDecimal( object value ) => value is char character ? character : System.Convert.ToDecimal( value );

        static bool IsOrdered( Type type ) => !type.IsEnum && Type.GetTypeCode( type ) is >= TypeCode.Char and <= TypeCode.Decimal;

        static IEnumerable<Expression> Values( Pattern pattern ) => pattern switch
        {
            OrPattern or => Values( or.Left ).Concat( Values( or.Right ) ),
            AndPattern and => Values( and.Left ).Concat( Values( and.Right ) ),
            NotPattern not => Values( not.Inner ),
            ConstantPattern constant => [constant.Value],
            RelationalPattern range => [range.Value],
            _ => []
        };

        // Each side of "1 or 2" can be taken by a different case

        bool IsTaken( Pattern pattern, int count ) => pattern switch
        {
            OrPattern or => IsTaken( or.Left, count ) && IsTaken( or.Right, count ),
            _ => Earlier( count ).Any( earlier => Covers( earlier, pattern ) || earlier is NotPattern not && Earlier( count ).Any( other => Covers( other, not.Inner ) ) )
        };

        IEnumerable<Pattern> Earlier( int count ) => cases.Take( count ).Where( earlier => !earlier.HasGuard ).Select( earlier => earlier.Pattern );

        bool Covers( Pattern earlier, Pattern later )
        {
            switch (earlier, later)
            {
                case (_, OrPattern or ):
                    return Covers( earlier, or.Left ) && Covers( earlier, or.Right );

                case (OrPattern or, _ ):
                    return Covers( or.Left, later ) || Covers( or.Right, later );

                case (AndPattern and, _ ):
                    return Covers( and.Left, later ) && Covers( and.Right, later );

                case (_, AndPattern and ):
                    return Covers( earlier, and.Left ) || Covers( earlier, and.Right );

                case (NotPattern first, NotPattern second ):
                    return Covers( second.Inner, first.Inner );

                case (RelationalPattern range, ConstantPattern constant ):
                    return Compare( constant.Value, range.Value ) is { } order && range.Operator switch
                    {
                        ExpressionType.GreaterThan => order > 0,
                        ExpressionType.GreaterThanOrEqual => order >= 0,
                        ExpressionType.LessThan => order < 0,
                        _ => order <= 0
                    };

                case (RelationalPattern first, RelationalPattern second ):
                    return Compare( second.Value, first.Value ) is { } distance && (first.Operator, second.Operator) switch
                    {
                        (ExpressionType.GreaterThan, ExpressionType.GreaterThanOrEqual ) => distance > 0,
                        (ExpressionType.LessThan, ExpressionType.LessThanOrEqual ) => distance < 0,
                        (ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual, ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual ) => distance >= 0,
                        (ExpressionType.LessThan or ExpressionType.LessThanOrEqual, ExpressionType.LessThan or ExpressionType.LessThanOrEqual ) => distance <= 0,
                        _ => false
                    };

                case (DiscardPattern or VarPattern, _ ):
                    return true;

                case (NullPattern, NullPattern ):
                    return true;

                case (ConstantPattern first, ConstantPattern second ):
                    return first.Value == second.Value || Read( first.Value ) is { } value && value.Equals( Read( second.Value ) );

                case (TypePattern { Members: null or { Count: 0 } } test, _ ):
                    var type = test.Type ?? Underlying( input ); // { } takes everything but null

                    return IsAll( type ) || later switch
                    {
                        TypePattern other => type.IsAssignableFrom( other.Type ?? Underlying( input ) ),
                        ConstantPattern constant => Read( constant.Value ) is { } known && type.IsInstanceOfType( known ),
                        RelationalPattern => type.IsAssignableFrom( Underlying( input ) ),
                        _ => false
                    };

                default:
                    return false;
            }
        }

        bool IsAll( Type type ) => input.IsValueType && !IsNullable( input ) && type.IsAssignableFrom( input );

        // The value of a constant as the switch sees it, or null when it is not known

        object Read( Expression constant )
        {
            if ( constants.TryGetValue( constant, out var known ) )
                return known;

            return constants[constant] = IsConstant( constant ) ? Evaluate( ConvertOrKeep( constant, Underlying( input ) ) ) : null;
        }

        // Null when the two have no order, which NaN never has

        int? Compare( Expression left, Expression right ) =>
            Read( left ) is IComparable first and not (double.NaN or float.NaN) &&
            Read( right ) is { } second and not (double.NaN or float.NaN) &&
            first.GetType() == second.GetType()
                ? first.CompareTo( second )
                : null;

        static object Evaluate( Expression constant )
        {
            if ( constant is ConstantExpression { Value: var value } )
                return value;

            // A const variable has the value that it was declared with

            if ( new ConstantValues().Visit( constant ) is var known && !IsConstant( known ) )
                return null;

            return Lambda<Func<object>>( Convert( known, typeof( object ) ) ).Compile( preferInterpretation: true )();
        }
    }

    private sealed class ConstantValues : ExpressionVisitor
    {
        protected override Expression VisitParameter( ParameterExpression node ) =>
            Constants.TryGetValue( node, out var value ) ? Visit( (Expression) value ) : node;
    }
}
