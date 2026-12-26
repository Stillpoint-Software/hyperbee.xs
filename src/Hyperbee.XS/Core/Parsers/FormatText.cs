using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Parlot;
using Parlot.Fluent;

namespace Hyperbee.XS.Core.Parsers;

/// <summary>
/// Reads text with holes, such as {name,10:N2}. Each hole is parsed as an expression, so it can
/// hold a string of its own.
/// </summary>
public static class FormatText
{
    /// <summary>
    /// Reads from after the opening quote to the end of the closing one.
    /// </summary>
    /// <returns>A format for String.Format, with a value for each of its items.</returns>
    public static (string Format, IReadOnlyList<Expression> Values) Read( ParseContext context, Parser<Expression> expression, char quote, bool verbatim = false )
    {
        var cursor = context.Scanner.Cursor;
        var format = new StringBuilder();
        var text = new StringBuilder();
        var values = new List<Expression>();

        while ( true )
        {
            if ( cursor.Eof )
                throw new SyntaxException( "The string has no closing quote.", cursor );

            var current = cursor.Current;

            if ( current == quote )
            {
                cursor.Advance();

                if ( !verbatim || cursor.Eof || cursor.Current != quote )
                    break;

                text.Append( quote );
                cursor.Advance();
                continue;
            }

            if ( current == '\\' && !verbatim )
            {
                if ( cursor.PeekNext() != quote && cursor.PeekNext() != '\0' && TextMistake.EndOfEscape( cursor.Buffer, cursor.Offset ) < 0 )
                    throw TextMistake.UnknownEscape( cursor, cursor.Offset );

                cursor.Advance();

                if ( cursor.Current != quote )
                    text.Append( current );

                text.Append( cursor.Current );
                cursor.Advance();
                continue;
            }

            if ( current is '{' or '}' && cursor.PeekNext() == current )
            {
                text.Append( current );
                cursor.Advance( 2 );
                continue;
            }

            if ( current == '}' )
                throw new SyntaxException( "A '}' in the text of an interpolated string is written '}}'.", cursor );

            if ( current == '{' )
            {
                cursor.Advance();
                AddText();
                AddHole();
                continue;
            }

            text.Append( current );
            cursor.Advance();
        }

        AddText();

        return (format.ToString(), values);

        void AddText()
        {
            var decoded = verbatim ? text.ToString() : Character.DecodeString( new TextSpan( text.ToString() ) ).ToString();

            format.Append( decoded!.Replace( "{", "{{" ).Replace( "}", "}}" ) );
            text.Clear();
        }

        void AddHole()
        {
            var hole = new ParseResult<Expression>();

            if ( !expression.Parse( context, ref hole ) || hole.Value.Type == typeof( void ) )
                throw context.FindMistake( "A hole in an interpolated string needs a value." );

            format.Append( '{' ).Append( values.Count );
            values.Add( hole.Value );

            context.SkipWhiteSpace();

            if ( cursor.Current is ',' or ':' )
            {
                var at = cursor.Offset;
                var begin = format.Length;

                while ( !cursor.Eof && cursor.Current != '}' && cursor.Current != quote )
                {
                    format.Append( cursor.Current );
                    cursor.Advance();
                }

                var options = format.ToString( begin, format.Length - begin );
                var width = options.Split( ':' )[0];

                // .NET would leave this one out

                if ( options.Length > width.Length + 1 && !HasFormats( hole.Value.Type ) )
                    throw new SyntaxException( $"A '{hole.Value.Type}' has no format. A brace in the text is written twice.", cursor, at + width.Length );

                if ( options.Length > width.Length + 1 && !IsFormat( hole.Value.Type, options[(width.Length + 1)..] ) )
                    throw new SyntaxException( $"A '{hole.Value.Type}' has no format '{options[(width.Length + 1)..]}'.", cursor, at + width.Length + 1 );

                if ( width.Length > 0 && !int.TryParse( width[1..], NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out _ ) )
                    throw new SyntaxException( "The width of a value in a string has to be a number.", cursor, at );
            }

            if ( cursor.Eof || cursor.Current != '}' )
                throw new SyntaxException( "A hole in an interpolated string has no closing '}'.", cursor );

            format.Append( '}' );
            cursor.Advance();
        }
    }

    // Text, a bool and a list have no formats. An object or a type of the host can hold a value that has.

    private static bool HasFormats( Type type )
    {
        type = Nullable.GetUnderlyingType( type ) ?? type;

        if ( type == typeof( Version ) ) // it takes any format, and leaves it out
            return false;

        if ( typeof( IFormattable ).IsAssignableFrom( type ) || type == typeof( object ) || type.IsInterface )
            return true;

        return !type.IsSealed && (type.IsAbstract || !IsOfDotNet( type ));
    }

    private static bool IsOfDotNet( Type type ) => type.Assembly == typeof( int ).Assembly || type.Assembly.GetName().Name!.StartsWith( "System.", StringComparison.Ordinal );

    // The types of .NET refuse a format that they don't have, whatever the value is. Another type can
    // have its own formats, so that one is tried when the script runs.

    private static bool IsFormat( Type type, string format )
    {
        type = Nullable.GetUnderlyingType( type ) ?? type;

        if ( !type.IsEnum && (!type.IsValueType || !IsOfDotNet( type )) )
            return true;

        if ( Activator.CreateInstance( type ) is not IFormattable value )
            return true;

        // "N1000000" would make a text of that length. The number has no more than nine digits.

        if ( format.Length > 3 && char.IsLetter( format[0] ) && format[1..].All( char.IsDigit ) )
        {
            if ( format[1..].TrimStart( '0' ).Length > 9 )
                return false;

            format = format[..2];
        }

        try
        {
            _ = value.ToString( format, CultureInfo.InvariantCulture );
            return true;
        }
        catch ( FormatException )
        {
            return false;
        }
    }
}
