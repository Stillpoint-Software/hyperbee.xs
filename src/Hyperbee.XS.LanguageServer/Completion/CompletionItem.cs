namespace Hyperbee.XS.LanguageServer.Completion;

// The numbers are those of the Language Server Protocol

internal enum CompletionKind
{
    Method = 2,
    Function = 3,
    Field = 5,
    Variable = 6,
    Class = 7,
    Interface = 8,
    Namespace = 9,
    Property = 10,
    Enum = 13,
    Keyword = 14,
    EnumMember = 20,
    Constant = 21,
    Struct = 22,
    Parameter = 25
}

/// <summary>
/// A name to write at the caret. Those with a lower <paramref name="Rank"/> come first.
/// </summary>
internal sealed record CompletionItem( string Name, CompletionKind Kind, string Detail, int Rank )
{
    /// <summary>
    /// What is written, when that is more than the name.
    /// </summary>
    public string Text { get; init; } = Name;
}

/// <summary>
/// The names to choose from. When <paramref name="IsIncomplete"/> is true, more of them come when more is typed.
/// </summary>
internal sealed record CompletionList( IReadOnlyList<CompletionItem> Items, bool IsIncomplete = false )
{
    public static CompletionList Empty { get; } = new( [] );
}
