using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;

namespace Hyperbee.XS;

// Finds code that runs, but is probably a mistake

public partial class XsParser
{
    // The statements of a block: the ones after a jump never run, and a value that nothing uses does nothing

    internal static void WarnAboutStatements( ParseContext context, IReadOnlyList<Expression> statements, int skipped, bool hasResult )
    {
        if ( context is not XsContext { Warnings: { } warnings } xsContext )
            return;

        // The directives before the first statement have no place

        var offsets = warnings.GetStatements( statements.Count + skipped, context.Scanner.Cursor.Offset );
        var first = statements.Count + skipped - offsets.Length;
        var canRun = true;

        for ( var i = first; i < statements.Count; i++ )
        {
            var statement = XsParsersHelper.WithoutStop( statements[i] );

            if ( !canRun )
            {
                if ( !HasLabel( statement, xsContext.Labels ) )
                    continue; // one warning is enough

                canRun = true;
            }

            var isLast = i == statements.Count - 1;

            if ( isLast && hasResult )
                break;

            if ( IsUnused( statement ) )
                warnings.Add( offsets[i - first], "This statement does nothing, because its value isn't used." );

            if ( isLast || !AlwaysLeaves( statement, xsContext ) || HasLabel( statements[i + 1], xsContext.Labels ) )
                continue;

            canRun = false;
            warnings.Add( offsets[i + 1 - first], "This statement never runs, because the one before it always jumps away or throws." );
        }
    }

    // Whether what comes after the expression can't run

    internal static bool AlwaysLeaves( Expression node, XsContext context )
    {
        if ( context.Exits.Contains( node ) )
            return true;

        switch ( node )
        {
            case GotoExpression or UnaryExpression { NodeType: ExpressionType.Throw }:
                return true;

            case BlockExpression block:
                var leaves = false;

                foreach ( var expression in block.Expressions )
                    leaves = expression is not LabelExpression && (leaves ? !HasLabel( expression, context.Labels ) : AlwaysLeaves( expression, context ));

                return leaves;

            case ConditionalExpression choice:
                return AlwaysLeaves( choice.IfTrue, context ) && AlwaysLeaves( choice.IfFalse, context );

            case SwitchExpression choice:
                return choice.DefaultBody != null && AlwaysLeaves( choice.DefaultBody, context ) && choice.Cases.All( item => AlwaysLeaves( item.Body, context ) );

            case TryExpression region:
                return region.Finally != null && AlwaysLeaves( region.Finally, context ) ||
                       AlwaysLeaves( region.Body, context ) && region.Handlers.All( handler => AlwaysLeaves( handler.Body, context ) );

            case LoopExpression loop:
                return IsEndless( null, loop.Body, loop.BreakLabel );

            default:
                return false;
        }
    }

    // Whether a loop goes on until something in it jumps to another place

    internal static bool IsEndless( Expression condition, Expression body, LabelTarget breakLabel ) =>
        (condition == null || XsParsersHelper.WithoutStop( condition ) is ConstantExpression { Value: true }) &&
        (breakLabel == null || !JumpFinder.Has( body, target => target == breakLabel, ofLabels: false ));

    private static bool HasLabel( Expression node, HashSet<LabelTarget> labels ) =>
        labels.Count > 0 && JumpFinder.Has( node, labels.Contains, ofLabels: true );

    private sealed class JumpFinder( Func<LabelTarget, bool> isTarget, bool ofLabels ) : ExpressionVisitor
    {
        private bool _found;

        public static bool Has( Expression node, Func<LabelTarget, bool> isTarget, bool ofLabels )
        {
            var finder = new JumpFinder( isTarget, ofLabels );
            finder.Visit( node );
            return finder._found;
        }

        protected override Expression VisitGoto( GotoExpression node )
        {
            _found |= !ofLabels && isTarget( node.Target );
            return base.VisitGoto( node );
        }

        protected override Expression VisitLabel( LabelExpression node )
        {
            _found |= ofLabels && isTarget( node.Target );
            return base.VisitLabel( node );
        }

