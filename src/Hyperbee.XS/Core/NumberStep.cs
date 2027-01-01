using System.Reflection;

namespace Hyperbee.XS.Core;

/// <summary>
/// The number that a value becomes on its way through a conversion operator: ( Money ) 1 is ( Money ) ( decimal ) 1,
/// when Money converts from a decimal.
/// </summary>
internal static class NumberStep
{
    // A step counts only where nothing works without one. So what a script means without steps never changes: a
    // call is tried without them first, and that includes the code of its lambdas. Only what fails is tried again
    // with them. The thread that parses remembers which of the two is going on.

    internal enum Mode
    {
        Free, // no attempt is going on
        Without,
        With
    }

    [ThreadStatic]
    private static Mode _current;

    public static Mode Current => _current;

    /// <summary>
    /// Whether a conversion can take a step now.
    /// </summary>
    public static bool IsOn => _current == Mode.With;

    /// <summary>
    /// Whether nothing takes a step now, because this is part of an attempt without them.
    /// </summary>
    public static bool IsOff => _current == Mode.Without;

    /// <summary>
    /// Tries something without steps, and again with them when that gives null.
    /// </summary>
    public static T Try<T>( Func<T> attempt ) where T : class
    {
        if ( _current != Mode.Free )
            return attempt();

        using ( Set( Mode.Without ) )
        {
            if ( attempt() is { } result )
                return result;
        }

        using ( Set( Mode.With ) )
        {
            return attempt();
        }
    }

    /// <summary>
    /// Begins the code of a lambda, which takes steps of its own when the attempt around it can.
    /// </summary>
    public static Part EnterLambda() => Set( IsOff ? Mode.Without : Mode.Free );

    /// <summary>
    /// Says what goes on from here, until the result is disposed.
    /// </summary>
    public static Part Set( Mode mode )
    {
        var part = new Part( _current );
        _current = mode;
        return part;
    }

    public readonly struct Part( Mode previous ) : IDisposable
    {
        public void Dispose() => _current = previous;
    }

    /// <summary>
    /// Finds the number between two types, or null when there is none, or none that is better than the others.
    /// </summary>
    /// <param name="from">The type of the value.</param>
    /// <param name="to">The type that it goes to.</param>
    /// <param name="isCast">Whether the script wrote the conversion, so that it can lose something.</param>
    public static Type Find( Type from, Type to, bool isCast )
    {
        var isFromNumber = ImplicitConversion.IsNumber( from );

        if ( isFromNumber == ImplicitConversion.IsNumber( to ) )
            return null;

        var number = isFromNumber ? from : to;
        var owner = isFromNumber ? to : from;

        var steps = owner.GetMethods( BindingFlags.Public | BindingFlags.Static )
            .Where( method => method.Name == "op_Implicit" || isCast && method.Name == "op_Explicit" )
            .Where( method => method.GetParameters().Length == 1 )
            .Select( method => (Given: isFromNumber ? method.ReturnType : InOperator.TypeOf( method.GetParameters()[0] ), Number: isFromNumber ? InOperator.TypeOf( method.GetParameters()[0] ) : method.ReturnType) )
            .Where( step => step.Given == owner && step.Number != number && ImplicitConversion.IsNumber( step.Number ) )
            .Select( step => step.Number )
            .Distinct()
            .ToArray();

        // The nearest one that loses nothing

        var safe = Array.FindAll( steps, step => isFromNumber ? Widens( number, step ) : Widens( step, number ) );

        if ( safe.Length > 0 )
            return isFromNumber ? Smallest( safe ) : Largest( safe );

        if ( !isCast )
            return null;

        // Then the one that loses least. Between a double and a decimal, neither holds all of the other.

        var related = Array.FindAll( steps, step => isFromNumber ? Widens( step, number ) : Widens( number, step ) );

        if ( related.Length == 0 )
            related = steps;

        return isFromNumber ? Largest( related ) : Smallest( related );
    }

    private static Type Smallest( Type[] numbers ) => Array.Find( numbers, one => Array.TrueForAll( numbers, other => one == other || Widens( one, other ) ) );

    private static Type Largest( Type[] numbers ) => Array.Find( numbers, one => Array.TrueForAll( numbers, other => one == other || Widens( other, one ) ) );

    private static bool Widens( Type from, Type to ) => TypeResolver.IsWideningConversion( from, to );
}
