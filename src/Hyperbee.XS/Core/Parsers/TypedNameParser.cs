using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// Reads a type and the name declared with it: the "int x" of "int x = 5". What may follow the name
// is part of the match, because "a < b" and "x y" can start the same way.

internal sealed class TypedNameParser : Parser<(Type Type, string Name)>, ISeekable
{
    // Parse skips white space, then reads a type, which starts with an identifier.
    public bool CanSeek => true;
    public char[] ExpectedChars => SeekHints.IdentifierStart;
    public bool SkipWhitespace => true;

    private readonly string[] _followedBy;

    public TypedNameParser( params string[] followedBy )
    {
        _followedBy = followedBy;
        Name = "TypedName";
    }

    public override bool Parse( ParseContext context, ref ParseResult<(Type Type, string Name)> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        // Looking at the text first costs less than resolving a type for every identifier
        if ( IsDeclaration( cursor.Span ) )
        {
            var type = new ParseResult<Type>();

            if ( XsParsers.TypeRuntime( TypeSuffix.Declared ).Parse( context, ref type ) )
            {
                context.SkipWhiteSpace();

                if ( IdentifierReader.TryRead( cursor, out var name ) )
                {
                    result.Set( start.Offset, cursor.Offset, (type.Value, name.ToString()) );
                    context.ExitParser( this );
                    return true;
                }
            }
        }

        cursor.ResetPosition( start );
        context.ExitParser( this );
        return false;
    }

    private bool IsDeclaration( ReadOnlySpan<char> text )
    {
        var at = 0;

        // a.b.C

        while ( true )
        {
            if ( !SkipIdentifier( text, ref at ) )
                return false;

            if ( at == text.Length || text[at] != '.' )
                break;

            at++;
        }

        var hasSpace = SkipSpace( text, ref at );

        // <int, string>

        if ( at < text.Length && text[at] == '<' )
        {
            var depth = 0;

            do
            {
                if ( text[at] == '<' )
                    depth++;
                else if ( text[at] == '>' )
                    depth--;
                else if ( !Character.IsIdentifierPart( text[at] ) && !Character.IsWhiteSpaceOrNewLine( text[at] ) && text[at] is not (',' or '.' or '?' or '[' or ']') )
                    return false;

                at++;
            } while ( depth > 0 && at < text.Length );

            hasSpace = true;
            SkipSpace( text, ref at );
        }

        // int?, int[], int[,]

        while ( at < text.Length && text[at] is ('?' or '[' or ']' or ',') )
        {
            hasSpace = true;
            at++;
            SkipSpace( text, ref at );
        }

        if ( !hasSpace || !SkipIdentifier( text, ref at ) )
            return false;

        SkipSpace( text, ref at );

        var rest = text[at..];

        foreach ( var follow in _followedBy )
        {
            if ( !rest.StartsWith( follow ) )
                continue;

            var next = rest.Length > follow.Length ? rest[follow.Length] : ' ';

            if ( follow == "=" ? next is not ('=' or '>') : !Character.IsIdentifierStart( follow[0] ) || !Character.IsIdentifierPart( next ) )
                return true;
        }

        return false;
    }

    private static bool SkipIdentifier( ReadOnlySpan<char> text, ref int at )
    {
        if ( at == text.Length || !Character.IsIdentifierStart( text[at] ) )
            return false;

        while ( at < text.Length && Character.IsIdentifierPart( text[at] ) )
            at++;

        return true;
    }

    private static bool SkipSpace( ReadOnlySpan<char> text, ref int at )
    {
        var start = at;

        while ( at < text.Length )
        {
            var rest = text[at..];

            if ( Character.IsWhiteSpaceOrNewLine( rest[0] ) )
            {
                at++;
                continue;
            }

            var isLine = rest.StartsWith( "//" );

            if ( !isLine && !rest.StartsWith( "/*" ) )
                break;

            var size = isLine ? rest.IndexOf( '\n' ) : rest[2..].IndexOf( "*/" );

            if ( size < 0 )
            {
                at = text.Length;
                break;
            }

            at += isLine ? size + 1 : size + 4;
        }

        return at > start;
    }
}

public static partial class XsParsers
{
    /// <summary>
    /// Reads a type and a name, such as "int x", when one of the given tokens comes next.
    /// </summary>
    public static Parser<(Type Type, string Name)> TypedName( params string[] followedBy )
    {
        return new TypedNameParser( followedBy );
    }
}
