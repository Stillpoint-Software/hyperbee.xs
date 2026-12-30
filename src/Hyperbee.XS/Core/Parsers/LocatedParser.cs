using System.Linq.Expressions;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// Reads what another parser reads, and keeps where it starts, for an error that is found later.

internal sealed class LocatedParser<T>( Parser<T> parser ) : Parser<(T Value, int Offset)>, ISeekable
{
    public bool CanSeek => SeekHints.Of( parser ).CanSeek;
    public char[] ExpectedChars => SeekHints.Of( parser ).ExpectedChars;
    public bool SkipWhitespace => SeekHints.Of( parser ).SkipWhitespace;

    public override bool Parse( ParseContext context, ref ParseResult<(T Value, int Offset)> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        var offset = cursor.Offset;
        var inner = new ParseResult<T>();
        var isMatch = parser.Parse( context, ref inner );

        if ( isMatch )
            result.Set( offset, cursor.Offset, (inner.Value, offset) );
        else
            cursor.ResetPosition( start );

        context.ExitParser( this );
        return isMatch;
    }
}

public static partial class XsParsers
{
    /// <summary>
    /// Reads what a parser reads, and gives where it starts too. An extension that finds a mistake in it later
    /// can show the mistake there, with <see cref="SyntaxException(string, Cursor, int, Exception)"/>.
    /// </summary>
    public static Parser<(T Value, int Offset)> Located<T>( Parser<T> parser ) => new LocatedParser<T>( parser );

    /// <summary>
    /// Reads an expression that is true or false, such as the condition of a loop.
    /// </summary>
    public static Parser<Expression> Condition( Parser<Expression> expression ) =>
        Located( expression ).Then( static ( ctx, located ) => ToCondition( ctx, located.Value, located.Offset ) );

    /// <summary>
    /// Reads an expression that has a value, unlike a call to a method that returns nothing.
    /// </summary>
    public static Parser<Expression> Value( Parser<Expression> expression ) =>
        Located( expression ).Then( static ( ctx, located ) => RequireValue( ctx, located.Value, located.Offset ) );

    internal static Expression RequireValue( ParseContext context, Expression value, int offset ) =>
        value.Type != typeof( void )
            ? value
            : throw new SyntaxException( "A value is needed here, but this has none.", context.Scanner.Cursor, offset );

    /// <summary>
    /// Refuses a value that takes its type from where it stands, such as <c>x => x</c>, where nothing gives it one.
    /// </summary>
    public static Expression RequireType( Expression value )
    {
        TargetTypedExpression.ThrowIfNoTarget( value );
        return value;
    }

    /// <summary>
    /// Converts a value where the language does it on its own, such as an <c>int</c> to a <c>long</c>.
    /// </summary>
    public static bool TryConvert( Expression value, Type type, out Expression converted ) =>
        ImplicitConversion.TryConvert( value, type, out converted ) || ImplicitConversion.TryConvertInSteps( value, type, out converted );

    internal static Expression ToCondition( ParseContext context, Expression value, int offset )
    {
        TargetTypedExpression.ThrowIfNoTarget( value );

        return ImplicitConversion.TryConvert( value, typeof( bool ), out var condition )
            ? condition
            : throw context.FindMissing() ?? new SyntaxException( $"A condition needs a 'bool', but this is a '{value.Type}'.{(value.NodeType == ExpressionType.Assign ? " Did you mean '=='?" : "")}", context.Scanner.Cursor, offset );
    }
}
