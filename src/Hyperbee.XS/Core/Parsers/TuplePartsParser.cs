using System.Linq.Expressions;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

/// <summary>
/// The new variables that a tuple is taken apart into: var ( a, b ), or ( int a, var b ).
/// </summary>
public sealed class TupleParts
{
    private readonly XsParser.TupleTarget _target;

    internal TupleParts( XsParser.TupleTarget target ) => _target = target;

    /// <summary>
    /// Takes a value apart, and adds the new variables to the current scope.
    /// </summary>
    /// <param name="value">A tuple, or a value with a Deconstruct method.</param>
    /// <param name="variables">The new variables, which the caller declares in a block.</param>
    public Expression TakeApart( Expression value, out IReadOnlyList<ParameterExpression> variables )
    {
        var declared = new List<ParameterExpression>();
        variables = declared;
        return _target.Assign( value, declared );
    }
}

internal sealed class TuplePartsParser : Parser<TupleParts>, ISeekable
{
    // Parse skips white space, then reads "var" or "(".
    public bool CanSeek => true;
    public char[] ExpectedChars { get; } = ['v', '('];
    public bool SkipWhitespace => true;

    public TuplePartsParser() => Name = "TupleParts";

    public override bool Parse( ParseContext context, ref ParseResult<TupleParts> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;
        var reader = new XsParser.TupleTargetReader( null );

        context.SkipWhiteSpace();

        XsParser.TupleTarget target = null;

        if ( cursor.Current == '(' )
            target = SourceText.TrySkipTuple( cursor.Span, out _ ) ? reader.Read( context ) : null;
        else if ( IdentifierReader.TryRead( cursor, out var word ) && word.SequenceEqual( "var" ) )
            target = reader.TryReadNames( context );

        if ( target != null )
            result.Set( start.Offset, cursor.Offset, new TupleParts( target ) );
        else
            cursor.ResetPosition( start );

        context.ExitParser( this );
        return target != null;
    }
}

public static partial class XsParsers
{
    /// <summary>
    /// Reads the new variables that a tuple is taken apart into, such as "var ( a, b )".
    /// </summary>
    public static Parser<TupleParts> TupleParts()
    {
        return new TuplePartsParser();
    }
}
