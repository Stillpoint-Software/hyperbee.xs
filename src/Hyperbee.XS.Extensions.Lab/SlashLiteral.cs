using System.Linq.Expressions;
using System.Text;

namespace Hyperbee.Xs.Extensions.Lab;

// Writes the "::/pattern/" that ends a regex or a json expression.
internal static class SlashLiteral
{
    public static string ToText( Expression pattern )
    {
        if ( pattern is not ConstantExpression { Value: string text } )
            throw new NotSupportedException( "XS has no text form for a pattern that is not a constant string." );

        var builder = new StringBuilder( "::/" );

        // The parser reads escapes between the slashes.
        foreach ( var character in text )
        {
            if ( character == '\\' )
                builder.Append( "\\\\" );
            else if ( character == '/' || char.IsControl( character ) )
                builder.Append( $"\\u{(int) character:x4}" );
            else
                builder.Append( character );
        }

        return builder.Append( '/' ).ToString();
    }
}
