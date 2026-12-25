using System.Linq.Expressions;
using Parlot.Fluent;

namespace Hyperbee.XS.Core;

public record ExtensionBinder(
    Parser<Expression> ExpressionParser,
    Deferred<Expression> StatementParser
)
{
    /// <summary>
    /// Reads what a prefix operator such as <c>-</c> applies to, without the operators after it:
    /// the <c>f()</c> of <c>-f() + 1</c>. Only an extension of type <see cref="ExtensionType.Expression"/> gets it.
    /// </summary>
    public Parser<Expression> OperandParser { get; init; }
}

[Flags]
public enum ExtensionType
{
    None = 0,
    Directive = 1,
    Literal = 2,
    Expression = 4,
    Terminated = 8,
}

public interface IParseExtension
{
    ExtensionType Type { get; }
    string Key { get; }
    Parser<Expression> CreateParser( ExtensionBinder binder );
}
