using System.Globalization;
using System.Text;

namespace Hyperbee.XS.Core.Writer;

// Writes a constant so that C# reads back the same value and the same type.
internal static class CSharpLiteral
{
    public static string ToText( object value, Func<Type, string> typeName )
    {
        return value switch
        {
            null => "null",
            bool boolean => boolean ? "true" : "false",
            char character => $"'{Escape( character, '\'' )}'",
            string text => Quote( text ),

            int number => number.ToString( CultureInfo.InvariantCulture ),
            uint number => $"{number}U",
            long number => number.ToString( CultureInfo.InvariantCulture ) + "L",
            ulong number => $"{number}UL",

            // These types have no suffix of their own.
            byte number => $"(byte) {number}",
            sbyte number => $"(sbyte) {number.ToString( CultureInfo.InvariantCulture )}",
            short number => $"(short) {number.ToString( CultureInfo.InvariantCulture )}",
            ushort number => $"(ushort) {number}",
            IntPtr number => $"new IntPtr( {number.ToInt64().ToString( CultureInfo.InvariantCulture )}L )",
            UIntPtr number => $"new UIntPtr( {number.ToUInt64()}UL )",

            float.NaN => "float.NaN",
            float.PositiveInfinity => "float.PositiveInfinity",
            float.NegativeInfinity => "float.NegativeInfinity",
            float number => number.ToString( "R", CultureInfo.InvariantCulture ) + "F",

            double.NaN => "double.NaN",
            double.PositiveInfinity => "double.PositiveInfinity",
            double.NegativeInfinity => "double.NegativeInfinity",
            double number => number.ToString( "R", CultureInfo.InvariantCulture ) + "D",

            decimal number => number.ToString( CultureInfo.InvariantCulture ) + "M",

            Enum member => EnumText( member, typeName ),
            Guid guid => $"new Guid( \"{guid}\" )",

            // Dates and times read the same in both languages. Any other object has no text form.
            _ => XsLiteral.ToText( value )
        };
    }

    private static string EnumText( Enum value, Func<Type, string> typeName )
    {
        var type = value.GetType();
        var name = Enum.GetName( type, value );

        if ( name != null )
            return $"{typeName( type )}.{(Keywords.IsKeyword( name ) ? "@" : string.Empty)}{name}";

        var number = ToText( Convert.ChangeType( value, Enum.GetUnderlyingType( type ), CultureInfo.InvariantCulture ), typeName );

        return $"({typeName( type )}) ({number})";
    }

    public static string Quote( string text )
    {
        // A raw string cannot be empty, and one on a single line cannot hold a line break.
        if ( text.Length > 0 && !text.Any( character => character == '"' || MustEscape( character ) ) )
            return $""""
                    """{text}"""
                    """";

        var builder = new StringBuilder( "\"" );

        foreach ( var character in text )
            builder.Append( Escape( character, '"' ) );

        return builder.Append( '"' ).ToString();
    }

    private static string Escape( char character, char quote )
    {
        return character switch
        {
            '\\' => "\\\\",
            '\n' => "\\n",
            '\r' => "\\r",
            '\t' => "\\t",
            '\0' => "\\0",
            _ when character == quote => $"\\{quote}",
            _ when MustEscape( character ) => $"\\u{(int) character:x4}",
            _ => character.ToString()
        };
    }

    // Half of a surrogate pair is not text by itself, so a file would not keep it.
    private static bool MustEscape( char character ) =>
        char.GetUnicodeCategory( character ) is UnicodeCategory.Control
            or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.Surrogate;
}
