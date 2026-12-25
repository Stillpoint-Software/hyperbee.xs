using System.Globalization;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS.Core.Parsers;

// Reads a number the way C# writes one: 12, 1_000, 0xFF, 0b101, 1.5, .5, 1e3, and any of them with
// a suffix. "N", for an int, is XS's own. A "-" is an operator, and there is no "+" operator, so a
// "+" right before the digits belongs to the number.

internal sealed class NumberLiteralParser : Parser<object>, ISeekable
{
    // Parse reads a sign, a digit, or a point with a digit after it. It skips no white space of its own.
    public bool CanSeek => true;
    public char[] ExpectedChars { get; } = "0123456789.+".ToCharArray();
    public bool SkipWhitespace => false;

    public NumberLiteralParser()
    {
        Name = "Number";
    }

    public override bool Parse( ParseContext context, ref ParseResult<object> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;
        var text = cursor.Span;
        var signed = text.Length > 0 && text[0] == '+';
        var size = Read( signed ? text[1..] : text, out var value );

        if ( size > 0 )
        {
            cursor.AdvanceNoNewLines( signed ? size + 1 : size );
            result.Set( start.Offset, cursor.Offset, value );
            context.ExitParser( this );
            return true;
        }

        context.ExitParser( this );
        return false;
    }

    private static int Read( ReadOnlySpan<char> text, out object value )
    {
        value = null;

        if ( text.Length > 2 && text[0] == '0' && text[1] is ('x' or 'X' or 'b' or 'B') )
        {
            var isHex = text[1] is 'x' or 'X';
            var end = Digits( text, 2, isHex ? 16 : 2 );

            if ( end == 2 || text[end - 1] == '_' )
                return 0;

            ulong bits = 0;

            foreach ( var digit in text[2..end] )
            {
                if ( digit == '_' )
                    continue;

                if ( bits > ulong.MaxValue >> (isHex ? 4 : 1) )
                    throw TooLarge( text[..end] );

                bits = bits * (isHex ? 16u : 2u) + (uint) System.Convert.ToInt32( digit.ToString(), 16 );
            }

            var suffix = Suffix( text, end );
            value = Integer( bits, text.Slice( end, suffix ), text[..end] );

            return Finish( text, end + suffix, value );
        }

        var size = Digits( text, 0, 10 );
        var isReal = false;

        if ( size + 1 < text.Length && text[size] == '.' && IsAsciiDigit( text[size + 1] ) )
        {
            isReal = true;
            size = Digits( text, size + 1, 10 );
        }

        if ( size == 0 )
            return 0;

        if ( size < text.Length && text[size] is ('e' or 'E') )
        {
            var exponent = size + 1;

            if ( exponent < text.Length && text[exponent] is ('+' or '-') )
                exponent++;

            if ( exponent < text.Length && IsAsciiDigit( text[exponent] ) )
            {
                isReal = true;
                size = Digits( text, exponent, 10 );
            }
        }

        if ( text[size - 1] == '_' )
            return 0;

        var digits = text[..size].ToString().Replace( "_", "" );
        var suffixSize = Suffix( text, size );
        var kind = text.Slice( size, suffixSize );
        var last = size + suffixSize;

        value = kind.ToString().ToUpperInvariant() switch
        {
            "F" => float.Parse( digits, NumberStyles.Float, CultureInfo.InvariantCulture ) is var single && !float.IsInfinity( single ) ? single : throw TooLarge( digits ),
            "D" => Real( digits ),
            "M" => decimal.TryParse( digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var money ) ? money : throw TooLarge( digits ),
            "" when isReal => Real( digits ),
            _ when isReal => null,
            _ when ulong.TryParse( digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) => Integer( number, kind, digits ),
            _ => throw TooLarge( digits )
        };

        return Finish( text, last, value );
    }

    private static double Real( string digits ) =>
        double.Parse( digits, NumberStyles.Float, CultureInfo.InvariantCulture ) is var number && !double.IsInfinity( number ) ? number : throw TooLarge( digits );

    // 5days is not a number
    private static int Finish( ReadOnlySpan<char> text, int end, object value ) =>
        value == null || end < text.Length && Character.IsIdentifierPart( text[end] ) ? 0 : end;

    private static int Digits( ReadOnlySpan<char> text, int start, int numberBase )
    {
        var end = start;

        while ( end < text.Length && (IsDigit( text[end] ) || end > start && text[end] == '_') )
            end++;

        return end;

        bool IsDigit( char character ) => numberBase switch
        {
            16 => IsAsciiHexDigit( character ),
            2 => character is '0' or '1',
            _ => IsAsciiDigit( character )
        };
    }

    private static int Suffix( ReadOnlySpan<char> text, int start )
    {
        var end = start;

        while ( end < text.Length && IsAsciiLetter( text[end] ) )
            end++;

        return end - start;
    }

    // Without a suffix, an integer has the first of these types that holds it

    private static object Integer( ulong number, ReadOnlySpan<char> suffix, ReadOnlySpan<char> text )
    {
        return suffix.ToString().ToUpperInvariant() switch
        {
            "" => number switch
            {
                <= int.MaxValue => (int) number,
                <= uint.MaxValue => (uint) number,
                <= long.MaxValue => (long) number,
                _ => number
            },
            "N" => number <= int.MaxValue ? (int) number : throw TooLarge( text ),
            "L" => number <= long.MaxValue ? (object) (long) number : number,
            "U" => number <= uint.MaxValue ? (object) (uint) number : number,
            "UL" or "LU" => number,
            _ => null
        };
    }

    private static bool IsAsciiDigit( char character ) => character is >= '0' and <= '9';

    private static bool IsAsciiHexDigit( char character ) => character is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';

    private static bool IsAsciiLetter( char character ) => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    private static SyntaxException TooLarge( ReadOnlySpan<char> text ) => new( $"The number {text.ToString()} is too large." );
}

public static partial class XsParsers
{
    internal static Parser<object> NumberLiteral() => SkipWhiteSpace( new NumberLiteralParser().WithScriptErrors() );
}
