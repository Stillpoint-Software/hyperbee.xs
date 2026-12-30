using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.LanguageServer.Analysis;

namespace Hyperbee.XS.LanguageServer.Completion;

// The names that only one place takes: those of the parameters in a call, and those of the members
// in "new T { }", "x with { }" and "x is { }".

internal sealed partial class CompletionFinder
{
    // Words that can stand before a "(" that is not the one of a call

    private static readonly HashSet<string> BeforeStatement = ["catch", "for", "foreach", "if", "lock", "switch", "using", "when", "while"];

    private static readonly HashSet<string> BeforeBracket =
    [
        .. BeforeStatement, "and", "as", "await", "case", "checked", "const", "default", "else", "in", "is", "nameof", "new", "not", "or", "out", "ref", "return",
        "sizeof", "throw", "typeof", "unchecked", "var", "yield"
    ];

    // What a pattern can't have to the left of it, up to the value that it tests

    private static readonly HashSet<string> OutsidePattern = [.. BeforeStatement, "async", "await", "do", "else", "enumerable", "finally", "loop", "new", "return", "throw", "try", "yield"];

    private Token At( int token ) => _code.Tokens[token];

    private bool IsWord( int token ) => token >= 0 && At( token ).Kind == TokenKind.Word;

    // Brackets

    /// <summary>
    /// The bracket around the caret, when an item of it starts there: after the bracket or a comma.
    /// </summary>
    private int FindBracketOfNewItem()
    {
        var last = _code.Tokens.Count - 1;
        var bracket = FindOpenBracket();

        return bracket >= 0 && !At( bracket ).IsHole && (last == bracket || _code.Is( last, "," ) && At( last ).Parent == bracket) ? bracket : -1;
    }

    /// <summary>
    /// Where the items between two brackets start.
    /// </summary>
    private IEnumerable<int> ItemsOf( int bracket, int end )
    {
        var isStart = true;

        for ( var i = bracket + 1; i < end; i++ )
        {
            if ( At( i ).Parent != bracket )
                continue;

            if ( isStart )
                yield return i;

            isStart = _code.Is( i, "," ) && !IsInTypeArguments( i );
        }

        // Dictionary<int, string>

        bool IsInTypeArguments( int comma ) =>
            Enumerable.Range( comma, end - comma ).TakeWhile( i => !_code.Is( i, ";" ) ).Any( i => StartOfTypeArguments( i ) is >= 0 and var start && start < comma );
    }

    // The names that are there already, as in "a: 1" or "a = 1"

    private HashSet<string> FindUsedNames( int bracket, string mark ) =>
        [.. ItemsOf( bracket, _code.Tokens.Count ).Where( item => IsWord( item ) && _code.Is( item + 1, mark ) ).Select( _code.TextOf )];

    private int StartOfType( int end )
    {
        if ( StartOfTypeArguments( end ) is >= 0 and var arguments )
            end = arguments - 1;

        while ( _code.Is( end - 1, "." ) && IsWord( end - 2 ) )
            end -= 2;

        return end;
    }

    // Values and types of other places. Looking them up leaves the script as it was.

    private Expression? FindValue( int end ) => Look( _before[..At( end ).End] );

    private Type? FindType( int start, int end )
    {
        // The "using" lines say which types there are

        var directives = 0;

        for ( var i = 0; _code.Is( i, "using" ) || _code.Is( i, "package" ) || _code.Is( i, "source" ); i++ )
        {
            while ( i < _code.Tokens.Count && !_code.Is( i, ";" ) )
                i++;

            if ( i >= start )
                break;

            directives = At( i ).End;
        }

        return Look( $"{_before[..directives]} {_before[At( start ).Start..At( end ).End]}" ) is ConstantExpression { Value: Type type } ? type : null;
    }

    private Expression? Look( string text )
    {
        var (before, code) = (_before, _code);

        try
        {
            _before = $"{text}.";
            _code = ScriptLexer.Read( _before );

            return Read( At( FindStartOfValue( _code.Tokens.Count - 1 ) ).Start, watch => watch.Target != null )?.Target;
        }
        finally
        {
            (_before, _code) = (before, code);
        }
    }

    // Calls

    private sealed record Call( string? Function, IEnumerable<ParameterInfo[]> Overloads, HashSet<string> Used, int Count );

