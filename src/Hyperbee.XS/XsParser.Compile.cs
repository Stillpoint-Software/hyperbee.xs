using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Internal;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

public partial class XsParser
{
    /// <summary>
    /// Compiles a script to a delegate.
    /// </summary>
    /// <typeparam name="TDelegate">The delegate type, such as <c>Func&lt;Order, decimal&gt;</c>.</typeparam>
    /// <param name="script">The script. Its last expression is the result.</param>
    /// <param name="inputs">The name the script uses for each parameter of the delegate, in order.</param>
    public TDelegate Compile<TDelegate>( string script, params string[] inputs ) where TDelegate : Delegate
    {
        return Compile<TDelegate>( script, inputs, null );
    }

    /// <inheritdoc cref="Compile{TDelegate}(string, string[])"/>
    /// <param name="script">The script. Its last expression is the result.</param>
    /// <param name="inputs">The name the script uses for each parameter of the delegate, in order.</param>
    /// <param name="options">The options, or null for the defaults.</param>
    public TDelegate Compile<TDelegate>( string script, IReadOnlyList<string> inputs, XsCompileOptions options ) where TDelegate : Delegate
    {
        return ParseLambda<TDelegate>( script, inputs, options ).Compile();
    }

    /// <summary>
    /// Parses a script to the lambda that <see cref="Compile{TDelegate}(string, string[])"/> compiles,
    /// for a host that inspects it or uses another compiler.
    /// </summary>
    /// <param name="script">The script. Its last expression is the result.</param>
    /// <param name="inputs">The name the script uses for each parameter of the delegate, in order.</param>
    /// <param name="options">The options, or null for the defaults.</param>
    public Expression<TDelegate> ParseLambda<TDelegate>( string script, IReadOnlyList<string> inputs = null, XsCompileOptions options = null ) where TDelegate : Delegate
    {
        ThrowIf.Null( script );

        options ??= new XsCompileOptions();

        var signature = typeof( TDelegate ).GetMethod( "Invoke" )
            ?? throw new ArgumentException( TypeText.Describe( $"{typeof( TDelegate )} is not a specific delegate type." ) );

        var parameters = CreateInputs( signature.GetParameters(), inputs ?? [], TupleNames.OfDelegateParameters( typeof( TDelegate ), null ) );

        // The inputs get a scope outside the script's own, so the script reads the lambda's
        // parameters. In its own scope it would declare them again, as empty locals.
        var scope = new ParseScope();
        scope.EnterScope( FrameType.Method );

        foreach ( var parameter in parameters )
            scope.Variables.Add( parameter.Name!, parameter );

        var body = Parse( script, options, scope, ownScope: true, interrupt: options.Interruptible ? FindInterrupt( parameters ) : null );

        return Lambda<TDelegate>( ConvertResult( body, signature.ReturnType ), parameters );
    }

    private static ParameterExpression[] CreateInputs( ParameterInfo[] parameters, IReadOnlyList<string> names, TupleShape[] shapes )
    {
        if ( parameters.Length != names.Count )
            throw new ArgumentException( $"The delegate has {parameters.Length} parameters, but {names.Count} input names were given.", nameof( names ) );

        var used = new HashSet<string>();

        foreach ( var name in names )
        {
            if ( string.IsNullOrWhiteSpace( name ) )
                throw new ArgumentException( "An input needs a name.", nameof( names ) );

            if ( !used.Add( name ) )
                throw new ArgumentException( $"The input name '{name}' is used more than once.", nameof( names ) );
        }

        return [.. parameters.Select( ( parameter, i ) => TupleNames.Set( Parameter( parameter.ParameterType, names[i] ), shapes[i] ) )];
    }

    private static ParameterExpression FindInterrupt( ParameterExpression[] parameters )
    {
        var tokens = parameters.Where( x => x.Type == typeof( CancellationToken ) ).ToArray();

        return tokens.Length == 1
            ? tokens[0]
            : throw new ArgumentException( $"An interruptible script needs a delegate with one {nameof( CancellationToken )} parameter, but this one has {tokens.Length}." );
    }

    private static Expression ConvertResult( Expression body, Type returnType )
    {
        if ( returnType == typeof( void ) || body.Type == returnType )
            return body;

        // Only conversions that keep the value: boxing, a base type, or T to T?.
        if ( body.Type != typeof( void ) && (returnType.IsAssignableFrom( body.Type ) || Nullable.GetUnderlyingType( returnType ) == body.Type) )
            return Convert( body, returnType );

        throw new InvalidOperationException( TypeText.Describe( $"The script returns {body.Type}, but the delegate returns {returnType}." ) );
    }
}
