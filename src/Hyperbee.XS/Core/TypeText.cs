using System.Text;
using System.Text.RegularExpressions;

namespace Hyperbee.XS.Core;

// The text of an error or a warning has types as .NET writes them, as System.Nullable`1[System.Int32]. This
// makes them what a script calls them, as int?.

internal static class TypeText
{
    private const string Name = @"[\p{L}_][\p{L}\p{N}_]*";

    // Namespaces, a name, how many type arguments it has, and the names of types inside it: A.B`1+C

    private static readonly Regex TypeName = new( $@"(?<![\p{{L}}\p{{N}}_.`+])(?:{Name}\.)*{Name}(?:`\d+)?(?:\+{Name}(?:`\d+)?)*", RegexOptions.CultureInvariant );

    private static readonly Dictionary<string, string> Keywords = new()
    {
        ["System.Boolean"] = "bool",
        ["System.Byte"] = "byte",
        ["System.Char"] = "char",
        ["System.Decimal"] = "decimal",
        ["System.Double"] = "double",
        ["System.Int16"] = "short",
        ["System.Int32"] = "int",
        ["System.Int64"] = "long",
        ["System.IntPtr"] = "nint",
        ["System.Object"] = "object",
        ["System.SByte"] = "sbyte",
        ["System.Single"] = "float",
        ["System.String"] = "string",
        ["System.UInt16"] = "ushort",
        ["System.UInt32"] = "uint",
        ["System.UInt64"] = "ulong",
        ["System.UIntPtr"] = "nuint",
        ["System.Void"] = "void"
    };

    /// <summary>
    /// A message with the types as a script writes them.
    /// </summary>
    public static string Describe( string message )
    {
        message = AnonymousTypes.Describe( message );

        // Every type that a script can name differently has a namespace

        if ( message == null || !message.Contains( '.' ) )
            return message;

        // A name that doesn't exist is shown as the script has it, also when the host only doesn't reference it

        if ( message.Contains( "' does not exist." ) )
            return message;

        // Two types with one name, such as the two that are a Timer, keep their namespaces

        var isUnclear = TypeName.Matches( message )
            .Cast<Match>()
            .Select( match => match.Value )
            .Where( name => name.Contains( '.' ) )
            .Distinct()
            .GroupBy( ShortName )
            .Any( names => names.Count( Exists ) > 1 );

        if ( isUnclear )
            return message;

        var result = new StringBuilder();
        Append( message, 0, message.Length, result );
        return result.ToString();
    }

    private static void Append( string text, int from, int end, StringBuilder result )
    {
        while ( from < end )
        {
            var match = TypeName.Match( text, from, end - from );

            if ( !match.Success )
                break;

            var after = match.Index + match.Length;
            var type = match.Value.Contains( '`' ) ? ReadGeneric( text, match.Value, ref after, end ) : ReadPlain( match.Value );

            result.Append( text, from, match.Index - from );

            if ( type != match.Value && type[0] is 'i' or 'o' or 'I' or 'O' or 'A' or 'E' && EndsWithArticle( result ) )
                result.Insert( result.Length - 2, 'n' );

            result.Append( type );
            from = after;
        }

        result.Append( text, from, end - from );
    }

    // "a 'int'" is "an 'int'"

    private static bool EndsWithArticle( StringBuilder text ) =>
        text.Length >= 3 && text[^1] == '\'' && text[^2] == ' ' && text[^3] is 'a' or 'A' && (text.Length == 3 || !char.IsLetterOrDigit( text[^4] ));

    private static string ReadPlain( string name )
    {
        if ( Keywords.TryGetValue( name, out var keyword ) )
            return keyword;

        // A name that a script has wrong is shown as it is

        return name.Contains( '.' ) && Exists( name ) ? ShortName( name ) : name;
    }

    private static bool Exists( string name ) => Array.Exists( AppDomain.CurrentDomain.GetAssemblies(), assembly => assembly.GetType( name ) != null );

    private static string ReadGeneric( string text, string name, ref int after, int end )
    {
        if ( after >= end || text[after] != '[' || SplitArguments( text, after, end ) is not { } parts )
            return name;

        var arguments = parts.Select( part =>
        {
            var argument = new StringBuilder();
            Append( text, part.From, part.End, argument );
            return argument.ToString();
        } ).ToArray();

        after = parts[^1].End + 1;

        return name switch
        {
            "System.Nullable`1" => $"{arguments[0]}?",
            "System.ValueTuple`8" when arguments[7].StartsWith( "( ", StringComparison.Ordinal ) => $"( {string.Join( ", ", arguments[..7] )}, {arguments[7][2..]}",
            "System.ValueTuple`8" when arguments[7].StartsWith( "ValueTuple<", StringComparison.Ordinal ) => $"( {string.Join( ", ", arguments[..7] )}, {arguments[7][11..^1]} )",
            not "System.ValueTuple`1" when name.StartsWith( "System.ValueTuple`", StringComparison.Ordinal ) => $"( {string.Join( ", ", arguments )} )",
            _ => WithArguments( ShortName( name ), arguments )
        };
    }

    // Dictionary`2.Enumerator with its arguments is Dictionary<int, string>.Enumerator

    private static string WithArguments( string name, string[] arguments )
    {
        var used = 0;

        return Regex.Replace( name, @"`(\d+)", match =>
        {
            var count = Math.Min( int.Parse( match.Groups[1].Value ), arguments.Length - used );
            var own = string.Join( ", ", arguments.Skip( used ).Take( count ) );

            used += count;
            return $"<{own}>";
        } );
    }

    private static string ShortName( string name )
    {
        var outer = name.IndexOf( '+' ) is var plus and >= 0 ? plus : name.Length;
        return name[(name.LastIndexOf( '.', outer - 1 ) + 1)..].Replace( '+', '.' );
    }

    private static List<(int From, int End)> SplitArguments( string text, int open, int end )
    {
        var parts = new List<(int, int)>();
        var from = open + 1;
        var depth = 0;

        for ( var i = open; i < end; i++ )
        {
            if ( text[i] is '[' or '<' )
                depth++;
            else if ( text[i] is ']' or '>' )
                depth--;

            if ( depth > 0 && (depth > 1 || text[i] != ',') )
                continue;

            parts.Add( (from, i) );
            from = i + 1;

            if ( depth == 0 )
                return parts;
        }

        return null;
    }
}
