using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace Hyperbee.XS.Core;

// Values that take their type from where they are used, as C# has them. Their own type is one that
// nothing converts to, so an operator or a method that does not know about them refuses them.

internal abstract class TargetTypedExpression : Expression
{
    private static readonly ConditionalWeakTable<Expression, Func<Type, Expression>> Choices = new();
    private static readonly ConditionalWeakTable<Expression, object> Preferred = new();

    /// <summary>
    /// The call that this is an argument of, if any.
    /// </summary>
    public CallSite Site { get; set; }

    public override ExpressionType NodeType => ExpressionType.Extension;
    public override Type Type => typeof( TargetTypedExpression );
    public override bool CanReduce => true;
    public override Expression Reduce() => throw NoTarget();

    protected override Expression VisitChildren( ExpressionVisitor visitor ) => this;

    /// <summary>
    /// The error for a place that gives the value no type.
    /// </summary>
    public abstract Exception NoTarget();

    /// <summary>
    /// The error for a type that the value can't have.
    /// </summary>
    public virtual Exception CannotBe( Type type ) => NoTarget();

    /// <summary>
    /// Gives the value a type. Returns null when it can't have that type.
    /// </summary>
    public abstract Expression Bind( Type type );

    /// <summary>
    /// Lets a choice that has a type of its own take another one too: byte b = x ? 1 : 2.
    /// </summary>
    public static Expression WithChoice( Expression value, Func<Type, Expression> bind )
    {
        Choices.Add( value, bind );
        return value;
    }

    /// <summary>
    /// The same, for a value that takes the type of its target first: x => { if ( x > 1 ) return 1; return 2.5; }
    /// returns the int as it is when it goes to a Func that returns an object.
    /// </summary>
    public static Expression WithPreferredChoice( Expression value, Func<Type, Expression> bind )
    {
        Preferred.Add( value, null );
        return WithChoice( value, bind );
    }

    public static bool HasChoice( Expression value ) => Choices.TryGetValue( value, out _ );

    public static bool PrefersTarget( Expression value ) => Preferred.TryGetValue( value, out _ );

    public static bool TryBind( Expression value, Type type, out Expression result )
    {
        result = value is TargetTypedExpression target ? target.Bind( type )
            : Choices.TryGetValue( value, out var bind ) ? bind( type )
            : null;

        return result != null;
    }

    public static void ThrowIfNoTarget( Expression value )
    {
        if ( Find( value ) is { } target )
            throw target.NoTarget();
    }

    /// <summary>
    /// The value that still needs a type, which can also be the result of a lambda.
    /// </summary>
    public static TargetTypedExpression Find( Expression value ) => value as TargetTypedExpression
        ?? (value is LambdaExpression lambda ? Find( ScriptLambda.BodyOf( lambda ) ) : null);
}

/// <summary>
/// The default of the type that its place has: int x = default;
/// </summary>
internal sealed class UntypedDefaultExpression : TargetTypedExpression
{
    public override Exception NoTarget() => new SyntaxException( "Nothing says which type 'default' has here. Write it, as in 'default( int )'." );
    public override Expression Bind( Type type ) => type == typeof( void ) || type.IsByRef ? null : Default( type );
}

/// <summary>
/// A choice between values that have no common type: object o = x ? 1 : "a".
/// </summary>
internal sealed class UntypedChoiceExpression( string message, IReadOnlyList<Expression> values, Func<Type, Expression> bind ) : TargetTypedExpression
{
    public IReadOnlyList<Expression> Values => values;

    public override Exception NoTarget() => new SyntaxException( message );
    public override Expression Bind( Type type ) => bind( type );
}

/// <summary>
/// A lambda whose parameters have no types: x => x + 1. Its body is parsed again for each set of
/// parameter types that a call tries.
/// </summary>
internal sealed class UntypedLambdaExpression( IReadOnlyList<string> names, Func<Type[], TupleShape[], LambdaExpression> parse ) : TargetTypedExpression
{
    private readonly List<(Type[] Types, TupleShape[] Shapes, LambdaExpression Lambda, bool IsWithoutSteps)> _parsed = [];
    private TupleShape[] _shapes;

    public int ParameterCount => names.Count;

    public override string ToString() => $"{(names.Count == 1 ? names[0] : $"( {string.Join( ", ", names )} )")} => ...";

    /// <summary>
    /// What was wrong with the body the last time that it did not parse.
    /// </summary>
    public Exception Error { get; private set; }

    /// <summary>
    /// The result of the last body that parsed, when that has no type.
    /// </summary>
    public TargetTypedExpression Result => _parsed.Count > 0 && _parsed[^1].Lambda is { } lambda ? Find( lambda ) : null;

    public override Exception NoTarget() =>
        Error ?? new SyntaxException( $"The types of the parameters of '{this}' can't be inferred here. Write them, as in ( int {names[0]} ) => ..." );

    public override Exception CannotBe( Type type ) =>
        Error ?? Result?.NoTarget() ?? new SyntaxException( $"The lambda '{this}' can't be a '{type}'.{WhyNot( type )}" );

