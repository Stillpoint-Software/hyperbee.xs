using System.Linq.Expressions;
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

        var (format, values) = FormatText.Read( context, _expression, '"', verbatim: prefix == 3 );

        // Without a hole there is nothing to format
        Expression value = values.Count == 0
            ? Constant( string.Format( format ) )
            : Call( FormatMethod, Constant( format ), NewArrayInit( typeof( object ), values.Select( value => BoxValue( SpanItems.ToText( value ) ) ) ) );

        result.Set( start.Offset, cursor.Offset, value );
        context.ExitParser( this );
        return true;

        static Expression BoxValue( Expression value ) => value.Type.IsValueType ? Convert( value, typeof( object ) ) : value;
    }

    private static readonly System.Reflection.MethodInfo FormatMethod =
        typeof( string ).GetMethod( nameof( string.Format ), [typeof( string ), typeof( object[] )] )!;
}

public static partial class XsParsers
{
    internal static Parser<Expression> InterpolatedString( Parser<Expression> expression ) =>
        SkipWhiteSpace( new InterpolatedStringParser( expression ) );
}
