using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// When a breakpoint stops the script, and what it writes instead of a stop.
/// </summary>
internal sealed partial class BreakpointRule
{
    private readonly Lock _gate = new();
    private readonly string _condition;
    private readonly Func<long, bool> _countsHit;
    private readonly (string Text, bool IsCode)[] _log;
    private readonly Dictionary<string, Func<ScriptEvaluator.CompiledCode>> _compiled = []; // or the error, which stays the same

    private long _hits;

    private BreakpointRule( BreakpointRequest request )
    {
        _condition = NullIfEmpty( request.Condition );
        _countsHit = NullIfEmpty( request.HitCondition ) is { } hits ? ReadHits( hits ) : null;
        _log = NullIfEmpty( request.LogMessage ) is { } message ? ReadLog( message ) : null;
    }

    /// <returns>The rule, or null for a breakpoint that always stops.</returns>
    /// <exception cref="RequestException">The hit count or the log message can't be read.</exception>
    public static BreakpointRule Create( BreakpointRequest request )
    {
        var rule = new BreakpointRule( request );
        return rule._condition == null && rule._countsHit == null && rule._log == null ? null : rule;
    }

    /// <summary>
    /// Whether the script stops now.
    /// </summary>
    /// <param name="info">Where the script is, with its variables.</param>
    /// <param name="evaluator">Runs the condition and the code in the log message.</param>
    /// <param name="log">What to write, or null for nothing.</param>
    /// <exception cref="RequestException">The condition can't be answered.</exception>
    public bool Stops( DebugBreak info, ScriptEvaluator evaluator, out string log )
    {
        log = null;

        if ( _condition != null && !IsTrue( info, evaluator ) )
            return false;

        if ( _countsHit != null && !_countsHit( Interlocked.Increment( ref _hits ) ) )
            return false;

        if ( _log == null )
            return true;

        log = string.Concat( _log.Select( part => part.IsCode ? Write( part.Text, info, evaluator ) : part.Text ) );
        return false;
    }

    private bool IsTrue( DebugBreak info, ScriptEvaluator evaluator )
    {
        try
        {
            return (bool) evaluator.Run( Compile( _condition, typeof( bool ), info, evaluator ), info.Variables );
        }
        catch ( Exception exception )
        {
            throw new RequestException( $"The condition '{_condition}' of the breakpoint failed. {TextOf( exception )}" );
        }
    }

    private string Write( string code, DebugBreak info, ScriptEvaluator evaluator )
    {
        try
        {
            return evaluator.Run( Compile( code, null, info, evaluator ), info.Variables, value => value is string or char ? value.ToString() : DebugValue.Describe( value, isComplete: true ) );
        }
        catch ( Exception exception )
        {
            return $"{{{TextOf( exception )}}}";
        }
    }

    private static string TextOf( Exception exception ) => exception is RequestException ? exception.Message : $"{exception.GetType().FullName}: {exception.Message}";

    // A place in the script always has the same variables, so once is enough

    private ScriptEvaluator.CompiledCode Compile( string code, Type type, DebugBreak info, ScriptEvaluator evaluator )
    {
        lock ( _gate )
        {
            if ( !_compiled.TryGetValue( code, out var get ) )
            {
                try
                {
                    var compiled = evaluator.Compile( info.VariableDefinitions, code, type );
                    get = () => compiled;
                }
                catch ( Exception exception )
                {
                    var error = exception as RequestException ?? new RequestException( TextOf( exception ) );
                    get = () => throw error;
                }

                _compiled.Add( code, get );
            }

            return get();
        }
    }

    // What the client wrote

    private static string NullIfEmpty( string text ) => string.IsNullOrWhiteSpace( text ) ? null : text;

    [GeneratedRegex( @"^\s*(?<sign>>=?|<=?|==?|%)?\s*(?<number>[0-9]+)\s*$" )]
    private static partial Regex HitCount();

    private static Func<long, bool> ReadHits( string text )
    {
        var match = HitCount().Match( text );
        var sign = match.Groups["sign"].Value;

        if ( !match.Success || !long.TryParse( match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) || (sign == "%" && number == 0) )
            throw new RequestException( $"The hit count '{text}' is not a number, or one after =, >, >=, <, <= or %." );

        return sign switch
        {
            ">" => hits => hits > number,
            ">=" => hits => hits >= number,
            "<" => hits => hits < number,
            "<=" => hits => hits <= number,
            "%" => hits => hits % number == 0,
            _ => hits => hits == number
        };
    }

    // "x is {x}", with {{ and }} for the brackets themselves

    private static (string Text, bool IsCode)[] ReadLog( string message )
    {
        var parts = new List<(string, bool)>();
        var text = new StringBuilder();

        for ( var i = 0; i < message.Length; i++ )
        {
            if ( message[i] is '{' or '}' && i + 1 < message.Length && message[i + 1] == message[i] )
            {
                text.Append( message[i++] );
                continue;
            }

            if ( message[i] != '{' )
            {
                text.Append( message[i] );
                continue;
            }

            var end = FindEnd( message, i );
            var code = message[(i + 1)..end];

            if ( string.IsNullOrWhiteSpace( code ) )
            {
                text.Append( message, i, end + 1 - i );
            }
            else
            {
                parts.Add( (text.ToString(), false) );
                parts.Add( (code, true) );
                text.Clear();
            }

            i = end;
        }

        parts.Add( (text.ToString(), false) );
        return [.. parts];
    }

    private static int FindEnd( string message, int start )
    {
        var depth = 0;
        var quote = '\0';

        for ( var i = start; i < message.Length; i++ )
        {
            var next = message[i];

            if ( quote != '\0' )
            {
                if ( next == '\\' )
                    i++;
                else if ( next == quote )
                    quote = '\0';
            }
            else if ( next is '"' or '\'' or '`' )
            {
                quote = next;
            }
            else if ( next == '{' )
            {
                depth++;
            }
            else if ( next == '}' && --depth == 0 )
            {
                return i;
            }
        }

        throw new RequestException( "The log message has a '{' without a '}'." );
    }
}
