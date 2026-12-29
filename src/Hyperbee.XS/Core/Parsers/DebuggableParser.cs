using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.Collections;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core.Parsers;

/// <summary>
/// Records where a statement starts, and lets the debugger stop before the statement.
/// </summary>
public sealed class DebuggableParser : Parser<Expression>, ISeekable
{
    private readonly Parser<Expression> _parser;

    public bool CanSeek => SeekHints.Of( _parser ).CanSeek;
    public char[] ExpectedChars => SeekHints.Of( _parser ).ExpectedChars;
    public bool SkipWhitespace => SeekHints.Of( _parser ).SkipWhitespace;

    public DebuggableParser( Parser<Expression> parser )
    {
        _parser = parser ?? throw new ArgumentNullException( nameof( parser ) );
        Name = parser.Name;
    }

    public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
    {
        if ( context is not XsContext xsContext )
            throw new InvalidOperationException( $"Context must be of type {nameof( XsContext )}." );

        if ( xsContext.Debugger == null )
            return _parser.Parse( context, ref result );

        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        // The statement starts after any white space and comments, which would otherwise
        // be skipped by the parser below, leaving the end of the statement before this one.
        context.SkipWhiteSpace();
        var position = cursor.Position;

        xsContext.StatementPosition = position;

        var outer = xsContext.OuterStatement;
        xsContext.OuterStatement = position;

        var isMatch = _parser.Parse( context, ref result );
        xsContext.OuterStatement = outer;

        if ( !isMatch )
        {
            cursor.ResetPosition( start );
            context.ExitParser( this );
            return false;
        }

        // The block of "try {" is on a line where the debugger just stopped

        var isSameLine = outer.Line == position.Line && cursor.Buffer[position.Offset] == '{';

        if ( !isSameLine )
        {
            xsContext.Debugger.Locations?.Add( new DebugLocation( xsContext.ScriptName, position.Line, position.Column ) );

            var rest = result.Value as RestOfBlockExpression;
            var debugBreak = XsParsersHelper.DebugBreak( xsContext, position, BreakMode.Statements, rest?.Variables ?? [] );

            result.Set( result.Start, result.End, rest != null ? rest.After( debugBreak ) : XsParsersHelper.WithStop( debugBreak, result.Value ) );
        }

        context.ExitParser( this );
        return true;
    }
}

public static partial class XsParsers
{
    public static Parser<Expression> Debuggable( this Parser<Expression> parser )
    {
        return new DebuggableParser( parser );
    }
}

public static class XsParsersHelper
{
    private static readonly MethodInfo StopsMethod = typeof( StopPoint ).GetMethod( nameof( StopPoint.Stops ) );
    private static readonly MethodInfo StopMethod = typeof( StopPoint ).GetMethod( nameof( StopPoint.Stop ) );
    private static readonly MethodInfo AddMethod = typeof( Dictionary<string, object> ).GetMethod( nameof( Dictionary<string, object>.Add ) );
    private static readonly MethodInfo ContainsMethod = typeof( HashSet<string> ).GetMethod( nameof( HashSet<string>.Contains ) );
    private static readonly PropertyInfo Item = typeof( Dictionary<string, object> ).GetProperty( "Item" );
    private static readonly ConstructorInfo Constructor = typeof( Dictionary<string, object> ).GetConstructor( Type.EmptyTypes )!;

    /// <summary>
    /// Creates the call that offers the debugger a break at a position in the script, as <c>debug()</c> does.
    /// </summary>
    public static Expression DebugBreak( XsContext context, TextPosition position ) => DebugBreak( context, position, null );

    /// <inheritdoc cref="DebugBreak(XsContext, TextPosition)"/>
    /// <param name="context">The context of the parse.</param>
    /// <param name="position">Where the script stops.</param>
    /// <param name="condition">What has to be true for a stop, or null. It is read only where the debugger would stop.</param>
    public static Expression DebugBreak( XsContext context, TextPosition position, Expression condition ) =>
        DebugBreak( context, position, BreakMode.Call, [], condition );