    /// <summary>
    /// The call that the caret is in, when a new argument starts there.
    /// </summary>
    private Call? FindCall()
    {
        var bracket = FindBracketOfNewItem();

        if ( bracket <= 0 || !_code.Is( bracket, "(" ) )
            return null;

        var name = StartOfTypeArguments( bracket - 1 ) is >= 0 and var arguments ? arguments - 1 : bracket - 1;

        if ( !IsWord( name ) || BeforeBracket.Contains( _code.TextOf( name ) ) )
            return null;

        var used = FindUsedNames( bracket, ":" );
        var count = ItemsOf( bracket, _code.Tokens.Count ).Count() - used.Count;
        var start = StartOfType( bracket - 1 );

        if ( _code.Is( start - 1, "new" ) )
            return new Call( null, FindType( start, bracket - 1 )?.GetConstructors().Select( constructor => constructor.GetParameters() ) ?? [], used, count );

        if ( !_code.Is( name - 1, "." ) )
            return new Call( _code.TextOf( name ), [], used, count );

        var target = FindValue( _code.Is( name - 2, "?" ) ? name - 3 : name - 2 );

        return new Call( null, target == null ? [] : _types().ParametersOf( target, _code.TextOf( name ) ), used, count );
    }

    private static IEnumerable<CompletionItem> NamesOf( Call call, CaretWatch? watch )
    {
        var variable = watch?.Variables?.FirstOrDefault( variable => variable.Key == call.Function ).Value;

        var names = variable != null && watch!.Functions.TryGetValue( variable, out var function )
            ? function.Parameters.Select( ( parameter, i ) => (parameter.Name, Detail: TypeNames.Describe( function, i )) ).Skip( call.Count )
            : (variable != null ? TypeCatalog.ParametersOf( variable.Type ) : call.Overloads).SelectMany( parameters => parameters.Skip( call.Count ) ).Select( parameter => (Name: parameter.Name ?? "", Detail: TypeNames.Describe( parameter )) );

        return names
            .Where( parameter => parameter.Name.Length > 0 && !call.Used.Contains( parameter.Name ) )
            .DistinctBy( parameter => parameter.Name )
            .Select( parameter => new CompletionItem( parameter.Name, CompletionKind.Parameter, parameter.Detail, 1 ) { Text = $"{parameter.Name}: " } );
    }

    // Members to set or test

    /// <summary>
    /// The members that can be named at the caret, and whether nothing else can stand there.
    /// </summary>
    private (CompletionItem[] Members, bool IsAll) FindMembersToSetOrTest()
    {
        var bracket = FindBracketOfNewItem();

        if ( bracket <= 0 || _code.Is( bracket, "[" ) )
            return ([], false);

        if ( _code.Is( bracket, "(" ) )
        {
            var index = ItemsOf( bracket, _code.Tokens.Count ).Count();

            return FindTested( bracket ) is { Shape.Names: { } names } && names.ElementAtOrDefault( index ) is { } name
                ? ([new CompletionItem( name, CompletionKind.Field, name, 0 ) { Text = $"{name}: " }], false)
                : ([], false);
        }

        if ( _code.Is( bracket - 1, "with" ) )
            return FindValue( bracket - 2 ) is { } copied && AnonymousTypes.IsAnonymous( copied.Type ) ? (Members( TypeCatalog.SetOrTestMembersOf( new Place( copied ) ), "=" ), true) : ([], false);

        if ( FindInitialized( bracket ) is { } initialized )
            return (Members( TypeCatalog.SettableMembersOf( initialized.Type ), "=" ), false);

        return FindTested( bracket ) is { } tested ? (Members( TypeCatalog.SetOrTestMembersOf( tested ), ":" ), true) : ([], false);

        CompletionItem[] Members( IEnumerable<CompletionItem> members, string mark )
        {
            var used = FindUsedNames( bracket, mark );
            return [.. members.Where( member => !used.Contains( member.Name ) ).Select( member => member with { Rank = 0, Text = mark == "=" ? $"{member.Name} = " : $"{member.Name}: " } )];
        }
    }

    /// <summary>
    /// What an initializer fills, as in "new T {" and "new T { Items = {".
    /// </summary>
    private Place? FindInitialized( int bracket )
    {
        var last = bracket - 1;
        var parent = At( bracket ).Parent;

        if ( _code.Is( last, "=" ) && IsWord( last - 1 ) && (last - 2 == parent || _code.Is( last - 2, "," )) )
            return parent >= 0 && _code.Is( parent, "{" ) ? FindInitialized( parent )?.MemberOf( _code.TextOf( last - 1 ) ) : null;

        if ( _code.Is( last, ")" ) )
            last = At( last ).Match - 1;

        if ( last < 1 || !IsWord( last ) && !IsEndOfTypeArguments( last ) )
            return null;

        var start = StartOfType( last );

        return _code.Is( start - 1, "new" ) && FindType( start, last ) is { } type ? new Place( type ) : null;
    }

    /// <summary>
    /// The value that a pattern in brackets tests, or null when the brackets are not those of a pattern.
    /// </summary>
    private Place? FindTested( int bracket )
    {
        var last = bracket - 1;

        // x is string {

        if ( last >= 0 && (IsEndOfTypeArguments( last ) || IsWord( last ) && !BeforeBracket.Contains( _code.TextOf( last ) ) && !OutsidePattern.Contains( _code.TextOf( last ) )) )
        {
            var start = StartOfType( last );
            return FindSubject( start - 1, At( bracket ).Parent ) != null && FindType( start, last ) is { } type ? new Place( type ) : null;
        }

        return FindSubject( last, At( bracket ).Parent )?.Invoke()?.WithoutNull();
    }

