using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

public class BoundedParser<T> : Parser<T>, ISeekable
{
    private readonly Func<ParseContext, bool> _condition;
    private readonly Action<ParseContext> _before;
    private readonly Parser<T> _parser;
    private readonly Action<ParseContext> _after;
    private readonly char[] _expectedChars;

    // Without a condition, Parse returns false when the inner parser fails, so
    // this one starts where the inner parser does.
    //
    // With a condition it does not: a condition that holds makes Parse return
    // true even when the inner parser matched nothing, so the inner parser's
    // chars would be a lie. Such a parser can start wherever its condition
    // holds, which only the caller knows, so it seeks on chars the caller
    // declares and not at all otherwise.
    public bool CanSeek => _condition == null
        ? SeekHints.Of( _parser ).CanSeek
        : _expectedChars.Length > 0;

    public char[] ExpectedChars => _condition == null
        ? SeekHints.Of( _parser ).ExpectedChars
        : _expectedChars;

    // StartsWith allows leading white space by default, which is what the
    // declaring overload builds its condition from.
    public bool SkipWhitespace => _condition == null
        ? SeekHints.Of( _parser ).SkipWhitespace
        : true;

    public BoundedParser( Func<ParseContext, bool> condition, Action<ParseContext> before, Parser<T> parser, Action<ParseContext> after )
        : this( condition, before, parser, after, [] )
    {
    }

    public BoundedParser( Func<ParseContext, bool> condition, Action<ParseContext> before, Parser<T> parser, Action<ParseContext> after, char[] expectedChars )
    {
        _condition = condition;
        _before = before;
        _parser = parser ?? throw new ArgumentNullException( nameof( parser ) );
        _after = after;
        _expectedChars = expectedChars ?? [];
    }

    public override bool Parse( ParseContext context, ref ParseResult<T> result )
    {
        context.EnterParser( this );

        var parseResult = new ParseResult<T>();

        var valid = _condition?.Invoke( context ) ?? true;

        if ( valid )
        {
            _before?.Invoke( context );

            var start = context.Scanner.Cursor.Position;

            if ( !_parser.Parse( context, ref parseResult ) )
            {
                context.Scanner.Cursor.ResetPosition( start );

                if ( _condition == null ) // if condition was true then always return true (this is what IfParser does)
                    valid = false;
            }
            else
            {
                result.Set( parseResult.Start, parseResult.End, parseResult.Value );
            }

            _after?.Invoke( context );
        }

        context.ExitParser( this );
        return valid;
    }
}

public static partial class XsParsers
{
    public static Parser<T> BoundedIf<T>(
        Func<ParseContext, bool> condition,
        Action<ParseContext> before,
        Parser<T> parser,
        Action<ParseContext> after )
    {
        return new BoundedParser<T>( condition, before, parser, after );
    }

    // Takes the prefix the parser starts with, rather than a condition, so the
    // condition and the seek hint are the same literal and cannot drift apart.
    // A choice holding this parser can then skip it unless that prefix is next.
    public static Parser<T> BoundedIfStartsWith<T>(
        string prefix,
        Action<ParseContext> before,
        Parser<T> parser,
        Action<ParseContext> after )
    {
        if ( string.IsNullOrEmpty( prefix ) )
            throw new ArgumentException( "Prefix cannot be null or empty.", nameof( prefix ) );

        return new BoundedParser<T>( ctx => ctx.StartsWith( prefix ), before, parser, after, [prefix[0]] );
    }

    public static Parser<T> Bounded<T>(
        Action<ParseContext> before,
        Parser<T> parser,
        Action<ParseContext> after )
    {
        return new BoundedParser<T>( default, before, parser, after );
    }

    public static Parser<T> Bounded<T>(
        Action<ParseContext> before,
        Parser<T> parser )
    {
        return new BoundedParser<T>( default, before, parser, default );
    }

    public static Parser<T> Bounded<T>(
        Parser<T> parser,
        Action<ParseContext> after )
    {
        return new BoundedParser<T>( default, default, parser, after );
    }
}
