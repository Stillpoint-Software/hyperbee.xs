using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Parlot.Fluent;

namespace Hyperbee.XS.Core.Parsers;

public static partial class XsParsers
{
    // How Hyperbee.Expressions says which variable it can't keep

    private static readonly Regex KeptVariable = new( "The variable '(?<name>[^']*)' of type (?<type>.+) can't be kept across", RegexOptions.CultureInvariant );

    /// <summary>
    /// The name of the variable that holds the span of a <c>foreach</c>. No variable of a script can have it.
    /// </summary>
    public const string SpanOfForEach = "foreach";

    /// <summary>
    /// Refuses an async or enumerable block that needs a span after it waits. It keeps its variables in an object, and
    /// a span can only be on the stack.
    /// </summary>
    /// <param name="block">The parser of the block.</param>
    /// <param name="wait">What waits in this block, as an error calls it: <c>an 'await'</c>.</param>
    /// <param name="copy">Makes a copy of the block, because a block keeps what it is lowered to.</param>
    public static Parser<Expression> WithoutKeptSpans( Parser<Expression> block, string wait, Func<Expression, Expression> copy ) =>
        Located( block ).Then( ( ctx, located ) =>
        {
            var finder = new SpanFinder();
            finder.Visit( located.Value );

            if ( finder.Found && FindKept( located.Value, copy ) is { Success: true } kept )
            {
                var (name, type) = (kept.Groups["name"].Value, kept.Groups["type"].Value);

                throw new SyntaxException(
                    name == SpanOfForEach
                        ? $"A 'foreach' over a '{type}' can't hold {wait}. Copy the items first, as in 'ToArray()'."
                        : $"'{name}' is a '{type}', so it can't be kept across {wait}. Copy its items to a variable first, as in 'ToArray()'.",
                    ctx.Scanner.Cursor, located.Offset );
            }

            return located.Value;
        } );

    // Only the lowering knows which variables are needed after a wait

    private static Match FindKept( Expression block, Func<Expression, Expression> copy )
    {
        Match kept = null;

        StackGuard.Run( () =>
        {
            try
            {
                copy( block ).Reduce();
            }
            catch ( Exception exception )
            {
                // Any other mistake shows when the script is compiled

                kept = KeptVariable.Match( exception.InnerException?.Message ?? "" );
            }
        } );

        return kept;
    }

    private sealed class SpanFinder : DeepVisitor
    {
        public bool Found { get; private set; }

        public override Expression Visit( Expression node )
        {
            Found |= node is { Type.IsByRefLike: true };
            return Found ? node : base.Visit( node );
        }
    }
}
