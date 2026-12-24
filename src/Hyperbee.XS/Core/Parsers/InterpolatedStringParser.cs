using System.Linq.Expressions;
using System.Text;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static System.Linq.Expressions.Expression;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS.Core.Parsers;

// Reads $"{name,10:N2} left" as a call to String.Format. The holes are parsed as expressions, so
// a hole can hold a string of its own. $@"..." is a verbatim string with holes.

internal sealed class InterpolatedStringParser : Parser<Expression>, ISeekable
{
    // Parse reads "$" or "@". It skips no white space of its own.
    public bool CanSeek => true;
    public char[] ExpectedChars { get; } = ['$', '@'];
    public bool SkipWhitespace => false;

    private readonly Parser<Expression> _expression;

    public InterpolatedStringParser( Parser<Expression> expression )
    {
        _expression = expression;
        Name = "InterpolatedString";
    }

    public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        var prefix = cursor.Span.StartsWith( "$\"" ) ? 2 : cursor.Span.StartsWith( "$@\"" ) || cursor.Span.StartsWith( "@$\"" ) ? 3 : 0;

        if ( prefix == 0 )
        {
            context.ExitParser( this );
            return false;
        }

        cursor.Advance( prefix );

        var verbatim = prefix == 3;
        var format = new StringBuilder();
        var text = new StringBuilder();
        var values = new List<Expression>();

        while ( true )
        {
            if ( cursor.Eof )
                throw new SyntaxException( "The string has no closing quote.", cursor );

            var current = cursor.Current;

            if ( current == '"' )
            {
                cursor.Advance();

                if ( !verbatim || cursor.Eof || cursor.Current != '"' )
                    break;

                text.Append( '"' );
                cursor.Advance();
                continue;
            }

            if ( current == '\\' && !verbatim )
            {
                text.Append( current );
                cursor.Advance();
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

        // Without a hole there is nothing to format
        Expression value = values.Count == 0
            ? Constant( string.Format( format.ToString() ) )
            : Call( FormatMethod, Constant( format.ToString() ), NewArrayInit( typeof( object ), values ) );

        result.Set( start.Offset, cursor.Offset, value );
        context.ExitParser( this );
        return true;

        void AddText()
        {
            var decoded = verbatim ? text.ToString() : Character.DecodeString( new TextSpan( text.ToString() ) ).ToString();

            format.Append( decoded!.Replace( "{", "{{" ).Replace( "}", "}}" ) );
            text.Clear();
        }

        void AddHole()
        {
            var hole = new ParseResult<Expression>();

            if ( !_expression.Parse( context, ref hole ) || hole.Value.Type == typeof( void ) )
                throw new SyntaxException( "A hole in an interpolated string needs a value.", cursor );

            format.Append( '{' ).Append( values.Count );
            values.Add( hole.Value.Type.IsValueType ? Convert( hole.Value, typeof( object ) ) : hole.Value );

            context.SkipWhiteSpace();

            if ( cursor.Current is ',' or ':' )
            {
                while ( !cursor.Eof && cursor.Current is not ('}' or '"') )
                {
                    format.Append( cursor.Current );
                    cursor.Advance();
                }
            }

            if ( cursor.Eof || cursor.Current != '}' )
                throw new SyntaxException( "A hole in an interpolated string has no closing '}'.", cursor );

            format.Append( '}' );
            cursor.Advance();
        }
    }

    private static readonly System.Reflection.MethodInfo FormatMethod =
        typeof( string ).GetMethod( nameof( string.Format ), [typeof( string ), typeof( object[] )] )!;
}

public static partial class XsParsers
{
    internal static Parser<Expression> InterpolatedString( Parser<Expression> expression ) =>
        SkipWhiteSpace( new InterpolatedStringParser( expression ) );
}