    private string WhyNot( Type type )
    {
        if ( ExpressionTree.DelegateOf( type )?.GetMethod( "Invoke" ) is not { } invoke )
            return "";

        var count = invoke.GetParameters().Length;

        return count != names.Count ? $" It has {Count( names.Count )}, and needs {count}."
            : Last?.ReturnType == typeof( void ) ? $" It can end without a value, and has to give a '{invoke.ReturnType}'."
            : Last is { ReturnType: var given } && given != invoke.ReturnType ? $" It gives a '{given}', and has to give a '{invoke.ReturnType}'."
            : "";

        static string Count( int count ) => count == 1 ? "1 parameter" : $"{count} parameters";
    }


    /// <summary>
    /// The last body that parsed, if any.
    /// </summary>
    public LambdaExpression Last => _parsed.FindLast( parsed => parsed.Lambda != null ).Lambda;

    /// <summary>
    /// Gives the names of the tuples in the parameters, for when the types are given.
    /// </summary>
    public void ExpectNames( TupleShape[] shapes ) => _shapes = shapes;

    /// <summary>
    /// Gives the names of the tuples in the result, once it is known what the lambda goes to.
    /// </summary>
    public void ExpectResult( Type type, TupleShape shape ) => _result = (type, shape);

    private (Type Type, TupleShape Shape) _result;

    public override Expression Bind( Type type )
    {
        if ( Site == null )
            _shapes ??= TupleNames.OfDelegateParameters( type, null );

        if ( GetParameterTypes( type ) is not { } types || Parse( types ) is not { } lambda )
            return null;

        if ( _result.Type != null )
            TupleNames.ExpectResult( lambda, _result.Type, _result.Shape );

        return ImplicitConversion.TryConvert( lambda, type, out var result ) ? result : null;
    }

    /// <summary>
    /// The parameter types that a delegate gives this lambda, or null when it does not fit.
    /// </summary>
    public Type[] GetParameterTypes( Type type )
    {
        if ( ExpressionTree.DelegateOf( type )?.GetMethod( "Invoke" ) is not { } invoke )
            return null;

        var types = invoke.GetParameters().Select( parameter => parameter.ParameterType ).ToArray();

        return types.Length == names.Count && !types.Any( parameter => parameter.IsByRef ) ? types : null;
    }

    /// <summary>
    /// The lambda for these parameter types, or null when its body makes no sense with them.
    /// </summary>
    public LambdaExpression Parse( Type[] types )
    {
        var shapes = _shapes != null && _shapes.Length == types.Length && types.Any( TupleNames.HoldsTuple ) ? _shapes : new TupleShape[types.Length];

        foreach ( var parsed in _parsed )
        {
            if ( Counts( parsed.Lambda, parsed.IsWithoutSteps ) && parsed.Types.SequenceEqual( types ) && parsed.Shapes.Zip( shapes, TupleShape.AreEqual ).All( equal => equal ) )
                return parsed.Lambda;
        }

        LambdaExpression lambda = null;

        try
        {
            using ( NumberStep.EnterLambda() )
            {
                lambda = parse( types, shapes );
            }
        }
        catch ( Exception ex ) when ( ex is not OperationCanceledException )
        {
            Error = ex;
        }

        _parsed.Add( (types, shapes, lambda, NumberStep.IsOff) );
        return lambda;
    }

    // A body that parses without steps is the same with them. One that doesn't can still parse with them.

    private static bool Counts( LambdaExpression lambda, bool isWithoutSteps ) =>
        isWithoutSteps == NumberStep.IsOff || isWithoutSteps && lambda != null;

    /// <summary>
    /// The type that the lambda returns for these parameter types, which names have no part in.
    /// </summary>
    public Type GetReturnType( Type[] types ) =>
        (_parsed.FindLast( parsed => parsed.Lambda != null && Counts( parsed.Lambda, parsed.IsWithoutSteps ) && parsed.Types.SequenceEqual( types ) ).Lambda ?? Parse( types ))?.ReturnType;
}

/// <summary>
/// An argument that a method can change: out var x, out int x, out x, ref x.
/// </summary>
internal sealed class ByRefArgumentExpression( string keyword, Type declaredType, Func<Type, TupleShape, Expression> bind ) : TargetTypedExpression
{
    /// <summary>
    /// The word before the argument.
    /// </summary>
    public string Keyword => keyword;

    /// <summary>
    /// The type that the parameter must have, or null for "out var".
    /// </summary>
    public Type DeclaredType => declaredType;

    public override Exception NoTarget() => new SyntaxException( $"'{keyword}' can only be used for an argument." );

    public bool Fits( System.Reflection.ParameterInfo parameter )
    {
        var type = parameter.ParameterType;

        if ( !type.IsByRef || declaredType != null && declaredType != type.GetElementType() )
            return false;

        return keyword switch
        {
            "out" => parameter.IsOut,
            "in" => parameter.IsIn,
            _ => !parameter.IsOut
        };
    }

    /// <summary>
    /// The variable to pass, which "out var" declares now that its type is known.
    /// </summary>
    public override Expression Bind( Type type ) => bind( type, _shape );

    /// <summary>
    /// Gives the names of the tuples in what the method returns here.
    /// </summary>
    public void ExpectNames( TupleShape shape ) => _shape = shape;

    private TupleShape _shape;
}