    // if ( point.Stops() ) { var changed = point.Stop( values ); if ( changed != null ) { x = (int) values[ "x" ]; } }

    internal static ConditionalExpression DebugBreak( XsContext context, TextPosition position, BreakMode mode, IReadOnlyCollection<ParameterExpression> except, Expression condition = null )
    {
        var variables = Nearest( context.Scope.Variables, except );
        var sourceLine = BufferHelper.GetLine( context.Scanner.Buffer, position.Offset ).ToString();
        var point = Constant( new StopPoint( context.Debugger, mode, context.ScriptName, position.Line, position.Column, sourceLine, variables ) );

        var values = Variable( typeof( Dictionary<string, object> ), "values" );
        var changed = Variable( typeof( HashSet<string> ), "changed" );

        var assignments = variables
            .Where( item => !XsParser.IsConstantVariable( item.Value ) && !ParseScope.IsReadOnly( item.Value ) )
            .Select( item => (Expression) IfThen(
                Call( changed, ContainsMethod, Constant( item.Key ) ),
                Assign( item.Value, Convert( Property( values, Item, Constant( item.Key ) ), item.Value.Type ) ) ) )
            .ToArray();

        var stops = (Expression) Call( point, StopsMethod );

        var stop = assignments.Length == 0
            ? Block( typeof( void ), Call( point, StopMethod, Capture( variables ) ) )
            : Block(
                typeof( void ),
                [values, changed],
                Assign( values, Capture( variables ) ),
                Assign( changed, Call( point, StopMethod, values ) ),
                IfThen( ReferenceNotEqual( changed, Constant( null, changed.Type ) ), Block( typeof( void ), assignments ) ) );

        return IfThen( condition == null ? stops : AndAlso( stops, condition ), stop );
    }

    // Puts a stop before a statement. A script that stops at a debug() does not stop again in it.

    internal static Expression WithStop( ConditionalExpression stop, Expression statement ) =>
        statement is ConditionalExpression node && IsStop( node, out _ )
            ? IfThenElse( stop.Test, stop.IfTrue, statement )
            : Block( stop, statement );

    // Whether this is a stop, and the condition that debug( condition ) gives it, or null

    internal static bool IsStop( ConditionalExpression node, out Expression condition )
    {
        var (stops, own) = node.Test is BinaryExpression { NodeType: ExpressionType.AndAlso } both ? (both.Left, both.Right) : (node.Test, null);

        condition = own;
        return stops is MethodCallExpression { Method: var method } && method == StopsMethod;
    }

    // The statement that a stop was put before

    internal static Expression WithoutStop( Expression statement ) =>
        statement is BlockExpression { Expressions: [ConditionalExpression { Test: MethodCallExpression { Method: var method } }, var inner] } && method == StopsMethod
            ? inner
            : statement;

    // The stop that was put before a statement, or null

    internal static Expression StopOf( Expression statement ) =>
        statement is BlockExpression { Expressions: [ConditionalExpression stop, _] } && IsStop( stop, out _ ) ? stop : null;

    public static Expression CaptureVariables( LinkedDictionary<string, ParameterExpression> variables ) => Capture( Nearest( variables, [] ) );

    // Only the nearest variable of each name, and none that can't be an object, such as a span

    private static Dictionary<string, ParameterExpression> Nearest( LinkedDictionary<string, ParameterExpression> variables, IReadOnlyCollection<ParameterExpression> except ) =>
        variables.EnumerateItems( LinkedNode.Single, item => !item.Value.Type.IsByRefLike && !except.Contains( item.Value ) ).ToDictionary( item => item.Key, item => item.Value );

    private static Expression Capture( Dictionary<string, ParameterExpression> variables )
    {
        if ( variables.Count == 0 )
            return New( Constructor );

        return ListInit(
            New( Constructor ),
            variables.Select( item => ElementInit( AddMethod, Constant( item.Key ), Convert( item.Value, typeof( object ) ) ) )
        );
    }
}
