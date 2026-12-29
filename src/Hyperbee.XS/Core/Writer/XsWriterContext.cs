using System.Linq.Expressions;

namespace Hyperbee.XS.Core.Writer;

public class XsWriterContext
{
    internal readonly Dictionary<ParameterExpression, string> Parameters = [];

    internal readonly StringWriter ExpressionOutput;

    internal int IndentDepth = 0;
    public bool SkipTerminated = false;
    public bool ForceBlock = false;

    // The expression that stands as a statement, where an "if" isn't written as "a ? b : c"
    internal Expression Statement;

    // Whether something uses the value of what is written now, as "x = " does with that of an "if"
    internal bool IsUsed;

    // Where the last statement ends in the text, when that is with a '}', or 0
    internal int BodyEnd;

    internal string Indention => Config.Indentation;

    internal IXsWriter[] ExtensionWriters => Config.Writers;

    internal XsVisitor Visitor { get; init; }
    internal XsVisitorConfig Config { get; init; }

    internal XsWriterContext( StringWriter output = null, XsVisitorConfig config = null )
    {
        ExpressionOutput = output ?? new();
        Config = config ?? new();
        Visitor = new XsVisitor( this );
    }

    public static void WriteTo( Expression expression, StringWriter output, XsVisitorConfig config = null )
    {
        var context = new XsWriterContext( output, config );

        var writer = context.GetWriter();

        if ( expression is BlockExpression block && !XsWriter.IsPatternSwitch( block ) )
        {
            // The directives of a script come before anything else

            var directives = block.Expressions.TakeWhile( statement => statement is DirectiveExpression ).Count();

            foreach ( var directive in block.Expressions.Take( directives ) )
                writer.WriteStatement( directive );

            writer.WriteDeclarations( block.Variables, block.Expressions );

            foreach ( var e in block.Expressions.Skip( directives ) )
            {
                writer.WriteStatement( e );
            }
        }
        else
        {
            writer.WriteStatement( expression );
        }

        // if ( a ) { 1; } else { 2; } has a value when it is last, and this script has none

        if ( expression.Type == typeof( void ) )
            writer.WriteNoValue( expression );
    }

    public XsWriter GetWriter()
    {
        return new XsWriter( this, null );
    }
}
