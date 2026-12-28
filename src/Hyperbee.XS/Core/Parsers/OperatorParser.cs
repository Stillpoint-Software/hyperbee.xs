using System.Linq.Expressions;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// Reads "a op b op c", and shows a mistake at the operator that it belongs to. Otherwise it does
// what LeftAssociative and RightAssociative of Parlot do.

internal sealed class OperatorParser<T> : Parser<T>, ISeekable
{
    private readonly Parser<T> _operand;
    private readonly Parser<T> _right; // what comes after an operator
    private readonly Parser<(string Text, Func<T, T, T> Combine)> _operator; // a choice, so that the grammar analyzer sees the operators
    private readonly bool _isRight;
    private readonly bool _showTarget; // of an assignment, instead of the operator

    private (bool CanSeek, char[] ExpectedChars, bool SkipWhitespace) _hints;

    public bool CanSeek => Hints.CanSeek;
    public char[] ExpectedChars => Hints.ExpectedChars;
    public bool SkipWhitespace => Hints.SkipWhitespace;

    // Each level of operators asks the one below it more than once, so without a cache the twelve
    // levels take seconds. Only a true answer is kept, because a deferred parser can come later.

    private (bool CanSeek, char[] ExpectedChars, bool SkipWhitespace) Hints => _hints.CanSeek ? _hints : _hints = SeekHints.Of( _operand );

    public OperatorParser( Parser<T> operand, Parser<T> right, (Parser<string> Text, Func<T, T, T> Combine)[] operators, bool isRight, bool showTarget )
    {
        _operand = operand;
        _right = right;
        _isRight = isRight;
        _showTarget = showTarget;
        _operator = Parlot.Fluent.Parsers.OneOf( [.. operators.Select( pair => pair.Text.Then( text => (text, pair.Combine) ) )] );
    }

    public override bool Parse( ParseContext context, ref ParseResult<T> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var first = cursor.Offset;

        if ( !_operand.Parse( context, ref result ) )
        {
            context.ExitParser( this );
            return false;
        }

        var start = result.Start;
        var value = result.Value;
        Stack<(T Left, int Offset, (string Text, Func<T, T, T> Combine) Operator)> waiting = null;

        while ( true )
        {
            var end = cursor.Position;
            var found = new ParseResult<(string Text, Func<T, T, T> Combine)>();

            if ( context.IsAfterTerminator() || !_operator.Parse( context, ref found ) )
                break;

            var offset = _showTarget ? SkipSpace( cursor.Buffer, first ) : cursor.Offset - found.Value.Text.Length;
            var right = new ParseResult<T>();
            first = cursor.Offset;

            var isStep = IsStep( cursor.Buffer, cursor.Offset, found.Value.Text );

            if ( isStep && StartsStatement( context, end ) || !_right.Parse( context, ref right ) )
            {
                if ( context is XsContext xs && xs.Missing.End < cursor.Offset )
                    xs.Missing = (isStep ? XsParser.InvalidStepMessage : $"The operator '{found.Value.Text}' needs a value after it.", cursor.Offset - found.Value.Text.Length, cursor.Offset);

                cursor.ResetPosition( end );
                break;
            }

            if ( _isRight )
            {
                (waiting ??= []).Push( (value, offset, found.Value) );
                value = right.Value;
            }
            else
            {
                value = Combine( context, found.Value, value, right.Value, offset );
            }
        }

        while ( waiting is { Count: > 0 } )
        {
            var (left, offset, found) = waiting.Pop();
            value = Combine( context, found, left, value, offset );
        }

        result.Set( start, cursor.Offset, value );
        context.ExitParser( this );
        return true;
    }

    // "5++" reads as 5 + with a "+" after it

    private static bool IsStep( string text, int offset, string found ) => found is "+" or "-" && offset < text.Length && text[offset] == found[0];

    // "5--3" and "5++3" are 5 - -3 and 5 + +3. Any other "++" is a step, and so is the "--" of the statement
    // after an if.

    private static bool StartsStatement( ParseContext context, TextPosition end )
    {
        var cursor = context.Scanner.Cursor;
        var operand = cursor.Position;

        if ( cursor.Current == '+' && !(NumberLiteralParser.IsAsciiDigit( cursor.PeekNext() ) || cursor.PeekNext() == '.') )
            return true;

        cursor.ResetPosition( end );
        var isAfterBody = context.IsAfterBody();
        cursor.ResetPosition( operand );

        return isAfterBody;
    }

    private static T Combine( ParseContext context, (string Text, Func<T, T, T> Combine) found, T left, T right, int offset )
    {
        try
        {
            var result = found.Combine( left, right );

            if ( left is Expression a && right is Expression b )
                XsParser.WarnAboutOperator( context, found.Text, a, b, offset );

            return result;
        }
        catch ( Exception exception ) when ( exception is not SyntaxException && ScriptError.IsMistake( exception ) && left is Expression first && right is Expression second )
        {
            var mistake = (first as TargetTypedExpression ?? second as TargetTypedExpression)?.NoTarget()
                ?? new InvalidOperationException( ScriptError.OfOperator( found.Text, first, second ) );

            throw ScriptError.At( context, offset, mistake );
        }
        catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
        {
            throw ScriptError.At( context, offset, exception );
        }
    }

    private static int SkipSpace( string text, int offset )
    {
        while ( offset < text.Length && char.IsWhiteSpace( text[offset] ) )
            offset++;

        return offset;
    }
}

public static partial class XsParsers
{
    internal static Parser<T> LeftOperators<T>( this Parser<T> operand, params (Parser<string> Text, Func<T, T, T> Combine)[] operators ) =>
        new OperatorParser<T>( operand, operand, operators, isRight: false, showTarget: false );

    internal static Parser<T> LeftOperators<T>( this Parser<T> operand, Parser<T> right, params (Parser<string> Text, Func<T, T, T> Combine)[] operators ) =>
        new OperatorParser<T>( operand, right, operators, isRight: false, showTarget: false );

    internal static Parser<T> RightOperators<T>( this Parser<T> operand, params (Parser<string> Text, Func<T, T, T> Combine)[] operators ) =>
        new OperatorParser<T>( operand, operand, operators, isRight: true, showTarget: false );

    internal static Parser<T> Assignments<T>( this Parser<T> operand, params (Parser<string> Text, Func<T, T, T> Combine)[] operators ) =>
        new OperatorParser<T>( operand, operand, operators, isRight: true, showTarget: true );
}
