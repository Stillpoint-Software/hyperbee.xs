namespace Hyperbee.XS.Core;

/// <summary>
/// The functions between two braces, in one case of a switch, or outside all of them.
/// </summary>
internal sealed class FunctionGroup( int start )
{
    public int Start => start;
    public int End { get; set; } = int.MaxValue;
    public List<int> Offsets { get; } = [];
}

// Finds the functions of a script before it is parsed, because a function can be called above its
// declaration. Only their places are found here. The parser reads them.

internal sealed class FunctionTable
{
    private readonly List<FunctionGroup> _groups = [];

    private readonly HashSet<int> _misplaced = [];

    public bool IsEmpty => _groups.Count == 0 && _misplaced.Count == 0;

    /// <summary>
    /// Whether a function is the whole body of an if or a loop, where nothing could call it.
    /// </summary>
    public bool IsMisplaced( int offset ) => _misplaced.Contains( offset );

    /// <summary>
    /// The innermost group with functions around a place, or null.
    /// </summary>
    public FunctionGroup FindGroup( int offset )
    {
        FunctionGroup found = null;

        foreach ( var group in _groups )
        {
            if ( group.Start < offset && offset < group.End && (found == null || group.Start > found.Start) )
                found = group;
        }

        return found;
    }

    public FunctionTable( ReadOnlySpan<char> text, IReadOnlyCollection<string> keywords )
    {
        var open = new Stack<(char Bracket, FunctionGroup Group)>();
        var group = new FunctionGroup( -1 );
        var isStart = true; // of a statement
        var isBody = false; // of an if or a loop
        var at = 0;

        while ( at < text.Length )
        {
            if ( SourceText.SkipSpace( text, ref at ) )
                continue;

            if ( isStart && group != null )
            {
                if ( IsWord( text, at, "case" ) || IsDefaultCase( text, at ) )
                {
                    Close( group, at );
                    group = new FunctionGroup( at );
                }
                else if ( IsFunction( text, at, keywords ) )
                    group.Offsets.Add( at );
            }
            else if ( isBody && IsFunction( text, at, keywords ) )
            {
                _misplaced.Add( at );
            }

            isStart = false;
            isBody = IsWord( text, at, "else" );

            if ( SourceText.SkipString( text, ref at ) || SourceText.SkipIdentifier( text, ref at ) )
                continue;

            switch ( text[at] )
            {
                case '(' or '[':
                    open.Push( (text[at], group) );
                    group = null;
                    break;

                case '{':
                    open.Push( ('{', group) );
                    group = new FunctionGroup( at );
                    isStart = true;
                    break;

                case ')' or ']' or '}' when open.Count > 0:
                    Close( group, at );
                    group = open.Pop().Group;
                    isStart = text[at] == '}';
                    isBody = text[at] == ')';
                    break;

                case ';' or ':':
                    isStart = true;
                    break;
            }

            at++;
        }

        Close( group, int.MaxValue );

        while ( open.TryPop( out var outer ) )
            Close( outer.Group, int.MaxValue );
    }

    private void Close( FunctionGroup group, int end )
    {
        if ( group == null || group.Offsets.Count == 0 )
            return;

        group.End = end;
        _groups.Add( group );
    }

    private static bool IsWord( ReadOnlySpan<char> text, int at, string word )
    {
        var end = at;
        return SourceText.SkipIdentifier( text, ref end ) && text[at..end].SequenceEqual( word );
    }

    // default: and not default( int )

    private static bool IsDefaultCase( ReadOnlySpan<char> text, int at )
    {
        if ( !IsWord( text, at, "default" ) )
            return false;

        at += "default".Length;
        SourceText.SkipSpace( text, ref at );
        return at < text.Length && text[at] == ':';
    }

    // int F( ... ) { or int F( ... ) =>

    private static bool IsFunction( ReadOnlySpan<char> text, int at, IReadOnlyCollection<string> keywords )
    {
        var end = at;

        if ( SourceText.SkipIdentifier( text, ref end ) && keywords.Contains( text[at..end].ToString() ) )
            return false;

        end = at;

        if ( !SourceText.SkipType( text, ref end ) )
            return false;

        var name = end;

        if ( !SourceText.SkipIdentifier( text, ref end ) || keywords.Contains( text[name..end].ToString() ) )
            return false;

        SourceText.SkipSpace( text, ref end );
        SourceText.SkipTypeParameters( text, ref end );

        if ( end >= text.Length || text[end] != '(' )
            return false;

        SourceText.TrySkipTuple( text[end..], out var length );
        end += length;

        return length > 0 && end < text.Length && (text[end] == '{' || text[end..].StartsWith( "=>" ));
    }
}
