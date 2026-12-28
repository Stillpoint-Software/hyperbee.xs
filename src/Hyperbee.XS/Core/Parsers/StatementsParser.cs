using Parlot.Fluent;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS.Core.Parsers;

public static partial class XsParsers
{
    /// <summary>
    /// Reads the statements of a block, up to its end. A <c>;</c> on its own before the first one does nothing.
    /// </summary>
    public static Parser<IReadOnlyList<T>> Statements<T>( Parser<T> statement ) =>
        ZeroOrMany( Terms.Char( ';' ) ).SkipAnd( ZeroOrMany( statement.Then( static ( context, value ) =>
        {
            context.ThrowIfOperatorAfterBody();
            return value;
        } ) ) );
}
