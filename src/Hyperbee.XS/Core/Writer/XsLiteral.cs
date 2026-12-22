using System.Globalization;
using System.Linq.Expressions;
using System.Text;

namespace Hyperbee.XS.Core.Writer;

// Writes a constant so that the parser reads back the same value and the same type.
internal static class XsLiteral
{
    public static int Precedence( ConstantExpression node )
    {
        var text = ToText( node.Value, out var cast );

        if ( cast )
            return XsPrecedence.Cast;

        return text.StartsWith( '-' ) ? XsPrecedence.Unary : XsPrecedence.Primary;
    }

    public static string ToText( object value ) => ToText( value, out _ );

    private static string ToText( object value, out bool cast )
    {
        cast = value is byte or sbyte or short or ushort or uint or ulong ||
            value is Enum && !Enum.IsDefined( value.GetType(), value );

        return value switch
        {
            null => "null",
            bool boolean => boolean ? "true" : "false",
            char character => $"'{Escape( character, '\'' )}'",
            string text => Quote( text ),

            // The parser reads the sign on its own, and the digits alone are out of range.
            int.MinValue => "int.MinValue",
            long.MinValue => "long.MinValue",

            int number => number.ToString( CultureInfo.InvariantCulture ),
            long number => number.ToString( CultureInfo.InvariantCulture ) + "L",

            float.NaN => "float.NaN",
            float.PositiveInfinity => "float.PositiveInfinity",
            float.NegativeInfinity => "float.NegativeInfinity",
            float number => number.ToString( "R", CultureInfo.InvariantCulture ) + "F",

            double.NaN => "double.NaN",
            double.PositiveInfinity => "double.PositiveInfinity",
            double.NegativeInfinity => "double.NegativeInfinity",
            double number => number.ToString( "R", CultureInfo.InvariantCulture ) + "D",

            decimal number => number.ToString( CultureInfo.InvariantCulture ) + "M",

            // These types have no literal of their own.
            byte number => $"{number} as byte",
            sbyte number => number < 0 ? $"({number}) as sbyte" : $"{number} as sbyte",
            short number => number < 0 ? $"({number}) as short" : $"{number} as short",
            ushort number => $"{number} as ushort",
            uint number => $"{number}L as uint",
            ulong number => number <= long.MaxValue ? $"{number}L as ulong" : $"({unchecked((long) number)}L) as ulong",

            Enum member => EnumText( member ),
            DateTime date => DateTimeText( date ),
            DateTimeOffset date => $"new DateTimeOffset( {DateTimeArguments( date.DateTime )}, {TimeSpanText( date.Offset )} )",
            TimeSpan time => TimeSpanText( time ),
            IFormattable date when date.GetType().FullName == "System.DateOnly" => DateOnlyText( date ),
            IFormattable time when time.GetType().FullName == "System.TimeOnly" => TimeOnlyText( time ),

            _ => Convert.ToString( value, CultureInfo.InvariantCulture )
        };
    }

    private static string EnumText( Enum value )
    {
        var type = value.GetType();
        var name = Enum.GetName( type, value );

        if ( name != null )
            return $"{type.Name}.{name}";

        // Combined flags have no name of their own, and "|" is not defined for an enum.
        var number = ToText( Convert.ChangeType( value, Enum.GetUnderlyingType( type ), CultureInfo.InvariantCulture ) );

        return number.StartsWith( '-' ) ? $"({number}) as {type.Name}" : $"{number} as {type.Name}";
    }

    private static string DateTimeText( DateTime date )
    {
        if ( date.Kind != DateTimeKind.Unspecified )
            return $"new DateTime( {DateTimeArguments( date )}, DateTimeKind.{date.Kind} )";

        return date.TimeOfDay == TimeSpan.Zero
            ? $"new DateTime( {date.Year}, {date.Month}, {date.Day} )"
            : $"new DateTime( {DateTimeArguments( date )} )";
    }

    // Ticks keep a fraction of a second exactly. Without one, the parts are easier to read.
    private static string DateTimeArguments( DateTime date )
    {
        return date.Ticks % TimeSpan.TicksPerSecond == 0
            ? $"{date.Year}, {date.Month}, {date.Day}, {date.Hour}, {date.Minute}, {date.Second}"
            : $"{date.Ticks}L";
    }

    // netstandard2.1 has no DateOnly or TimeOnly, but can be given one on a newer runtime. Both
    // have a fixed text form, which the types it does have can read.
    private static string DateOnlyText( IFormattable value )
    {
        var date = DateTime.ParseExact( value.ToString( "O", CultureInfo.InvariantCulture ), "yyyy-MM-dd", CultureInfo.InvariantCulture );

        return $"new DateOnly( {date.Year}, {date.Month}, {date.Day} )";
    }

    private static string TimeOnlyText( IFormattable value )
    {
        var time = TimeSpan.Parse( value.ToString( "O", CultureInfo.InvariantCulture ), CultureInfo.InvariantCulture );

        return time.Ticks % TimeSpan.TicksPerSecond == 0
            ? $"new TimeOnly( {time.Hours}, {time.Minutes}, {time.Seconds} )"
            : $"new TimeOnly( {time.Ticks}L )";
    }

    private static string TimeSpanText( TimeSpan time )
    {
        if ( time == TimeSpan.MinValue )
            return "TimeSpan.MinValue"; // its ticks have no literal

        return time.Ticks % TimeSpan.TicksPerSecond == 0
            ? $"new TimeSpan( {time.Ticks / TimeSpan.TicksPerHour}, {time.Minutes}, {time.Seconds} )"
            : $"new TimeSpan( {time.Ticks}L )";
    }

    private static string Quote( string text )
    {
        // A raw string cannot be empty or hold a quote, and the parser reads escapes in it.
        if ( text.Length > 0 && !text.Any( character => character is '"' or '\\' || char.IsControl( character ) ) )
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
            _ when char.IsControl( character ) => $"\\u{(int) character:x4}",
            _ => character.ToString()
        };
    }
}
