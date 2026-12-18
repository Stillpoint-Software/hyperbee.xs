using System.Text;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

internal class TypeRuntimeParser : Parser<Type>, ISeekable
{
    // Parse skips white space, then reads the dot-separated type name, whose
    // first segment is an identifier. Nothing resolves without that segment: a
    // name starting at the generic argument list is the empty string, which no
    // resolver matches.
    public bool CanSeek => true;
    public char[] ExpectedChars => SeekHints.IdentifierStart;
    public bool SkipWhitespace => true;

    private readonly bool _backtrack;

    public TypeRuntimeParser( bool backtrack )
    {
        _backtrack = backtrack;
        Name = "TypeRuntime";
    }

    public override bool Parse( ParseContext context, ref ParseResult<Type> result )
    {
        context.EnterParser( this );

        var scanner = context.Scanner;
        var cursor = scanner.Cursor;
        var backtrack = _backtrack;

        var typeBuilder = new StringBuilder();
        var positions = backtrack ? new Stack<TextPosition>() : null;

        var start = cursor.Position;
        var position = start;

        scanner.SkipWhiteSpaceOrNewLine();

        // get dot-separated type-name

        while ( IdentifierReader.TryRead( cursor, out var segment ) )
        {
            if ( typeBuilder.Length > 0 )
                typeBuilder.Append( '.' );

            typeBuilder.Append( segment );

            if ( _backtrack )
            {
                positions!.Push( position );
                position = cursor.Position;
            }

            if ( !scanner.ReadChar( '.' ) )
                break;

            scanner.SkipWhiteSpaceOrNewLine();
        }

        if ( scanner.Cursor.Current == ':' )
        {
            // Invalid for types to end with a colon (Identifier is being used as a label)
            cursor.ResetPosition( start );
            context.ExitParser( this );
            return false;
        }

        // get any generic argument types

        var genericArgs = new List<Type>();

        if ( scanner.ReadChar( '<' ) )
        {
            scanner.SkipWhiteSpaceOrNewLine();

            do
            {
                var genericArgResult = new ParseResult<Type>();

                if ( XsParsers.TypeRuntime( backtrack: false ).Parse( context, ref genericArgResult ) ) // generic arguments cannot be backtracked
                {
                    genericArgs.Add( genericArgResult.Value );
                }
                else
                {
                    cursor.ResetPosition( start );
                    context.ExitParser( this );
                    return false;
                }

                scanner.SkipWhiteSpaceOrNewLine();

            } while ( scanner.ReadChar( ',' ) );

            if ( !scanner.ReadChar( '>' ) )
            {
                cursor.ResetPosition( start );
                context.ExitParser( this );
                return false;
            }

            typeBuilder.Append( $"`{genericArgs.Count}" );
        }

        // resolve the type from the type-name
        //
        // if backtrack is enabled, we will try to resolve the type from the most specific type-name
        // and incrementally remove the last segment until we find a match. this is needed because
        // the type-name may have right-side properties or methods that are not part of the type-name.

        var (_, resolver) = context;
        var typeName = typeBuilder.ToString();

        var resolvedType = ResolveTypeName( context, resolver, typeName );

        // Apply fallback backtracking if enabled
        //
        // generic arguments belong to the last segment. once backtracking drops that
        // segment they belong to the member that follows, as in `Tuple.Create<int>( 42 )`,
        // and the member parser reads them again.

        while ( resolvedType == null && backtrack && positions.Count > 0 )
        {
            cursor.ResetPosition( positions.Pop() );
            genericArgs.Clear();

            var lastDotIndex = typeName.LastIndexOf( '.' );

            if ( lastDotIndex == -1 )
                break;

            typeName = typeName[..lastDotIndex];
            resolvedType = ResolveTypeName( context, resolver, typeName );
        }

        if ( resolvedType != null )
        {
            resolvedType = genericArgs.Count > 0
                ? resolvedType.MakeGenericType( genericArgs.ToArray() )
                : resolvedType;

            result.Set( start.Offset, cursor.Position.Offset, resolvedType );
            context.ExitParser( this );
            return true;
        }

        cursor.ResetPosition( start );
        context.ExitParser( this );
        return false;
    }

    // Resolve a type-name the way C# resolves a simple name: namespaces from `using`
    // directives first, then the implicit System namespace, then the name as written.
    //
    // The name as written matches any referenced type by simple or full name, and
    // reference order is not stable. Trying namespaces first keeps a name such as
    // `Console` from resolving to CoreLib's public-but-unexposed Internal.Console.

    private const string ImplicitNamespace = "System";

    private static Type ResolveTypeName( ParseContext context, TypeResolver resolver, string typeName )
    {
        if ( context is XsContext xsContext )
        {
            foreach ( var ns in xsContext.Namespaces )
            {
                var namespaceType = resolver.ResolveType( $"{ns}.{typeName}" );

                if ( namespaceType != null )
                    return namespaceType;
            }
        }

        return resolver.ResolveType( $"{ImplicitNamespace}.{typeName}" )
            ?? resolver.ResolveType( typeName );
    }
}

public static partial class XsParsers
{
    public static Parser<Type> TypeRuntime( bool backtrack = false )
    {
        return new TypeRuntimeParser( backtrack );
    }
}