        protected override Expression VisitLambda<T>( Expression<T> node ) => node;
    }

    // Whether a statement has a value and does nothing else

    private static bool IsUnused( Expression node ) => node.Type != typeof( void ) && node is not DirectiveExpression && EffectFinder.HasNone( node );

    private sealed class EffectFinder : ExpressionVisitor
    {
        private bool _found;

        public static bool HasNone( Expression node )
        {
            var finder = new EffectFinder();
            finder.Visit( node );
            return !finder._found;
        }

        public override Expression Visit( Expression node )
        {
            switch ( node )
            {
                case null or LambdaExpression:
                    return node;

                case BinaryExpression { NodeType: ExpressionType.Assign or (>= ExpressionType.AddAssign and <= ExpressionType.SubtractAssignChecked) }:
                case UnaryExpression { NodeType: ExpressionType.Throw or (>= ExpressionType.PreIncrementAssign and <= ExpressionType.PostDecrementAssign) }:
                case GotoExpression or LabelExpression or LoopExpression or TryExpression or SwitchExpression:
                case NewExpression or InvocationExpression or DynamicExpression or RuntimeVariablesExpression:
                case MethodCallExpression call when !IsOperator( call.Method ):
                case { NodeType: ExpressionType.Extension }:
                    _found = true;
                    return node;

                default:
                    return base.Visit( node );
            }
        }

        // XS calls a method for some of its operators, such as + on text and **

        private static bool IsOperator( MethodInfo method ) => method.IsStatic &&
            (method.DeclaringType == typeof( string ) && method.Name == nameof( string.Concat ) ||
             method.DeclaringType == typeof( Math ) && method.Name == nameof( Math.Pow ) ||
             method.DeclaringType?.Assembly == typeof( XsParser ).Assembly);
    }

    // Checks that always give the same answer

    private static void WarnAboutPattern( ParseContext context, Type input, Pattern pattern, int offset )
    {
        // "x is var y" gives a value a name

        if ( context is not XsContext { Warnings: { } warnings } || pattern is not (OrPattern or AndPattern or NotPattern or NullPattern or ConstantPattern or RelationalPattern or TypePattern) )
            return;

        var (_, resolver) = context;
        var reader = new ClaimReader( resolver );
        var place = new Place( input );

        if ( !CanHold( [reader.Read( pattern, place, input, true )], new() ) )
            warnings.Add( offset, $"This check is always false, because no value of type '{input}' matches it." );
        else if ( !CanHold( [reader.Read( pattern, place, input, false )], new() ) )
            warnings.Add( offset, $"This check is always true, because every value of type '{input}' matches it." );
    }

    internal static void WarnAboutOperator( ParseContext context, string text, Expression left, Expression right, int offset )
    {
        if ( context is not XsContext { Warnings: { } warnings } )
            return;

        if ( text is ("/" or "%" or "/=" or "%=") && AlwaysDividesByZero( left, right ) )
            warnings.Add( offset, "This always divides by zero." );

        if ( text is not ("==" or "!=") )
            return;

        var other = ImplicitConversion.IsNull( left ) ? right : ImplicitConversion.IsNull( right ) ? left : null;

        if ( other != null && other.Type.IsValueType && !IsNullable( other.Type ) )
            warnings.Add( offset, $"This check is always {(text == "==" ? "false" : "true")}, because a value of type '{other.Type}' is never null." );
    }

    // Only a float or a double can be divided by zero, and a missing number gives another one

    private static bool AlwaysDividesByZero( Expression left, Expression right )
    {
        if ( !IsWhole( left.Type ) || !IsWhole( Underlying( right.Type ) ) || !IsConstant( right ) )
            return false;

        return Evaluate( right ) switch
        {
            null => false,
            char character => character == 0,
            var divisor => System.Convert.ToDecimal( divisor ) == 0
        };

        static bool IsWhole( Type type ) => ImplicitConversion.IsNumber( type ) && type != typeof( float ) && type != typeof( double );
    }
}
