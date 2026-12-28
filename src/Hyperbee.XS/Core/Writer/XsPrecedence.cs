using System.Linq.Expressions;

namespace Hyperbee.XS.Core.Writer;

// How tightly each expression binds, in the order of the levels in XsParser.ExpressionParser.
internal static class XsPrecedence
{
    public const int Lowest = 0;
    public const int Assignment = 1;
    public const int Coalesce = 2;
    public const int Relational = 9;
    public const int Power = 13;
    public const int Unary = 14;
    public const int Cast = 15;
    public const int Primary = 16;

    public static int Of( Expression node )
    {
        switch ( node.NodeType )
        {
            case ExpressionType.OrElse:
                return 3;
            case ExpressionType.AndAlso:
                return 4;
            case ExpressionType.Or:
                return 5;
            case ExpressionType.ExclusiveOr:
                return 6;
            case ExpressionType.And:
                return 7;

            case ExpressionType.Equal:
            case ExpressionType.NotEqual:
                return 8;

            case ExpressionType.LessThan:
            case ExpressionType.LessThanOrEqual:
            case ExpressionType.GreaterThan:
            case ExpressionType.GreaterThanOrEqual:
            case ExpressionType.TypeIs:
                return Relational;

            case ExpressionType.LeftShift:
            case ExpressionType.RightShift:
                return 10;

            case ExpressionType.Add:
            case ExpressionType.AddChecked:
            case ExpressionType.Subtract:
            case ExpressionType.SubtractChecked:
                return 11;

            case ExpressionType.Multiply:
            case ExpressionType.MultiplyChecked:
            case ExpressionType.Divide:
            case ExpressionType.Modulo:
                return 12;

            case ExpressionType.Power:
                return Power;

            case ExpressionType.Coalesce:
                return Coalesce;

            case ExpressionType.UnaryPlus:
            case ExpressionType.Negate:
            case ExpressionType.NegateChecked:
            case ExpressionType.Not:
            case ExpressionType.OnesComplement:
            case ExpressionType.IsTrue:
            case ExpressionType.IsFalse:
            case ExpressionType.PreIncrementAssign:
            case ExpressionType.PreDecrementAssign:
            case ExpressionType.PostIncrementAssign:
            case ExpressionType.PostDecrementAssign:
                return Unary;

            case ExpressionType.Convert:
            case ExpressionType.ConvertChecked:
            case ExpressionType.TypeAs:
                return Cast;

            case ExpressionType.Constant:
                return XsLiteral.Precedence( (ConstantExpression) node );

            case ExpressionType.ArrayIndex:
            case ExpressionType.ArrayLength:
            case ExpressionType.Call:
            case ExpressionType.Default:
            case ExpressionType.Index:
            case ExpressionType.Invoke:
            case ExpressionType.ListInit:
            case ExpressionType.MemberAccess:
            case ExpressionType.MemberInit:
            case ExpressionType.New:
            case ExpressionType.NewArrayBounds:
            case ExpressionType.NewArrayInit:
            case ExpressionType.Parameter:
                return Primary;

            case ExpressionType.Conditional when XsVisitor.IsChoice( (ConditionalExpression) node ):
                return Assignment;

            case ExpressionType.Block when ListValue.FindFilled( node ) != null:
                return Primary;

            case ExpressionType.Block when ObjectCopy.FindWritten( node ) != null:
                return Power;

            case ExpressionType.Block when node is BlockExpression { Expressions.Count: 1, Variables.Count: 0 } block:
                return Of( block.Expressions[0] ); // written without its braces

            default:
                return node is BinaryExpression ? Assignment : Lowest;
        }
    }
}
