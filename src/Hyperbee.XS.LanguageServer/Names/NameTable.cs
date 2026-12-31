using Hyperbee.XS.Core;

namespace Hyperbee.XS.LanguageServer.Names;

/// <summary>
/// The names of a script, and what stopped the parser before it had them all.
/// </summary>
internal sealed record NameTable( IReadOnlyList<ScriptName> Names, Exception? Error );
