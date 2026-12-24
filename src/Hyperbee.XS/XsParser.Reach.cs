using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.ImplicitConversion;

namespace Hyperbee.XS;

// Finds a case that can never run, because the ones before it take every value that it matches.
// It knows values, ranges, types and what matches anything. It does not add cases up, so it does not
// know that "true" and "false" are every bool.

public partial class XsParser
{
    private readonly record struct Reach( Pattern Pattern, bool HasGuard, int Offset );

    private static void ThrowIfNeverRuns( ParseContext context, Type input, Reach[] cases )
    {
        var constants = new Dictionary<Expression, object>();

        for ( var i = 1; i < cases.Length; i++ )
        {
            if ( IsTaken( cases[i].Pattern, i ) )
                throw new SyntaxException( "This case never runs, because an earlier one takes the same values.", context.Scanner.Cursor, cases[i].Offset );
        }

        return;

        // Each side of "1 or 2" can be taken by a different case

        bool IsTaken( Pattern pattern, int count ) => pattern switch
        {
            OrPattern or => IsTaken( or.Left, count ) && IsTaken( or.Right, count ),
            _ => cases.Take( count ).Any( earlier => !earlier.HasGuard && Covers( earlier.Pattern, pattern ) )
        };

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

            // The value of a const variable is not known here

            if ( HasVariable( constant ) )
                return null;

            return Lambda<Func<object>>( Convert( constant, typeof( object ) ) ).Compile( preferInterpretation: true )();
        }

        static bool HasVariable( Expression constant ) => constant switch
        {
            ParameterExpression => true,
            UnaryExpression unary => HasVariable( unary.Operand ),
            BinaryExpression binary => HasVariable( binary.Left ) || HasVariable( binary.Right ),
            _ => false
        };
    }
}
