using Hyperbee.XS.Internal;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

public record KeywordParserPair<T>( string Key, Parser<T> Parser );

public sealed class KeywordLookupParser<T> : Parser<T>, ISeekable
{
    // A keyword can have more than one parser: an extension may register a
    // keyword the core grammar already has, such as yield-break's "break".
    // Parse tries the latest first and falls back to the earlier ones, so
    // an extension narrows a keyword with a condition instead of replacing it.
    private readonly Dictionary<string, List<Parser<T>>> _parsers = new();
    private char[] _expectedChars;

    // Parse skips white space, reads an identifier and looks it up, so it can
    // only match where one of the registered keywords starts. With no keyword
    // registered the lookup never hits and a choice is free to skip it.
    public bool CanSeek => true;

    public char[] ExpectedChars => _expectedChars ??= _parsers.Keys
        .Select( keyword => keyword[0] )
        .Distinct()
        .OrderBy( c => c )
        .ToArray();

    public bool SkipWhitespace => true;

    public KeywordLookupParser()
    {
        Name = "KeywordLookup";
    }

    public KeywordLookupParser<T> Add( string keyword, Parser<T> parser )
    {
        if ( string.IsNullOrWhiteSpace( keyword ) )
        {
            throw new ArgumentException( "Keyword cannot be null or whitespace.", nameof( keyword ) );
        }

        ThrowIf.Null( parser );

        if ( !_parsers.TryGetValue( keyword, out var parsers ) )
            _parsers[keyword] = parsers = [];

        parsers.Add( parser );
        _expectedChars = null; // a keyword added after the chars were read

        return this;
    }

    public KeywordLookupParser<T> Add( params KeywordParserPair<T>[] parsers )
    {
        ThrowIf.Null( parsers );

        foreach ( var (keyword, parser) in parsers )
        {
            Add( keyword, parser );
        }

        return this;
    }

    public override bool Parse( ParseContext context, ref ParseResult<T> result )
    {
        context.EnterParser( this );

        var scanner = context.Scanner;
        var cursor = scanner.Cursor;

        var start = cursor.Position;

        context.SkipWhiteSpace();

        if ( IdentifierReader.TryRead( cursor, out var identifier ) && _parsers.TryGetValue( identifier.ToString(), out var parsers ) )
        {
            var afterKeyword = cursor.Position;

            for ( var i = parsers.Count - 1; i >= 0; i-- )
            {
                if ( parsers[i].Parse( context, ref result ) )
                {
                    var end = cursor.Position;

                    context.SkipWhiteSpace();
                    (context as XsContext)?.SetKeywordEnd( end );

                    context.ExitParser( this );
                    return true;
                }

                cursor.ResetPosition( afterKeyword );
            }
        }

        cursor.ResetPosition( start );
        context.ExitParser( this );
        return false;
    }
}

public static partial class XsParsers
{
    public static KeywordLookupParser<T> KeywordLookup<T>()
    {
        return new KeywordLookupParser<T>();
    }

    public static KeywordLookupParser<T> KeywordLookup<T>( string name )
    {
        return new KeywordLookupParser<T> { Name = name };
    }
}
