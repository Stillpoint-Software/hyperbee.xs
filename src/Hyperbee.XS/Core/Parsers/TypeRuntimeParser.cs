using System.Text;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

internal class TypeRuntimeParser : Parser<NamedType>, ISeekable
{
    // Parse skips white space, then reads the dot-separated type name, whose
    // first segment is an identifier. Nothing resolves without that segment: a
    // name starting at the generic argument list is the empty string, which no
    // resolver matches. Where nothing but a type can stand, it can be that of a
    // tuple, which starts with "(".
    public bool CanSeek => true;
    public char[] ExpectedChars => TakesTuple ? SeekHints.TypeStart : SeekHints.IdentifierStart;
    public bool SkipWhitespace => true;

    private readonly bool _backtrack;
    private readonly TypeSuffix _suffix;

    private bool TakesTuple => !_backtrack && _suffix is TypeSuffix.Declared or TypeSuffix.New or TypeSuffix.Operand;

    public TypeRuntimeParser( bool backtrack, TypeSuffix suffix = TypeSuffix.None )
    {
        _backtrack = backtrack;
        _suffix = suffix;
        Name = "TypeRuntime";
    }

    public override bool Parse( ParseContext context, ref ParseResult<NamedType> result )
    {
        StackGuard.ThrowIfDeep(); // List<List<int>>

        context.EnterParser( this );

        var scanner = context.Scanner;
        var cursor = scanner.Cursor;
        var backtrack = _backtrack;

        var typeBuilder = new StringBuilder();
        var positions = backtrack ? new Stack<TextPosition>() : null;

        var start = cursor.Position;
        var position = start;

        context.SkipWhiteSpace();

        if ( TakesTuple && cursor.Current == '(' )
        {
            var isTuple = TryReadTuple( context, out var tuple );

            if ( isTuple )
                result.Set( start.Offset, cursor.Offset, ReadSuffix( context, tuple ) );
            else
                cursor.ResetPosition( start );

            context.ExitParser( this );
            return isTuple;
        }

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

            context.SkipWhiteSpace();
        }

        if ( scanner.Cursor.Current == ':' && _suffix != TypeSuffix.Pattern && !typeBuilder.ToString().Contains( '.' ) )
        {
            // Invalid for types to end with a colon (Identifier is being used as a label)
            cursor.ResetPosition( start );
            context.ExitParser( this );
            return false;
        }

        // get any generic argument types

        var genericArgs = new List<NamedType>();

        if ( scanner.ReadChar( '<' ) )
        {
            context.SkipWhiteSpace();

            do
            {
                var genericArgResult = new ParseResult<NamedType>();

                if ( XsParsers.NamedType( TypeSuffix.Declared ).Parse( context, ref genericArgResult ) ) // generic arguments cannot be backtracked
                {
                    genericArgs.Add( genericArgResult.Value );
                }
                else
                {
                    cursor.ResetPosition( start );
                    context.ExitParser( this );
                    return false;
                }

                context.SkipWhiteSpace();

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
            var named = genericArgs.Count > 0
                ? Named( Close( context, start, resolvedType, [.. genericArgs.Select( arg => arg.Type )] ), [.. genericArgs.Select( arg => arg.Shape )] )
                : new NamedType( resolvedType, null );

            named = ReadSuffix( context, named );

            result.Set( start.Offset, cursor.Position.Offset, named );
            context.ExitParser( this );
            return true;
        }

        cursor.ResetPosition( start );
        context.ExitParser( this );
        return false;

        static NamedType Named( Type type, TupleShape[] shapes ) => new( type, TupleShape.OfArguments( type, shapes ) );
    }

    private static Type Close( ParseContext context, TextPosition start, Type type, Type[] arguments )
    {
        try
        {
            return type.MakeGenericType( arguments );
        }
        catch ( Exception exception ) when ( exception is ArgumentException or TypeLoadException )
        {
            var cursor = context.Scanner.Cursor;
            var offset = start.Offset;

            while ( char.IsWhiteSpace( cursor.Buffer[offset] ) )
                offset++;

            throw new SyntaxException( $"The type '{type.Name.Split( '`' )[0]}' can't be used with {TypeResolver.Describe( arguments )}.", cursor, offset );
        }
    }

    // ( int, string ), or ( int id, string name )

    private static bool TryReadTuple( ParseContext context, out NamedType tuple )
    {
        var cursor = context.Scanner.Cursor;
        var offset = cursor.Offset;
        var end = 0;

        tuple = default;

        // Looking at the text first costs less than resolving a type for every group
        if ( !SourceText.SkipTupleType( cursor.Span, ref end ) )
            return false;

        // The parameters of a lambda look the same: ( int x, int y ) => x + y

        SourceText.SkipSpace( cursor.Span, ref end );

        if ( cursor.Span[end..].StartsWith( "=>" ) && (context as XsContext)?.ArmArrow != offset + end )
            return false;

        var types = new List<NamedType>();
        var names = new List<string>();
        cursor.Advance();

        do
        {
            var type = new ParseResult<NamedType>();

            if ( !XsParsers.NamedType( TypeSuffix.Declared ).Parse( context, ref type ) )
                return false;

            types.Add( type.Value );
            context.SkipWhiteSpace();

            var place = cursor.Offset;
            var name = IdentifierReader.TryRead( cursor, out var identifier ) ? identifier.ToString() : null;

            if ( name != null && TupleNames.FindMistake( names, name ) is { } mistake )
                throw new SyntaxException( mistake, cursor, place );

            names.Add( name );
            context.SkipWhiteSpace();
        } while ( context.Scanner.ReadChar( ',' ) );

        if ( !context.Scanner.ReadChar( ')' ) )
            return false;

        try
        {
            tuple = new( TupleValue.MakeType( [.. types.Select( type => type.Type )] ), TupleShape.Create( [.. names], [.. types.Select( type => type.Shape )] ) );
            return true;
        }
        catch ( SyntaxException exception )
        {
            throw ScriptError.At( context, offset, exception );
        }
    }

