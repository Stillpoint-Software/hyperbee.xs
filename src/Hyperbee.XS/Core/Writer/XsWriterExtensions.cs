using System.Globalization;
using System.Linq.Expressions;

namespace Hyperbee.XS.Core.Writer;

public static class XsWriterExtensions
{
    public static string ToXS( this Expression expression, XsVisitorConfig config = null )
    {
        using var output = new StringWriter( CultureInfo.CurrentCulture );
        XsWriterContext.WriteTo( CompiledScript.Unwrap( expression ), output, config );
        return output.ToString();
    }

    public static void ToXS( this Expression expression, StringWriter output, XsVisitorConfig config = null )
    {
        XsWriterContext.WriteTo( CompiledScript.Unwrap( expression ), output, config );
    }
}
