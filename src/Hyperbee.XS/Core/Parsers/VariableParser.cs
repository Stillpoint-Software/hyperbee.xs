using System.Linq.Expressions;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

internal class VariableParser : Parser<Expression>, ISeekable
{
    // Parse skips white space, then IdentifierReader.TryRead, which needs an
    // identifier start char.
    public bool CanSeek => true;
    public char[] ExpectedChars => SeekHints.IdentifierStart;
    public bool SkipWhitespace => true;

    public VariableParser()
    {
        Name = "Variable";
    }

    public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
    {
        context.EnterParser( this );

        var scanner = context.Scanner;
        var cursor = scanner.Cursor;

        var start = cursor.Position;
        context.SkipWhiteSpace();

        if ( IdentifierReader.TryRead( cursor, out var identifier ) )
        {
            var (scope, _) = context;
            var variables = scope.Variables;

            if ( variables.TryGetValue( identifier.ToString(), out var variable ) )
            {
                XsParser.AddUse( scope, variable, cursor.Offset - identifier.Length );
                (context as XsContext)?.Names?.Use( cursor.Offset - identifier.Length, variable.Name, variable );
                XsParser.ThrowIfKept( context, variable, cursor.Offset - identifier.Length );
                result.Set( start.Offset, cursor.Position.Offset, variable );
                context.ExitParser( this );
                return true;
            }
        }

        cursor.ResetPosition( start );
        context.ExitParser( this );
        return false;
    }
}

public static partial class XsParsers
{
    public static Parser<Expression> Variable()
    {
        return new VariableParser();
    }

    /// <summary>
    /// Converts a value as <c>( T ) value</c> does in a script.
    /// </summary>
    public static Expression Cast( Expression value, Type type ) => XsParser.CastValue( type, value );
}

