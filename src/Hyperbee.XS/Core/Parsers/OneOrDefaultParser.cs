using Parlot.Fluent;

namespace Hyperbee.XS.Core.Parsers;

public static partial class XsParsers
{
    // Parlot 2.x ZeroOrOne returns IReadOnlyList<T>. XS grammars want the scalar
    // shape that 1.3.x ZeroOrOne gave: the matched value, or default( T ) when the
    // parser does not match, without failing and without consuming input.
    public static Parser<T> OneOrDefault<T>( Parser<T> parser )
    {
        return parser.Else( default( T ) );
    }
}
