using System.Reflection;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// Runs a compiled script without reflection around it. Reflection catches each exception to wrap it, and then the
/// script's own finally blocks have run before anybody else hears of the exception.
/// </summary>
internal static class ScriptCall
{
    private static readonly MethodInfo CallMethod = typeof( ScriptCall ).GetMethod( nameof( Call ), BindingFlags.NonPublic | BindingFlags.Static );

    /// <returns>The result, or null for a script that gives none.</returns>
    public static object Run( Delegate script )
    {
        if ( script is Action action )
        {
            action();
            return null;
        }

        return CallMethod.MakeGenericMethod( script.Method.ReturnType ).CreateDelegate<Func<Delegate, object>>()( script );
    }

    private static object Call<T>( Delegate script ) => ((Func<T>) script)();
}
