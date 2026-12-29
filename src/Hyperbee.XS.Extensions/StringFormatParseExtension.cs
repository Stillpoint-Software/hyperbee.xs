using System.Collections.ObjectModel;
using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions;

public class StringFormatParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Literal;

    public string Key => null;

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        return SkipWhiteSpace( new BacktickStringParser( binder.ExpressionParser ) );
    }

    public bool CanWrite( Expression node )
    {
        return node is StringFormatExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not StringFormatExpression stringFormatExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.StringFormat", true, false );

        var variables = new ReadOnlyCollection<Expression>( [.. stringFormatExpression.Arguments] );

        writer.WriteExpression( stringFormatExpression.Format );

        if ( variables.Count > 0 )
            writer.WriteParamExpressions( variables );
        else
            writer.Write( ",\nnew Expression[0]" );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not StringFormatExpression stringFormatExpression )
            return;

        using var writer = context.GetWriter();

        if ( stringFormatExpression.Format is not ConstantExpression { Value: string format } )
            throw new NotSupportedException( "XS has no text form for a format that is not a constant." );

        writer.Write( "`" );
        WriteFormat( writer, format, stringFormatExpression.Arguments );
        writer.Write( "`" );
    }

    private static void WriteFormat( XsWriter writer, string format, IReadOnlyList<Expression> values )
    {
        // Without values the text is not a format, so its braces are text

        if ( values.Count == 0 )
            format = format.Replace( "{", "{{" ).Replace( "}", "}}" );

        for ( var i = 0; i < format.Length; i++ )
        {
            var current = format[i];

            if ( current is not ('{' or '}') )
            {
                writer.Write( Escape( current ) );
            }
            else if ( i + 1 < format.Length && format[i + 1] == current )
            {
                writer.Write( new string( current, 2 ) );
                i++;
            }
            else
            {
                var end = current == '{' ? format.IndexOf( '}', i ) : -1;
                var item = end < 0 ? "" : format.Substring( i + 1, end - i - 1 );
                var digits = item.TakeWhile( char.IsDigit ).Count();

                if ( !int.TryParse( item[..digits], out var index ) || index >= values.Count )
                    throw new NotSupportedException( $"XS has no text form for the format \"{format}\"." );

                // "{{" would be text
                writer.Write( values[index] is BlockExpression ? "{ " : "{" );
                writer.WriteExpression( values[index] );
                writer.Write( item[digits..] );
                writer.Write( "}" );
                i = end;
            }
        }
    }

    private static string Escape( char character ) => character switch
    {
        '`' => "\\`",
        '\\' => "\\\\",
        '\n' => "\\n",
        '\r' => "\\r",
        '\t' => "\\t",
        _ when char.IsControl( character ) => $"\\u{(int) character:x4}",
        _ => character.ToString()
    };
}

internal sealed class BacktickStringParser( Parser<Expression> expression ) : Parser<Expression>
{
    public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
    {
        context.EnterParser( this );

        var start = context.Scanner.Cursor.Offset;

        if ( !context.Scanner.ReadChar( '`' ) )
        {
            context.ExitParser( this );
            return false;
        }

        var (format, values) = FormatText.Read( context, expression, '`' );

        // Without a value, the text is used as it is
        if ( values.Count == 0 )
            format = string.Format( format );

        result.Set( start, context.Scanner.Cursor.Offset, ExpressionExtensions.StringFormat( Constant( format ), [.. values.Select( SpanItems.ToText )] ) );

        context.ExitParser( this );
        return true;
    }
}
