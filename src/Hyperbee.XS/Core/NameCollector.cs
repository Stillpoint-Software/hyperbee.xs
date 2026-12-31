using System.Linq.Expressions;

namespace Hyperbee.XS.Core;

/// <summary>
/// A place where a script writes the name of a variable, a function, a parameter or a label.
/// </summary>
/// <param name="Offset">Where the name starts.</param>
/// <param name="Name">The name.</param>
/// <param name="Declaration">Where the script declares it, or -1 for a name that the host gives.</param>
/// <param name="Kind">What the name is.</param>
internal sealed record ScriptName( int Offset, string Name, int Declaration, ScriptNameKind Kind );

internal enum ScriptNameKind
{
    Variable, // also a function or a parameter
    Label,
    Argument, // the b of F( b: 1 )
    TupleValue, // the x of ( x, 1 ), which gives the value its name too
    ObjectValue // the x of new { x }
}

/// <summary>
/// Gets the places of all names while a script is parsed.
/// </summary>
/// <remarks>
/// The parser can read a place more than once: it tries something else, or reads the body of a lambda
/// for each type that its parameters can have. A name is known by its place, so the last time counts.
/// </remarks>
internal sealed class NameCollector
{
    private readonly Dictionary<object, int> _declarations = []; // where each variable and label is declared
    private readonly Dictionary<int, (string Name, object Target, ScriptNameKind Kind)> _names = [];

    public void Declare( int offset, string name, object target, ScriptNameKind kind = ScriptNameKind.Variable )
    {
        _declarations[target] = offset;
        _names[offset] = (name, target, kind);
    }

    public void Use( int offset, string name, object target, ScriptNameKind kind = ScriptNameKind.Variable ) => _names[offset] = (name, target, kind);

    /// <summary>
    /// The b of <c>F( b: 1 )</c>, whose parameter is declared at the given place.
    /// </summary>
    public void UseArgument( int offset, string name, int declaration ) => _names[offset] = (name, declaration, ScriptNameKind.Argument);

    /// <summary>
    /// Says that a name that was just read gives its name to the value too.
    /// </summary>
    public void NameValue( int offset, ScriptNameKind kind )
    {
        if ( _names.TryGetValue( offset, out var known ) && known.Target is ParameterExpression )
            _names[offset] = known with { Kind = kind };
    }

    /// <summary>
    /// The names, in the order of the script. For a script with an error, these are the ones before it.
    /// </summary>
    public IReadOnlyList<ScriptName> GetNames() =>
        [.. _names.OrderBy( item => item.Key ).Select( item => new ScriptName( item.Key, item.Value.Name, FindDeclaration( item.Value.Target ), item.Value.Kind ) )];

    private int FindDeclaration( object target ) => target is int offset ? offset : _declarations.GetValueOrDefault( target, -1 );
}
