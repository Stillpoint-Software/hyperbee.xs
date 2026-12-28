using System.Linq.Expressions;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// A statement ends with a ';', unless the whole statement is a form that ends with its own body, as
// in "if ( a ) { ... }". BodyParser notes where such a form starts and ends, and TerminationParser
// compares that with the statement. In "var b = if ( a ) { ... }" the form is only a part, so the
// ';' is needed.

/// <summary>
/// Notes a block, or a keyword form that ends with its body.
/// </summary>
internal sealed class BodyParser : Parser<Expression>, ISeekable
{
    private readonly Parser<Expression> _parser;

    public bool CanSeek => SeekHints.Of( _parser ).CanSeek;
    public char[] ExpectedChars => SeekHints.Of( _parser ).ExpectedChars;
    public bool SkipWhitespace => SeekHints.Of( _parser ).SkipWhitespace;

    public BodyParser( Parser<Expression> parser )
    {
        _parser = parser ?? throw new ArgumentNullException( nameof( parser ) );
        Name = parser.Name;
    }

    public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var position = cursor.Position;

        context.SkipWhiteSpace();
        var start = cursor.Offset;

        if ( !_parser.Parse( context, ref result ) )
        {
            cursor.ResetPosition( position );
            context.ExitParser( this );
            return false;
        }

        // A body is a block, or a statement that has its own ';'. "do" ends with its test, and
        // "typeof" with its type.

        if ( context is XsContext { RequireTermination: false } xsContext && LastChar( cursor.Buffer, start, xsContext.ExpressionEnd.Offset ) is '}' or ';' )
            xsContext.Body = (start, SkippedOffset( context ));

        context.ExitParser( this );
        return true;
    }

    internal static char LastChar( string buffer, int start, int end )
    {
        while ( end > start && char.IsWhiteSpace( buffer[end - 1] ) )
            end--;

        return end > start ? buffer[end - 1] : default;
    }

    private static int SkippedOffset( ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var position = cursor.Position;

        context.SkipWhiteSpace();
        var offset = cursor.Offset;

        cursor.ResetPosition( position );
        return offset;
    }
}

/// <summary>
/// Reads the ';' that ends a statement.
/// </summary>
internal sealed class TerminationParser<T> : Parser<T>, ISeekable
{
    private readonly Parser<T> _parser;

    public bool CanSeek => SeekHints.Of( _parser ).CanSeek;
    public char[] ExpectedChars => SeekHints.Of( _parser ).ExpectedChars;
    public bool SkipWhitespace => SeekHints.Of( _parser ).SkipWhitespace;

    public TerminationParser( Parser<T> parser )
    {
        _parser = parser ?? throw new ArgumentNullException( nameof( parser ) );
        Name = "Termination";
    }

    public override bool Parse( ParseContext context, ref ParseResult<T> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var position = cursor.Position;

        context.SkipWhiteSpace();
        var start = cursor.Position;

        var xsContext = context as XsContext;
        var outer = xsContext?.StatementStart ?? -1;

        if ( xsContext != null )
            xsContext.StatementStart = start.Offset;

        var parsed = _parser.Parse( context, ref result );

        if ( xsContext != null )
            xsContext.StatementStart = outer;

        if ( !parsed )
        {
            cursor.ResetPosition( position );
            context.ExitParser( this );
            return false;
        }

        var end = xsContext?.ExpressionEnd ?? cursor.Position;

        context.SkipWhiteSpace();

        if ( cursor.Current == ';' )
        {
            while ( cursor.Current == ';' )
            {
                cursor.Advance();
                end = cursor.Position;
                context.SkipWhiteSpace();
            }

            if ( xsContext != null )
                xsContext.Terminator = (end.Offset, cursor.Offset);

            cursor.ResetPosition( end );
        }
        else if ( xsContext?.Body == (start.Offset, cursor.Offset) || BodyParser.LastChar( cursor.Buffer, start.Offset, end.Offset ) == ';' )
        {
            // In "x = if ( a ) 1; else 2;" the last branch has read the ';' already
            cursor.ResetPosition( end );
        }
        else
        {
            // Point at the end of the statement, not at the start of the next one

            var last = end.Offset;

            while ( last > start.Offset && char.IsWhiteSpace( cursor.Buffer[last - 1] ) )
                last--;

            cursor.ResetPosition( start );

            while ( cursor.Offset < last )
                cursor.Advance();

            throw context.FindMistake( XsParser.InvalidTerminationMessage );
        }

        context.ExitParser( this );
        return true;
    }
}

public static partial class XsParsers
{
    /// <summary>
    /// True after a ';' that is the end of a body, as in "if ( a ) b = 1; -b;". An operator there starts the next
    /// statement.
    /// </summary>
    internal static bool IsAfterTerminator( this ParseContext context ) =>
        context is XsContext xsContext && context.Scanner.Cursor.Offset is var offset && offset >= xsContext.Terminator.Start && offset <= xsContext.Terminator.End;

    /// <summary>
    /// True after a statement that ends with its own body. A "(" or "[" there starts the next one,
    /// as in "if ( a ) { ... } ( b, c ) = d;".
    /// </summary>
    internal static bool IsAfterBody( this ParseContext context )
    {
        if ( context.IsAfterTerminator() )
            return true;

        if ( context is not XsContext { StatementStart: >= 0 } xsContext || xsContext.Body.Start != xsContext.StatementStart )
            return false;

        var cursor = context.Scanner.Cursor;
        var position = cursor.Position;

        context.SkipWhiteSpace();
        var offset = cursor.Offset;

        cursor.ResetPosition( position );
        return offset == xsContext.Body.End;
    }

    /// <summary>
    /// Says whether an expression needs a ';' when it is a statement. A keyword that ends with a
    /// '}' needs none, unless its parser says so here.
    /// </summary>
    public static Parser<T> RequireTermination<T>( this Parser<T> parser, bool require )
    {
        return parser.When( ( context, _ ) =>
        {
            var xsContext = (XsContext) context;
            xsContext.RequireTermination = require;
            return true;
        } );
    }

    public static Parser<T> WithTermination<T>( this Parser<T> parser ) => new TerminationParser<T>( parser );

    internal static Parser<Expression> WithBody( this Parser<Expression> parser ) => new BodyParser( parser );
}
