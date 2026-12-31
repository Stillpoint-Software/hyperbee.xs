using Hyperbee.XS.Core;

namespace Hyperbee.XS.LanguageServer.Names;

/// <summary>
/// The names of a script, and what stopped the parser before it had them all.
/// </summary>
internal sealed record NameTable( IReadOnlyList<ScriptName> Names, Exception? Error )
{
    /// <summary>
    /// The name at a place, or right before it.
    /// </summary>
    public ScriptName? Find( int offset ) =>
        Names.LastOrDefault( name => name.Offset <= offset && name.Offset + name.Name.Length >= offset );

    /// <summary>
    /// Where the script declares the name at a place, or null when it doesn't.
    /// </summary>
    public ScriptName? FindDeclaration( int offset ) =>
        Find( offset ) is { Declaration: >= 0 } name ? Names.FirstOrDefault( other => other.Offset == name.Declaration ) : null;
}