    // Goes left from a pattern to what says which value it tests

    private Func<Place?>? FindSubject( int at, int parent )
    {
        while ( at >= 0 )
        {
            if ( at == parent || _code.Is( at, "," ) && At( at ).Parent == parent )
                return FindSubjectOfItem( parent, at );

            if ( _code.Is( at, "is" ) )
                return () => PlaceOf( at - 1 );

            if ( _code.Is( at, "case" ) )
                return parent > 2 && _code.Is( parent - 1, ")" ) && _code.Is( At( parent - 1 ).Match - 1, "switch" ) ? () => PlaceOf( parent - 2 ) : null;

            if ( _code.Is( at, ":" ) )
            {
                return IsWord( at - 1 ) && (at - 2 == parent || _code.Is( at - 2, "," )) && parent >= 0 && !_code.Is( parent, "[" )
                    ? () => FindTested( parent )?.MemberOf( _code.TextOf( at - 1 ) )
                    : null;
            }

            if ( At( at ).Match is >= 0 and var match && match < at )
                at = match - 1;
            else if ( At( at ).Kind != TokenKind.Mark ? !OutsidePattern.Contains( _code.TextOf( at ) ) : _code.TextOf( at ) is "." or "<" or ">" or "=" or "-" )
                at--;
            else
                return null;
        }

        return null;
    }

    private Func<Place?>? FindSubjectOfItem( int parent, int at )
    {
        if ( parent < 1 )
            return null;

        if ( _code.Is( parent, "{" ) )
            return _code.Is( parent - 1, "switch" ) ? () => PlaceOf( parent - 2 ) : null;

        var index = ItemsOf( parent, at ).Count();

        if ( _code.Is( parent, "[" ) )
            return () => FindTested( parent ) is { } list ? ItemOf( list.Type ) : null;

        return () => FindTested( parent ) is not { } tested ? null
            : TupleValue.IsTuple( tested.Type ) ? tested.ItemAt( index )
            : index == 0 ? tested // only parentheses
            : null;
    }

    private static Place? ItemOf( Type list ) =>
        (list.IsArray ? list.GetElementType() : list.GetInterfaces().Append( list ).FirstOrDefault( type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof( IEnumerable<> ) )?.GetGenericArguments()[0]) is { } item
            ? new Place( item )
            : null;

    private Place? PlaceOf( int end ) => FindValue( end ) is { } value and not ConstantExpression { Value: Type } ? new Place( value ) : null;

    // What parentheses are

    /// <summary>
    /// Whether the caret is where a new name goes: in "var ( a, |", and after a tuple type.
    /// </summary>
    private bool IsNewName( int last )
    {
        if ( _code.Is( last, "?" ) )
            return IsTupleType( last - 1 );

        if ( _code.Is( last, ")" ) )
            return IsTupleType( last );

        var bracket = _code.Is( last, "(" ) ? last : _code.Is( last, "," ) ? At( last ).Parent : -1;

        for ( ; bracket > 0 && _code.Is( bracket, "(" ); bracket = At( bracket ).Parent )
        {
            if ( _code.Is( bracket - 1, "var" ) )
                return true;

            if ( bracket - 1 != At( bracket ).Parent && !_code.Is( bracket - 1, "," ) )
                return false;
        }

        return false;
    }

    // ( int, string ) or ( Order first, Order last ), and not ( a, b ), which can be two values

    private bool IsTupleType( int close )
    {
        if ( !_code.Is( close, ")" ) || At( close ).Match is not (>= 0 and var open) || IsWord( open - 1 ) && !BeforeBracket.Contains( _code.TextOf( open - 1 ) ) )
            return false;

        var end = At( open ).Start;

        return SourceText.SkipTupleType( _before, ref end ) && end >= At( close ).End && ItemsOf( open, close ).Count() > 1 &&
            Enumerable.Range( open + 1, close - open - 1 ).Any( i => IsWord( i ) && (TypeNames.BuiltIn.Contains( _code.TextOf( i ) ) || IsWord( i - 1 ) || IsEndOfTypeArguments( i - 1 )) );
    }

    // Whether a ")" ends a value, and not a cast, the parameters of a lambda, or the start of a statement

    private bool IsValue( int close )
    {
        var open = At( close ).Match;

        if ( open < 0 || BeforeStatement.Contains( _code.TextOf( open - 1 ) ) )
            return false;

        if ( IsWord( open - 1 ) && !BeforeValue.Contains( _code.TextOf( open - 1 ) ) || IsEndOfTypeArguments( open - 1 ) )
            return true;

        var end = open + 1 < close ? At( open + 1 ).Start : -1;

        return end >= 0 && !(SourceText.SkipType( _before, ref end ) && end >= At( close - 1 ).End);
    }
}
