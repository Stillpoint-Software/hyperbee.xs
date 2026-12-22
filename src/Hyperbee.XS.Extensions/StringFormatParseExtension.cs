using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Hyperbee.Expressions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Writer;
using Parlot;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions;

public class StringFormatParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Literal;

    public string Key => null;

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        return SkipWhiteSpace( new BacktickLiteral() )
            .Then<Expression>( static ( ctx, value ) =>
            {
                var (format, arguments) = StringFormatHelper.PrepareFormat(
                    value.ToString(),
                    ctx.Scope().Variables.EnumerateValues()
                );

                return ExpressionExtensions.StringFormat( format, arguments );

            } ).Named( "format" );
    }

    public bool CanWrite( Expression node )
    {
        return node is StringFormatExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not StringFormatExpression stringFormatExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.StringFormat", true, false );

        var variables = new ReadOnlyCollection<Expression>( [.. stringFormatExpression.Arguments] );

        writer.WriteExpression( stringFormatExpression.Format );

        if ( variables.Count > 0 )
            writer.WriteParamExpressions( variables );
        else
            writer.Write( ",\nnew Expression[0]" );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not StringFormatExpression stringFormatExpression )
            return;

        using var writer = context.GetWriter();

        writer.Write( "`" );
        writer.Write( StringFormatHelper.RevertFormat( stringFormatExpression.Format, stringFormatExpression.Arguments, writer.GetParameterName ) );
        writer.Write( "`" );
    }
}

internal class BacktickLiteral : Parser<TextSpan>
{
    public override bool Parse( ParseContext context, ref ParseResult<TextSpan> result )
    {
        context.EnterParser( this );

        var start = context.Scanner.Cursor.Offset;

        var success = UnsafeScannerHelper.ReadQuotedString( context.Scanner, '`' );

        var end = context.Scanner.Cursor.Offset;

        if ( success )
        {
            // Remove quotes
            var decoded = Character.DecodeString( new TextSpan( context.Scanner.Buffer, start + 1, end - start - 2 ) );
            result.Set( start, end, decoded );
        }

        context.ExitParser( this );
        return success;
    }

    public class UnsafeScannerHelper
    {
        // Parlot supports quoting strings with other characters. This reached
        // Scanner.ReadQuotedString( char, out ReadOnlySpan<char> ) through
        // [UnsafeAccessor], a .NET 8 runtime feature with no netstandard2.1
        // equivalent: an attribute shim would compile to an extern method with no
        // body and fail at run time. That overload is public in Parlot 1.3.6, so the
        // indirection is not needed on any target and a direct call replaces it.
        public static bool ReadQuotedString( Scanner scanner, char quoteChar )
        {
            return scanner.ReadQuotedString( quoteChar, out _ );
        }
    }
}

internal static partial class StringFormatHelper
{
    // [GeneratedRegex] is a .NET 7 source generator and emits nothing for
    // netstandard2.1, so that target falls back to one compiled Regex built once.
    // The pattern is identical, so matching behavior is the same; only the one-time
    // construction cost differs.
#if NETSTANDARD
    private static readonly Regex CompiledNamedPlaceholderRegex =
        new( @"\{(?<name>[a-zA-Z_][a-zA-Z0-9_]*)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant );

    private static Regex NamedPlaceholderRegex() => CompiledNamedPlaceholderRegex;
#else
    [GeneratedRegex( @"\{(?<name>[a-zA-Z_][a-zA-Z0-9_]*)\}" )]
    private static partial Regex NamedPlaceholderRegex();
#endif

    public static (Expression template, ParameterExpression[] usedParameters) PrepareFormat( string format, IEnumerable<ParameterExpression> parameters )
    {
        var keyParameters = parameters.ToDictionary( x => x.Name );
        var usedParameters = new List<ParameterExpression>();
        var indexMap = new Dictionary<string, int>();
        var indexCounter = 0;

        string updateFormat = NamedPlaceholderRegex().Replace( format, match =>
        {
            var name = match.Groups["name"].Value;

            if ( !keyParameters.TryGetValue( name, out var parameter ) )
                throw new ArgumentException( $"The placeholder '{name}' is not a valid variable.", nameof( parameters ) );

            if ( !indexMap.TryGetValue( name, out int index ) )
            {
                index = indexCounter++;
                indexMap[name] = index;
                usedParameters.Add( parameter );
            }

            return $"{{{index}}}";
        } );

        return (Constant( updateFormat ), [.. usedParameters]);
    }

    public static string RevertFormat( Expression format, IReadOnlyList<Expression> parameters, Func<ParameterExpression, string> getName )
    {
        var formatString = (string) ((ConstantExpression) format).Value;
        var args = parameters.OfType<ParameterExpression>().Select( getName ).ToArray();

        // convert a string from "Hello {name}" to "Hello {0}"
        for ( var i = 0; i < args.Length; i++ )
        {
            formatString = formatString.Replace( $"{{{i}}}", $"{{{args[i]}}}" );
        }

        return formatString;
    }
}
