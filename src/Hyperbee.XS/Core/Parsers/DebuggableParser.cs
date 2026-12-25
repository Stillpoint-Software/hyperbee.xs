using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.Collections;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core.Parsers;

/// <summary>
/// Records where a statement starts, and puts a call to the debugger before the statement
/// when the debugger breaks on statements.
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

        if ( xsContext.Debugger.BreakMode == BreakMode.Statements && !isSameLine )
        {
            var rest = result.Value as RestOfBlockExpression;
            var debugBreak = XsParsersHelper.DebugBreak( xsContext, position, rest?.Variables ?? [] );

            result.Set( result.Start, result.End, rest != null ? rest.After( debugBreak ) : Block( debugBreak, result.Value ) );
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
    private static readonly MethodInfo StopsAtMethod = typeof( XsDebugger ).GetMethod( nameof( XsDebugger.StopsAt ) );
    private static readonly MethodInfo AddMethod;
    private static readonly ConstructorInfo Constructor;

    static XsParsersHelper()
    {
        // The (name, BindingFlags, Type[]) overload is .NET 8; netstandard2.1 has only
        // the five-argument form, so pass a null binder and no parameter modifiers.
#if NETSTANDARD
        AddMethod = typeof( Dictionary<string, object> ).GetMethod( "Add", BindingFlags.Instance | BindingFlags.Public, null, [typeof( string ), typeof( object )], null );
#else
        AddMethod = typeof( Dictionary<string, object> ).GetMethod( "Add", BindingFlags.Instance | BindingFlags.Public, [typeof( string ), typeof( object )] );
#endif
        Constructor = typeof( Dictionary<string, object> ).GetConstructor( Type.EmptyTypes )!;
    }

    /// <summary>
    /// Creates the call that offers the debugger a break at a position in the script.
    /// </summary>
    public static Expression DebugBreak( XsContext context, TextPosition position ) => DebugBreak( context, position, [] );

    internal static Expression DebugBreak( XsContext context, TextPosition position, IReadOnlyCollection<ParameterExpression> except )
    {
        var tryBreak = context.Debugger.TryBreak;

        var target = Constant( context.Debugger );

        var line = Constant( position.Line );
        var column = Constant( position.Column );

        return AndAlso(
            Call( target, StopsAtMethod, line, column ),
            Call(
                target,
                tryBreak.Method,
                line,
                column,
                CaptureVariables( context.Scope.Variables, except ),
                Constant( BufferHelper.GetLine( context.Scanner.Buffer, position.Offset ).ToString() )
            )
        );
    }

    public static Expression CaptureVariables( LinkedDictionary<string, ParameterExpression> variables ) => CaptureVariables( variables, [] );

    private static Expression CaptureVariables( LinkedDictionary<string, ParameterExpression> variables, IReadOnlyCollection<ParameterExpression> except )
    {
        // Only the nearest variable of each name

        return ListInit(
            New( Constructor ),
            variables.EnumerateItems( LinkedNode.Single, item => !except.Contains( item.Value ) ).Select(
                kvp => ElementInit(
                    AddMethod,
                    Constant( kvp.Key ),
                    Convert( kvp.Value, typeof( object ) )
                )
            )
        );
    }
}
