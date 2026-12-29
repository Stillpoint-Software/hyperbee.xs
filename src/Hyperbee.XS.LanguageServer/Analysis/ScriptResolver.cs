using System.Linq.Expressions;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.LanguageServer.Analysis;

/// <summary>
/// Finds types and members for the parser, and watches for the name that stands for the caret. That
/// shows what the parser knows at that place, also inside a lambda whose parameters have no types.
/// </summary>
internal sealed class ScriptResolver : TypeResolver
{
    public ScriptResolver( ReferenceManager references ) : base( references )
    {
        RegisterExtensionMethods( references.Assemblies );
    }

    public CaretWatch? Watch { get; set; }

    public override Type ResolveType( string typeName )
    {
        if ( Watch == null || !typeName.EndsWith( CaretWatch.Name, StringComparison.Ordinal ) )
            return base.ResolveType( typeName );

        Watch.AddScope();
        return null!; // there is no such type
    }

    public override Expression RewriteMemberExpression( Expression targetExpression, string name, IReadOnlyList<Type> typeArgs, IReadOnlyList<Expression> args )
    {
        if ( name == CaretWatch.Name )
            Watch?.AddTarget( targetExpression );

        return base.RewriteMemberExpression( targetExpression, name, typeArgs, args );
    }
}

/// <summary>
/// What the parser knew when it came to the caret.
/// </summary>
internal sealed class CaretWatch( ParseScope scope )
{
    /// <summary>
    /// The name that takes the place of the word at the caret.
    /// </summary>
    public const string Name = "__xs_caret";

    /// <summary>
    /// The value or the type before the dot at the caret.
    /// </summary>
    public Expression? Target { get; private set; }

    /// <summary>
    /// The variables that can be used at the caret, or null when the parser did not get there.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, ParameterExpression>>? Variables { get; private set; }

    /// <summary>
    /// The functions among the variables.
    /// </summary>
    public IReadOnlyDictionary<ParameterExpression, LocalFunction> Functions { get; private set; } = new Dictionary<ParameterExpression, LocalFunction>();

    public void AddTarget( Expression target ) => Target ??= target;

    // The parser can read a place more than once, and know less the first time

    public void AddScope()
    {
        var variables = scope.Variables.EnumerateItems().ToArray();

        if ( Variables != null && variables.Length < Variables.Count )
            return;

        Variables = variables;

        var functions = new Dictionary<ParameterExpression, LocalFunction>();

        for ( var frame = scope.Frame; frame != null; frame = frame.Parent )
        {
            foreach ( var function in frame.DeclaredFunctions.Values )
                functions[function.Variable] = function;
        }

        Functions = functions;
    }
}