    // int?, int[], int?[][]

    private NamedType ReadSuffix( ParseContext context, NamedType named )
    {
        var (type, shape) = named;
        var cursor = context.Scanner.Cursor;

        if ( _suffix == TypeSuffix.None )
            return named;

        if ( cursor.Current == '?' && IsNullable() )
        {
            cursor.Advance();

            if ( type.IsValueType && type != typeof( void ) && Nullable.GetUnderlyingType( type ) == null )
                (type, shape) = (typeof( Nullable<> ).MakeGenericType( type ), Inside( shape ));
        }

        if ( _suffix == TypeSuffix.New )
            return new( type, shape );

        // The first brackets are the outermost array: int[][,] is an array of int[,]

        var ranks = new Stack<int>();

        while ( TryReadRank( out var rank ) )
            ranks.Push( rank );

        if ( ranks.Count > 0 )
            SpanItems.ThrowIfHeld( type, "An array" );

        foreach ( var rank in ranks )
            (type, shape) = (rank == 1 ? type.MakeArrayType() : type.MakeArrayType( rank ), Inside( shape ));

        return new( type, shape );

        static TupleShape Inside( TupleShape shape ) => TupleShape.Create( null, [shape] );

        // "x is int? 1 : 2" chooses, and "x is int?" does not

        bool IsNullable()
        {
            if ( _suffix == TypeSuffix.Declared )
                return true;

            var start = cursor.Position;
            cursor.Advance();
            var next = cursor.Eof ? '\0' : cursor.Current;

            if ( _suffix == TypeSuffix.New )
            {
                cursor.ResetPosition( start );
                return next is '[' or '(';
            }

            context.SkipWhiteSpace();
            next = cursor.Eof ? '\0' : cursor.Current;

            var startsValue = Character.IsIdentifierPart( next ) || next is '(' or '{' or '"' or '\'' or '`' or '@' or '-' or '+' or '~' ||
                next == '!' && cursor.PeekNext() != '=';

            cursor.ResetPosition( start );
            return type.IsValueType && !startsValue;
        }

        bool TryReadRank( out int rank )
        {
            var start = cursor.Position;
            rank = 1;

            context.SkipWhiteSpace();

            if ( context.Scanner.ReadChar( '[' ) )
            {
                context.SkipWhiteSpace();

                while ( context.Scanner.ReadChar( ',' ) )
                {
                    rank++;
                    context.SkipWhiteSpace();
                }

                if ( context.Scanner.ReadChar( ']' ) )
                    return true;
            }

            cursor.ResetPosition( start );
            return false;
        }
    }

    // Resolve a type-name the way C# resolves a simple name: namespaces from `using`
    // directives first, then the implicit System namespace, then the name as written.
    //
    // The name as written matches any referenced type by simple or full name, and
    // reference order is not stable. Trying namespaces first keeps a name such as
    // `Console` from resolving to CoreLib's public-but-unexposed Internal.Console.

    private const string ImplicitNamespace = "System";

    internal static Type ResolveTypeName( ParseContext context, TypeResolver resolver, string typeName )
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

// The type alone, for where the names of its tuples have no use

internal sealed class PlainTypeParser( Parser<NamedType> type ) : Parser<Type>, ISeekable
{
    public bool CanSeek => true;
    public char[] ExpectedChars => SeekHints.Of( type ).ExpectedChars;
    public bool SkipWhitespace => true;

    public override bool Parse( ParseContext context, ref ParseResult<Type> result )
    {
        context.EnterParser( this );

        var named = new ParseResult<NamedType>();
        var parsed = type.Parse( context, ref named );

        if ( parsed )
            result.Set( named.Start, named.End, named.Value.Type );

        context.ExitParser( this );
        return parsed;
    }
}

/// <summary>
/// What can follow the name of a type and belong to it.
/// </summary>
public enum TypeSuffix
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>"?" and "[]", where only a type is expected, as in a declaration.</summary>
    Declared,

    /// <summary>"?" and "[]", where "?" could also start a choice, as after "is".</summary>
    Operand,

    /// <summary>The same in a pattern, where a ":" can follow, as in "case int:".</summary>
    Pattern,

    /// <summary>"?" before the bounds of a new array.</summary>
    New
}

public static partial class XsParsers
{
    public static Parser<Type> TypeRuntime( TypeSuffix suffix, bool backtrack = false )
    {
        return new PlainTypeParser( NamedType( suffix, backtrack ) );
    }

    public static Parser<Type> TypeRuntime( bool backtrack = false )
    {
        return new PlainTypeParser( new TypeRuntimeParser( backtrack ) );
    }

    internal static Parser<NamedType> NamedType( TypeSuffix suffix, bool backtrack = false )
    {
        return new TypeRuntimeParser( backtrack, suffix );
    }
}
