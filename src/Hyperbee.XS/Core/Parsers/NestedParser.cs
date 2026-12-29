using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// Keeps count of how deep an expression is inside other ones, and gives it stack to go on

internal sealed class NestedParser<T> : Parser<T>, ISeekable
{
    private readonly Parser<T> _parser;
    private readonly NestedParse<T> _parse;

    public NestedParser( Parser<T> parser ) => (_parser, _parse) = (parser, parser.Parse);

    public bool CanSeek => SeekHints.Of( _parser ).CanSeek;
    public char[] ExpectedChars => SeekHints.Of( _parser ).ExpectedChars;
    public bool SkipWhitespace => SeekHints.Of( _parser ).SkipWhitespace;

    public override bool Parse( ParseContext context, ref ParseResult<T> result )
    {
        context.EnterParser( this );
        var isMatch = StackGuard.ParseNested( context, _parse, ref result );
        context.ExitParser( this );

        return isMatch;
    }
}

public static partial class XsParsers
{
    internal static Parser<T> Nested<T>( this Parser<T> parser ) => new NestedParser<T>( parser );
}
