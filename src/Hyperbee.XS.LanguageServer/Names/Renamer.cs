using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Names;

/// <summary>
/// A new text for a part of the script.
/// </summary>
internal sealed record NameEdit( int Start, int End, string Text );

/// <summary>
/// The changes for a new name, or the reason why there are none.
/// </summary>
internal sealed record Renaming( IReadOnlyList<NameEdit> Edits, string? Refusal );

/// <summary>
/// Gives a name of a script another name. The changed script is read again: each name has to stand for
/// the same thing as before, or nothing changes.
/// </summary>
internal sealed class Renamer( XsConfig config, Func<string, NameTable> read )
{
    private const string NoName = "Only a variable, a function, a parameter or a label of the script can get another name.";

    /// <summary>
    /// Finds the name at a place, or says why it can't change.
    /// </summary>
    public (ScriptName? Name, string? Refusal) Find( string text, int offset )
    {
        var table = read( text );

        // With an error, the parser doesn't know all uses

        if ( table.Error != null )
            return (null, $"The script has an error, so not all uses of the name are known. {FirstLine( table.Error )}");

        return table.Find( offset ) switch
        {
            null => (null, NoName),
            { Declaration: < 0 } name => (null, $"'{name.Name}' comes from the host, and not from the script."),
            var name => (name, null)
        };
    }

    public Renaming Rename( string text, int offset, string newName )
    {
        var (name, refusal) = Find( text, offset );

        if ( name == null )
            return Refuse( refusal! );

        if ( name.Name == newName )
            return new Renaming( [], null );

        if ( !IsName( newName ) )
            return Refuse( $"'{newName}' can't be a name." );

        var before = read( text ).Names;
        var after = default( NameTable );

        // A value of a tuple takes the name of its variable. It only has to stay when the script uses it.

        foreach ( var keepsTupleNames in new[] { false, true } )
        {
            var edits = before.Where( other => other.Declaration == name.Declaration ).Select( other => ToEdit( other, newName, keepsTupleNames ) ).ToArray();

            after = read( Apply( text, edits ) );

            if ( after.Error == null && IsSame( before, after.Names, name.Declaration, newName, edits ) )
                return new Renaming( edits, null );
        }

        var known = before.FirstOrDefault( other => other.Name == newName );

        return Refuse( known != null
            ? $"The script already has the name '{newName}' in line {text.AsSpan( 0, known.Offset ).Count( '\n' ) + 1}, and one of the two would then stand for the other."
            : $"With the name '{newName}', the script would mean something else.{(after!.Error == null ? "" : " " + FirstLine( after.Error ))}" );
    }

    private static Renaming Refuse( string reason ) => new( [], reason );

    private static string FirstLine( Exception exception ) => exception.Message.Split( '\n' )[0].TrimEnd();

    private bool IsName( string text )
    {
        var end = 0;

        return SourceText.SkipIdentifier( text, ref end ) && end == text.Length && text is not ("_" or "true" or "false" or "null") &&
            !MissingNameParser.IsKeyword( config, text ) && !TypeResolver.Keywords.Contains( text );
    }

    // new { x } has a property x, and so does new { x = y }

    private static NameEdit ToEdit( ScriptName name, string newName, bool keepsTupleNames ) => new( name.Offset, name.Offset + name.Name.Length, name.Kind switch
    {
        ScriptNameKind.ObjectValue => $"{name.Name} = {newName}",
        ScriptNameKind.TupleValue when keepsTupleNames => $"{name.Name}: {newName}",
        _ => newName
    } );

    public static string Apply( string text, IEnumerable<NameEdit> edits )
    {
        foreach ( var edit in edits.OrderByDescending( edit => edit.Start ) )
            text = string.Concat( text.AsSpan( 0, edit.Start ), edit.Text, text.AsSpan( edit.End ) );

        return text;
    }

    // Whether each name is where it was, and is declared where it was

    private static bool IsSame( IReadOnlyList<ScriptName> before, IReadOnlyList<ScriptName> after, int declaration, string newName, NameEdit[] edits )
    {
        if ( before.Count != after.Count )
            return false;

        for ( var i = 0; i < before.Count; i++ )
        {
            var (old, other) = (before[i], after[i]);
            var isRenamed = old.Declaration == declaration;

            if ( other.Name != (isRenamed ? newName : old.Name) || other.Offset != Move( old.Offset ) || other.Declaration != (old.Declaration < 0 ? -1 : Move( old.Declaration )) )
                return false;
        }

        return true;

        // The new name is at the end of what stands in the place of the old one

        int Move( int offset )
        {
            var moved = offset;

            foreach ( var edit in edits )
            {
                if ( edit.Start < offset )
                    moved += edit.Text.Length - (edit.End - edit.Start);
                else if ( edit.Start == offset )
                    moved += edit.Text.Length - newName.Length;
            }

            return moved;
        }
    }
}
