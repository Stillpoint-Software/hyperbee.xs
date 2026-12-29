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

        if ( context is XsContext { RequireTermination: false } xsContext && LastChar( cursor.Buffer, start, xsContext.ExpressionEnd.Offset ) is var last and ('}' or ';') )
        {
            xsContext.Body = (start, SkippedOffset( context ));

            // "return", "throw", "break" and others read their ';' themselves

            if ( last == ';' )
                xsContext.Terminator = (xsContext.ExpressionEnd.Offset, xsContext.Body.End);
        }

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
    /// True after a statement that ends with its own body. A "(", a "[" or an operator there starts the next one,
    /// as in "if ( a ) { ... } ( b, c ) = d;" and "if ( a ) { ... } -b;".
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
    /// Refuses an operator right after a statement that ends with a '}'. "{ 5; } - 2;" can be one statement or two,
    /// and nothing in the script says which one is meant.
    /// </summary>
    internal static void ThrowIfOperatorAfterBody( this ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var text = cursor.Buffer;

        if ( context.IsAfterTerminator() || BodyParser.LastChar( text, 0, cursor.Offset ) != '}' )
            return;

        var start = cursor.Offset;
        SourceText.SkipSpace( text, ref start );

        if ( FindOperator( context, text.AsSpan( start ) ) is { } found )
            throw new SyntaxException( $"Ambiguous statement: the '}}' can end it, but '{found}' needs a value before it. Put the whole statement in parentheses to use the value.", cursor, start );

        // "--x" and "++x" can only start a statement

        if ( start < text.Length && text[start] is '-' or '+' && (start + 1 == text.Length || text[start + 1] != text[start]) )
            throw new SyntaxException( $"Ambiguous statement: the '{text[start]}' can go on after the '}}', or start a new statement. Put the whole statement in parentheses for the first, or a ';' after the '}}' for the second.", cursor, start );
    }

    // The longest one first. A "-", "+", "!", "~", "++" or "--" can start a statement.

    private static readonly string[] OperatorsAfterValue =
    [
        ">>>=", "**=", "??=", "<<=", ">>=", ">>>", "**", "??", "<<", ">>", "<=", ">=", "==", "!=", "&&", "||", "+=", "-=", "*=", "/=", "%=", "^=", "&=", "|=", "..",
        "*", "/", "%", "<", ">", "&", "^", "|", "="
    ];

    private static string FindOperator( ParseContext context, ReadOnlySpan<char> text )
    {
        if ( text.StartsWith( "=>" ) )
            return null;

        foreach ( var symbol in OperatorsAfterValue )
        {
            if ( text.StartsWith( symbol ) )
                return symbol;
        }

        // A text has no sign, so this one was to join two values

        if ( text is ['+', ..] )
        {
            var operand = 1;
            SourceText.SkipSpace( text, ref operand );
            return operand < text.Length && text[operand..] is ['"' or '`', ..] or ['$' or '@', '"' or '$' or '@', ..] ? "+" : null;
        }

        // "? x" is an operator of XS that can start a statement, and "a ? b : c" is not

        if ( text is ['?', ..] )
            return HasColon( text[1..] ) ? "?" : null;

        var end = 0;

        if ( !SourceText.SkipIdentifier( text, ref end ) )
            return null;

        var word = text[..end].ToString();
        SourceText.SkipSpace( text, ref end );
        var next = end < text.Length ? text[end] : default;

        return word switch
        {
            "switch" or "with" when next == '{' => word,
            "is" or "as" when char.IsLetter( next ) || next is '(' or '?' or '>' or '<' or '[' or '{' or '"' || char.IsDigit( next ) =>
                context.Scope().Variables.TryGetValue( word, out _ ) ? null : word,
            _ => null
        };
    }

    private static bool HasColon( ReadOnlySpan<char> text )
    {
        var depth = 0;

        for ( var at = 0; at < text.Length; )
        {
            if ( SourceText.SkipString( text, ref at ) )
                continue;

            var current = text[at++];

            switch ( current )
            {
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}' when --depth < 0:
                case ';' when depth == 0:
                    return false;
                case ':' when at < text.Length && text[at] == ':':
                    at++;
                    break;
                case ':' when depth == 0:
                    return true;
            }
        }

        return false;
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
