using System.Linq.Expressions;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// Reads a type and the name declared with it: the "int x" of "int x = 5". What may follow the name
// is part of the match, because "a < b" and "x y" can start the same way.

internal sealed class TypedNameParser : Parser<(NamedType Type, string Name)>, ISeekable
{
    // Parse skips white space, then reads a type, which starts with an identifier or a "(".
    public bool CanSeek => true;
    public char[] ExpectedChars => SeekHints.TypeStart;
    public bool SkipWhitespace => true;

    private readonly string[] _followedBy;

    public TypedNameParser( params string[] followedBy )
    {
        _followedBy = followedBy;
        Name = "TypedName";
    }

    public override bool Parse( ParseContext context, ref ParseResult<(NamedType Type, string Name)> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        // Looking at the text first costs less than resolving a type for every identifier
        if ( IsDeclaration( cursor.Span ) )
        {
            var type = new ParseResult<NamedType>();

            if ( XsParsers.NamedType( TypeSuffix.Declared ).Parse( context, ref type ) )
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
        var isTuple = SourceText.SkipTupleType( text, ref at ); // ( int, string )

        // a.b.C

        while ( !isTuple )
        {
            if ( !SourceText.SkipIdentifier( text, ref at ) )
                return false;

            if ( at == text.Length || text[at] != '.' )
                break;

            at++;
        }

        var hasSpace = SourceText.SkipSpace( text, ref at ) || isTuple;

        // <int, string>

        if ( !isTuple && at < text.Length && text[at] == '<' )
        {
            var depth = 0;

            do
            {
                if ( depth > 0 && SourceText.SkipTupleType( text, ref at ) )
                    continue;

                if ( text[at] == '<' )
                    depth++;
                else if ( text[at] == '>' )
                    depth--;
                else if ( !Character.IsIdentifierPart( text[at] ) && !Character.IsWhiteSpaceOrNewLine( text[at] ) && text[at] is not (',' or '.' or '?' or '[' or ']') )
                    return false;

                at++;
            } while ( depth > 0 && at < text.Length );

            hasSpace = true;
            SourceText.SkipSpace( text, ref at );
        }

        // int?, int[], int[,]

        while ( at < text.Length && text[at] is ('?' or '[' or ']' or ',') )
        {
            hasSpace = true;
            at++;
            SourceText.SkipSpace( text, ref at );
        }

        if ( !hasSpace || !SourceText.SkipIdentifier( text, ref at ) )
            return false;

        SourceText.SkipSpace( text, ref at );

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
}

public static partial class XsParsers
{
    /// <summary>
    /// Reads a type and a name, such as "int x", when one of the given tokens comes next.
    /// </summary>
    public static Parser<(Type Type, string Name)> TypedName( params string[] followedBy )
    {
        return NamedTypeAndName( followedBy ).Then( static typed => (typed.Type.Type, typed.Name) );
    }

    /// <summary>
    /// Reads a type and a name, and makes a variable of them that knows the names in the type, as in
    /// "( int id, string name ) row". The caller adds it to the scope.
    /// </summary>
    public static Parser<ParameterExpression> DeclaredVariable( params string[] followedBy )
    {
        return NamedTypeAndName( followedBy ).Then( static typed => TupleNames.Set( Expression.Variable( typed.Type.Type, typed.Name ), typed.Type.Shape ) );
    }

    internal static Parser<(NamedType Type, string Name)> NamedTypeAndName( params string[] followedBy )
    {
        return new TypedNameParser( followedBy );
    }
}
