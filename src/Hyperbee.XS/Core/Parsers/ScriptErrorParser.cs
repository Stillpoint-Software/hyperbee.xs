using System.Linq.Expressions;
using System.Reflection;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// Building an expression fails with a .NET error when its parts don't fit, such as a method that
// does not exist. That is a mistake in the script, so it is shown at the nearest place that is known.
// The error of .NET is about expression trees, so the script gets one about itself.

internal static class ScriptError
{
    public static bool IsMistake( Exception exception ) => exception switch
    {
        SyntaxException syntax => syntax.Buffer == null,
        ObjectDisposedException => false,
        ArgumentException or InvalidOperationException or AmbiguousMatchException => true,
        NotSupportedException or InvalidCastException or FormatException or OverflowException => true,
        _ => false
    };

    /// <summary>
    /// Builds an expression, and gives its error a text of its own.
    /// </summary>
    public static T Build<T>( Func<T> build, Func<string> message )
    {
        try
        {
            return build();
        }
        catch ( Exception exception ) when ( exception is not SyntaxException && IsMistake( exception ) )
        {
            throw new InvalidOperationException( message() );
        }
    }

    /// <summary>
    /// What is wrong with "left operator right".
    /// </summary>
    public static string OfOperator( string text, Expression left, Expression right )
    {
        if ( text is "as" or "as?" )
            return right is ConstantExpression { Value: Type type } ? OfConversion( left, type ) : $"'{text}' needs a type after it.";

        var isAssignment = text[^1] == '=' && text is not ("==" or "!=" or "<=" or ">=");

        if ( isAssignment && !CanAssign( left ) )
            return NoTarget;

        return text == "="
            ? right is ConstantExpression { Value: not null } constant && ImplicitConversion.IsNumber( left.Type ) && ImplicitConversion.IsNumber( right.Type ) && IsWhole( left.Type ) && IsWhole( right.Type )
                ? $"{constant.Value} doesn't fit in a '{left.Type}'."
                : $"A variable of type '{left.Type}' can't be set to {Name( right )}."
            : $"The operator '{text}' can't be used with {Name( left )} and {Name( right )}.";
    }

    private const string NoTarget = "Only a variable, an element of an array, or a property or field that can be written takes a new value.";

    public static string OfOperator( string text, Expression value ) => text is "++" or "--" && value is IndexExpression or MemberExpression && !CanAssign( value ) ? NoTarget : $"The operator '{text}' can't be used with {Name( value )}.";

    public static string OfConversion( Expression value, Type type ) => $"{Upper( Name( value ) )} can't be converted to '{type}'.";

    private static bool IsWhole( Type type ) => type != typeof( float ) && type != typeof( double ) && type != typeof( decimal ) && type != typeof( char );

    private static string Name( Expression value ) =>
        ImplicitConversion.IsNull( value ) ? "null"
        : value.Type == typeof( void ) ? "something without a value"
        : $"a value of type '{value.Type}'";

    private static string Upper( string text ) => char.ToUpperInvariant( text[0] ) + text[1..];

    private static bool CanAssign( Expression target ) => target switch
    {
        ParameterExpression => true,
        IndexExpression index => index.Indexer?.CanWrite != false,
        MemberExpression { Member: PropertyInfo property } => property.CanWrite,
        MemberExpression { Member: FieldInfo field } => !field.IsInitOnly && !field.IsLiteral,
        _ => false
    };

    public static SyntaxException At( ParseContext context, int offset, Exception exception )
    {
        var message = exception switch
        {
            SyntaxException syntax => syntax.Text,
            ArgumentException { ParamName: { } name } => exception.Message.Replace( $" (Parameter '{name}')", "" ),
            _ => exception.Message
        };

        return new SyntaxException( message, context.Scanner.Cursor, offset, exception is SyntaxException ? exception.InnerException : exception );
    }
}

internal sealed class ScriptErrorParser<T>( Parser<T> parser ) : Parser<T>, ISeekable
{
    public bool CanSeek => SeekHints.Of( parser ).CanSeek;
    public char[] ExpectedChars => SeekHints.Of( parser ).ExpectedChars;
    public bool SkipWhitespace => SeekHints.Of( parser ).SkipWhitespace;

    public override bool Parse( ParseContext context, ref ParseResult<T> result )
    {
        context.EnterParser( this );

        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        var offset = cursor.Offset;
        bool isMatch;

        try
        {
            isMatch = parser.Parse( context, ref result );
        }
        catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
        {
            throw ScriptError.At( context, offset, exception );
        }

        if ( !isMatch )
            cursor.ResetPosition( start );

        context.ExitParser( this );
        return isMatch;
    }
}

public static partial class XsParsers
{
    internal static Parser<T> WithScriptErrors<T>( this Parser<T> parser ) => new ScriptErrorParser<T>( parser );
}
