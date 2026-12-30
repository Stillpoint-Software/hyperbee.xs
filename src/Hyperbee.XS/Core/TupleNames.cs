using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Internal;

namespace Hyperbee.XS.Core;

/// <summary>
/// The names that a script gives the values of its tuples: ( id: 1, name: "a" ).
/// </summary>
/// <remarks>
/// .NET doesn't keep them in the type, so they are worked out from the expressions of the script.
/// </remarks>
public static class TupleNames
{
    private static readonly ConditionalWeakTable<object, StrongBox<TupleShape>> Known = new();
    private static readonly ConditionalWeakTable<Expression, TupleShape[]> TypeArguments = new();
    private static readonly ConditionalWeakTable<Expression, TupleLiteral> Literals = new();
    private static readonly ConditionalWeakTable<Expression, CallSite> Sites = new(); // of the arguments that have a type
    private static readonly ConditionalWeakTable<Type, StrongBox<bool>> Holders = new(); // weak, so that a library can unload

    /// <summary>
    /// Gives an expression that an extension made the names of the value that it comes from. Either
    /// one can also be a collection or a task of the other.
    /// </summary>
    public static T WithTupleNames<T>( this T expression, Expression source ) where T : Expression
    {
        ThrowIf.Null( expression );
        ThrowIf.Null( source );

        return Set( expression, From( expression.Type, source ) );
    }

    /// <summary>
    /// Whether an expression has the names that <see cref="WithTupleNames{T}"/> would give it.
    /// </summary>
    public static bool HasTupleNamesOf( this Expression expression, Expression source )
    {
        ThrowIf.Null( expression );
        ThrowIf.Null( source );

        return TupleShape.AreEqual( Of( expression ), From( expression.Type, source ) );
    }

    /// <summary>
    /// The values of a tuple, each with the name that the script gives it, or null for one without a name. A tool
    /// that shows a tuple can use them. This is null when the expression is no tuple.
    /// </summary>
    public static IReadOnlyList<(string Name, Expression Value)> GetTupleValues( this Expression expression )
    {
        ThrowIf.Null( expression );

        if ( !TupleValue.IsTuple( expression.Type ) )
            return null;

        var names = Of( expression )?.Names;
        return [.. TupleValue.Fields( expression ).Select( ( field, i ) => (names?[i], field) )];
    }

    private static TupleShape From( Type type, Expression source )
    {
        if ( Of( source ) is not { } shape )
            return null;

        if ( View( type, source.Type, shape ) is { } same )
            return same;

        if ( ItemOf( source.Type, shape ) is var (itemType, item) && itemType == type )
            return item;

        return type.IsGenericType && type.GetGenericArguments() is [var held] && held == source.Type
            ? TupleShape.Create( null, [shape] )
            : null;
    }

    // What a declaration, or anything else that has the last word, says

    internal static T Set<T>( T expression, TupleShape shape ) where T : Expression
    {
        if ( shape != null )
            Known.AddOrUpdate( expression, new( shape ) );

        return expression;
    }

    /// <summary>
    /// A variable for a value, with the names that the value has.
    /// </summary>
    internal static ParameterExpression Variable( Expression value, string name = null ) =>
        Set( Expression.Variable( value.Type, name ), Of( value ) );

    /// <summary>
    /// The value as a type that the script writes with names.
    /// </summary>
    internal static Expression Named( Expression value, TupleShape shape )
    {
        if ( shape == null || TupleShape.AreEqual( Of( value ), shape ) )
            return value;

        // The value can be a variable, which keeps its own names
        return Set( Expression.Convert( value, value.Type ), shape );
    }

    // "as?" gives a struct as one that can be missing, and then its names are one level down

    internal static Expression SetCast( Expression cast, Expression type )
    {
        var shape = Of( type );
        var isWrapped = shape != null && Nullable.GetUnderlyingType( cast.Type ) != null && Nullable.GetUnderlyingType( (Type) ((ConstantExpression) type).Value ) == null;

        return Set( cast, isWrapped ? TupleShape.Create( null, [shape] ) : shape );
    }

    internal static void AddLiteral( Expression tuple, TupleLiteral literal ) => Literals.AddOrUpdate( tuple, literal );

    internal static void AddReturn( LabelTarget label, Expression value )
    {
        if ( IsNothing( value ) || !HoldsTuple( value.Type ) )
            return;

        var shape = Of( value );
        Known.AddOrUpdate( label, new( Known.TryGetValue( label, out var before ) ? TupleShape.Agree( before.Value, shape ) : shape ) );
    }

    internal static void SetTypeArguments( Expression call, TupleShape[] shapes )
    {
        if ( shapes.Any( shape => shape != null ) )
            TypeArguments.AddOrUpdate( call, shapes );
    }

    internal static TupleShape[] GetTypeArguments( Expression call ) =>
        TypeArguments.TryGetValue( call, out var shapes ) ? shapes : null;

    /// <summary>
    /// Says which names a value gets, before it is converted to the type of the place it goes to.
    /// </summary>
    internal static void Expect( Expression value, Type type, TupleShape shape )
    {
        if ( Nullable.GetUnderlyingType( type ) is { } inner )
            (type, shape) = (inner, shape?.Parts[0]);

        if ( ExpressionTree.IsTree( type ) && value is LambdaExpression or UntypedLambdaExpression )
            (type, shape) = OfTree( type, shape );

        switch ( value )
        {
            case UntypedLambdaExpression lambda:
                lambda.ExpectNames( OfDelegateParameters( type, shape ) );
                lambda.ExpectResult( type.GetMethod( "Invoke" )?.ReturnType, OfDelegateResult( type, shape ) );
                return;

            case LambdaExpression lambda when typeof( Delegate ).IsAssignableFrom( type ) && type.GetMethod( "Invoke" ) is { } invoke:
                ExpectResult( lambda, invoke.ReturnType, OfDelegateResult( type, shape ) );
                return;

            case UntypedChoiceExpression choice:
                foreach ( var item in choice.Values )
                    Expect( item, type, shape );
                return;

            case UntypedReturnsExpression { IsBlock: false } returns:
                foreach ( var item in returns.Values )
                    Expect( item, type, shape );
                return;

        }

        if ( TupleValue.IsTuple( type ) && TupleValue.ValuesOf( value ) is { } values && TupleValue.TypesOf( type ) is { } types && types.Length == values.Count )
        {
            for ( var i = 0; i < types.Length; i++ )
                Expect( values[i], types[i], shape?.Parts[i] );
        }

        if ( ListValue.ItemsOf( value ) is { } items && ListValue.ItemTypeOf( type ) is { } itemType )
        {
            var each = shape == null ? null : ItemOf( type, shape )?.Shape;

            foreach ( var item in items )
            {
                if ( !item.IsSpread )
                    Expect( item.Value, itemType, each );
            }

            return;
        }

        if ( TupleValue.IsTuple( type ) && Literals.TryGetValue( value, out var literal ) )
            literal.WarnUnless( shape?.Names );
    }

    /// <summary>
    /// The same for what a lambda returns.
    /// </summary>
    internal static void ExpectResult( LambdaExpression lambda, Type type, TupleShape shape )
    {
        if ( type == typeof( void ) || !HoldsTuple( type ) )
            return;

        var body = ScriptLambda.BodyOf( lambda );
        var last = body;

        while ( last is BlockExpression block )
            last = block.Expressions[^1];

        if ( last is LabelExpression label )
        {
            new ReturnFinder( label.Target, value => Expect( value, type, shape ) ).Visit( body );
            last = label.DefaultValue;
        }

        if ( last != null )
            Expect( last, type, shape );
    }

    private sealed class ReturnFinder( LabelTarget label, Action<Expression> found ) : DeepVisitor
    {
        protected override Expression VisitGoto( GotoExpression node )
        {
            if ( node.Target == label && node.Value != null )
                found( node.Value );

            return base.VisitGoto( node );
        }
    }

    /// <summary>
    /// The same for an argument, once the method is known. The names that a method learns from its
    /// arguments can't differ from theirs, so those have nothing to say.
    /// </summary>
    internal static void ExpectArgument( MethodBase method, int index, Expression argument, Type type, bool isElement )
    {
        if ( argument is ByRefArgumentExpression || !HoldsTuple( type ) )
            return;

        var (formal, shape) = OfParameter( method, index, argument, learns: false );

        if ( isElement )
            (formal, shape) = (formal.GetElementType()!, shape?.Parts[0]);

        (formal, shape) = OfTree( formal, shape );
        (type, _) = OfTree( type, null );

        var place = typeof( Delegate ).IsAssignableFrom( formal ) && formal.GetMethod( "Invoke" ) is { } invoke ? invoke.ReturnType : formal;

        if ( !IsNamedApart( method, place, SiteOf( argument ) ) )
            return;

        // The parameters of a lambda have their names already, which can come from other arguments

        if ( argument is UntypedLambdaExpression lambda )
            lambda.ExpectResult( type.GetMethod( "Invoke" )?.ReturnType, OfDelegateResult( formal, shape ) );
        else
            Expect( argument, type, shape );
    }

    // Whether a parameter gets its names from something other than the arguments, and they are known

    private static bool IsNamedApart( MethodBase method, Type formal, CallSite site )
    {
        if ( method.DeclaringType!.Assembly.IsDynamic )
            return false;

        if ( !formal.ContainsGenericParameters )
            return true;

        return Mentions( formal, isOfMethod: true )
            ? site?.TypeArguments != null && !Mentions( formal, isOfMethod: false )
            : !method.IsStatic && site?.Target.Type == method.DeclaringType;

        static bool Mentions( Type type, bool isOfMethod ) =>
            type.IsGenericParameter ? type.DeclaringMethod != null == isOfMethod
            : type.HasElementType ? Mentions( type.GetElementType()!, isOfMethod )
            : type.GetGenericArguments().Any( argument => Mentions( argument, isOfMethod ) );
    }

    /// <summary>
    /// Tells the arguments of a call what it is called on, for the names of the parameters of a lambda.
    /// </summary>
    internal static void Prepare( Expression target, IReadOnlyList<Expression> args, TupleShape[] typeArguments = null )
    {
        CallSite site = null;

        foreach ( var arg in args ?? [] )
        {
            if ( arg is TargetTypedExpression value )
                value.Site = site ??= new CallSite( target, args, typeArguments );
            else if ( HoldsTuple( arg.Type ) )
                Sites.AddOrUpdate( arg, site ??= new CallSite( target, args, typeArguments ) );
        }
    }

    private static CallSite SiteOf( Expression argument ) =>
        argument is TargetTypedExpression value ? value.Site : Sites.TryGetValue( argument, out var site ) ? site : null;

    /// <summary>
    /// The names in the value of an expression, or null when there are none.
    /// </summary>
    internal static TupleShape Of( Expression expression )
    {
        if ( expression == null || !HoldsTuple( expression is ConstantExpression { Value: Type named } ? named : expression.Type ) )
            return null;

        if ( Known.TryGetValue( expression, out var known ) )
            return known.Value;

        if ( expression is ParameterExpression )
            return null;

        var shape = Find( expression );
        Known.AddOrUpdate( expression, new( shape ) );
        return shape;
    }

    private static TupleShape Find( Expression expression )
    {
        switch ( expression )
        {
            case BlockExpression block:
                return Of( block.Expressions[^1] );

            case BinaryExpression { NodeType: ExpressionType.Assign } assign:
                return Of( assign.Left );

            case BinaryExpression { NodeType: ExpressionType.ArrayIndex } element:
                return Of( element.Left )?.Parts[0];

            case BinaryExpression { NodeType: ExpressionType.Coalesce } choice:
                return Agree( choice.Type, choice.Left, choice.Right );

            case ConditionalExpression choice:
                return Agree( choice.Type, choice.IfTrue, choice.IfFalse );

            case SwitchExpression choice:
                return Agree( choice.Type, [.. choice.Cases.Select( item => item.Body ), .. choice.DefaultBody == null ? [] : new[] { choice.DefaultBody }] );

            case TryExpression attempt:
                return Agree( attempt.Type, [attempt.Body, .. attempt.Handlers.Select( handler => handler.Body )] );

            case LabelExpression label:
                var final = label.DefaultValue;

                if ( !Known.TryGetValue( label.Target, out var returned ) )
                    return Of( final );

                return IsNothing( final ) ? returned.Value : TupleShape.Agree( returned.Value, Of( final ) );

            case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs } convert:
                return View( convert.Type, convert.Operand.Type, Of( convert.Operand ) );

            case LambdaExpression lambda:
                return OfLambda( lambda );

            case InvocationExpression call:
                return OfMember( call.Expression.Type.GetMethod( "Invoke" ), call.Expression.Type, Of( call.Expression ) );

            case MemberExpression member:
                return OfMember( member.Member, member.Expression?.Type, Of( member.Expression ) );

            case IndexExpression element when SpanItems.SpanOf( element ) is { } span:
                return Of( span )?.Parts[0];

            case IndexExpression { Indexer: null } element:
                return Of( element.Object )?.Parts[0];

            case IndexExpression element:
                return OfMember( element.Indexer, element.Object?.Type, Of( element.Object ) );

            case MethodCallExpression call:
                return OfCall( call, null );

            case NewExpression created when TupleValue.ValuesOf( created ) is { } values:
                return TupleShape.Create( null, [.. values.Select( Of )] );

            case NewExpression { Arguments.Count: > 0 } created when TupleValue.IsTuple( created.Type ):
                return TupleShape.OfArguments( created.Type, [.. created.Arguments.Select( Of )] );

            case MemberInitExpression created:
                return Of( created.NewExpression );

            case ListInitExpression created:
                return Of( created.NewExpression );

            case NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array:
                return TupleShape.Create( null, [Agree( array.Type.GetElementType(), [.. array.Expressions] )] );

            default:
                return null;
        }
    }

    // Values that meet keep the names that all of them have

    private static TupleShape Agree( Type type, params Expression[] values )
    {
        TupleShape result = null;
        var isFirst = true;

        foreach ( var value in values )
        {
            if ( IsNothing( value ) )
                continue;

            var shape = View( type, value.Type, Of( value ) );
            result = isFirst ? shape : TupleShape.Agree( result, shape );
            isFirst = false;
        }

        return result;
    }

    // A null, a default and a throw have no say in the names

    private static bool IsNothing( Expression value ) => value switch
    {
        null => true,
        DefaultExpression => !Known.TryGetValue( value, out var known ) || known.Value == null,
        ConstantExpression { Value: null } or GotoExpression => true,
        UnaryExpression { NodeType: ExpressionType.Throw } => true,
        UnaryExpression { NodeType: ExpressionType.Convert } convert => IsNothing( convert.Operand ),
        _ => false
    };

    // Types

    /// <summary>
    /// Whether a type is, or mentions, a tuple that can have names.
    /// </summary>
    internal static bool HoldsTuple( Type type ) => Holders.GetValue( type, static type => new(
        type.HasElementType ? HoldsTuple( type.GetElementType()! ) : type.IsGenericType && (TupleValue.IsTuple( type ) || type.GetGenericArguments().Any( HoldsTuple )) ) ).Value;

    // The names of a value when it is seen as another type: a List<T> as an IEnumerable<T>, or a T as a T?

    private static TupleShape View( Type to, Type from, TupleShape shape )
    {
        if ( shape == null || to == from )
            return shape;

        if ( Nullable.GetUnderlyingType( to ) is { } inner && Nullable.GetUnderlyingType( from ) == null )
            return TupleShape.Create( null, [View( inner, from, shape )] );

        if ( Nullable.GetUnderlyingType( from ) is { } held && Nullable.GetUnderlyingType( to ) == null )
            return View( to, held, shape.Parts[0] );

        if ( from.IsArray )
            return to.IsArray || to.IsGenericType && to.GetGenericArguments().Length == 1 ? shape : null;

        if ( !to.IsGenericType || !from.IsGenericType )
            return null;

        var definition = from.GetGenericTypeDefinition();
        var target = to.GetGenericTypeDefinition();

        if ( definition == target )
            return shape;

        return FindGeneric( definition, target ) is { } formal ? Fill( formal, Map( from, shape ) ) : null;
    }

    private static Type FindGeneric( Type type, Type definition )
    {
        for ( var current = type; current != null; current = current.BaseType )
        {
            if ( current.IsGenericType && current.GetGenericTypeDefinition() == definition )
                return current;
        }

        return type.GetInterfaces().FirstOrDefault( candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == definition );
    }

    /// <summary>
    /// The names in the items of a collection.
    /// </summary>
    internal static TupleShape OfItem( Expression collection ) =>
        Of( collection ) is { } shape ? ItemOf( collection.Type, shape )?.Shape : null;

    /// <summary>
    /// The names in a collection of these items.
    /// </summary>
    internal static TupleShape OfItems( Type itemType, Expression[] items ) =>
        items.Length == 0 || !HoldsTuple( itemType ) ? null : TupleShape.Create( null, [Agree( itemType, items )] );

    private static (Type Type, TupleShape Shape)? ItemOf( Type type, TupleShape shape )
    {
        if ( type.IsArray )
            return (type.GetElementType(), shape.Parts[0]);

        if ( FindGeneric( type, typeof( IEnumerable<> ) ) is { } items )
            return (items.GetGenericArguments()[0], View( items, type, shape )?.Parts[0]);

        return type.IsGenericType && type.GetGenericArguments() is [var only] ? (only, shape.Parts[0]) : null;
    }

    private static Dictionary<Type, TupleShape> Map( Type type, TupleShape shape )
    {
        var map = new Dictionary<Type, TupleShape>();

        if ( type is { IsGenericType: true } && shape != null )
        {
            var parameters = type.GetGenericTypeDefinition().GetGenericArguments();
            var parts = TupleValue.Nest( type, shape.Parts, rest => TupleShape.Create( null, rest ) );

            for ( var i = 0; i < parameters.Length; i++ )
                map[parameters[i]] = parts[i];
        }

        return map;
    }

    private static TupleShape Fill( Type formal, Dictionary<Type, TupleShape> map )
    {
        if ( formal.IsGenericParameter )
            return map.TryGetValue( formal, out var shape ) ? shape : null;

        if ( formal.IsByRef )
            return Fill( formal.GetElementType()!, map );

        if ( formal.HasElementType )
            return TupleShape.Create( null, [Fill( formal.GetElementType()!, map )] );

        return formal.IsGenericType
            ? TupleShape.Create( null, [.. TupleValue.TypesOf( formal ).Select( argument => Fill( argument, map ) )] )
            : null;
    }

    // Members, where the compiler that made them wrote the names in an attribute

    private static TupleShape OfMember( MemberInfo member, Type owner, TupleShape shape )
    {
        var declaring = member.DeclaringType!;

        var map = Map( declaring, View( declaring, owner ?? declaring, shape ) );

        return Definition( member ) switch
        {
            PropertyInfo property => Fill( property.PropertyType, property, map ),
            FieldInfo field => Fill( field.FieldType, field, map ),
            MethodInfo method => Fill( method.ReturnType, method.ReturnParameter, map ),
            _ => null
        };
    }

    /// <summary>
    /// The names in a static member of a type that the script writes with names.
    /// </summary>
    internal static TupleShape OfMember( MemberInfo member, TupleShape owner ) => OfMember( member, member.DeclaringType, owner );

    private static TupleShape Fill( Type formal, ICustomAttributeProvider declaration, Dictionary<Type, TupleShape> map )
    {
        var shape = Fill( formal, map );

        return HoldsTuple( formal ) && declaration.GetCustomAttributes( typeof( TupleElementNamesAttribute ), false ) is [TupleElementNamesAttribute { TransformNames: { } names }, ..]
            ? TupleShape.Overlay( shape, Decode( formal, names ) )
            : shape;
    }

    // The attribute lists the names of a tuple, then those of the tuples inside it

    private static TupleShape Decode( Type type, IList<string> names )
    {
        var at = 0;
        var shape = Read( type );
        return at == names.Count ? shape : null;

        TupleShape Read( Type current )
        {
            if ( current.IsByRef )
                return Read( current.GetElementType()! );

            if ( current.HasElementType )
                return TupleShape.Create( null, [Read( current.GetElementType()! )] );

            if ( !current.IsGenericType )
                return null;

            var arguments = current.GetGenericArguments();
            string[] own = null;

            if ( TupleValue.CountOf( current ) is > 0 and var count )
            {
                own = [.. names.Skip( at ).Take( count )];
                at += count;

                if ( own.Length < count )
                    return null;
            }

            // The "Rest" of a long tuple is listed again, without names

            return TupleShape.OfArguments( current, [.. arguments.Select( Read )], own );
        }
    }

    private static T Definition<T>( T member ) where T : MemberInfo
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        return member.DeclaringType is { IsGenericType: true, IsGenericTypeDefinition: false } declaring
            ? (T) declaring.GetGenericTypeDefinition().GetMembers( All ).First( candidate => candidate.HasSameMetadataDefinitionAs( member ) )
            : member;
    }

    // Calls

    internal static TupleShape OfCall( MethodCallExpression call, TupleShape[] typeArguments )
    {
        if ( !HoldsTuple( call.Type ) )
            return null;

        var method = OpenMethod( call.Method );
        var map = Learn( method, call.Method.DeclaringType, call.Object, call.Arguments, typeArguments, call.Arguments.Count );

        return Fill( method.ReturnType, method.ReturnParameter, map );
    }

    private static MethodInfo OpenMethod( MethodInfo method ) =>
        Definition( method.IsGenericMethod ? method.GetGenericMethodDefinition() : method );

    /// <summary>
    /// The names in a parameter, as far as the arguments before the last one say what they are.
    /// </summary>
    private static (Type Formal, TupleShape Shape) OfParameter( MethodBase candidate, int index, Expression argument, bool learns = true )
    {
        var site = SiteOf( argument );
        var at = site == null ? index : IndexOf( site.Arguments, argument );
        var isExtension = at < index;

        var method = candidate is MethodInfo info ? OpenMethod( info ) : Definition( candidate );
        var parameters = method.GetParameters();

        if ( parameters.Length == 0 )
            return (typeof( void ), null);

        var parameter = parameters[Math.Min( index, parameters.Length - 1 )];

        IReadOnlyList<Expression> args = site == null || !learns ? [] : isExtension ? [site.Target, .. site.Arguments] : site.Arguments;

        var map = Learn( method, candidate.DeclaringType, isExtension || method.IsStatic ? null : site?.Target, args, site?.TypeArguments, index );

        return (parameter.ParameterType, Fill( parameter.ParameterType, parameter, map ));
    }

    private static int IndexOf( IReadOnlyList<Expression> args, Expression argument )
    {
        for ( var i = 0; i < args.Count; i++ )
        {
            if ( args[i] == argument )
                return i;
        }

        return -1;
    }

    /// <summary>
    /// The names in the parameters of a lambda that is given to a method.
    /// </summary>
    internal static TupleShape[] OfLambdaParameters( MethodBase method, int index, UntypedLambdaExpression lambda )
    {
        var (formal, shape) = OfParameter( method, index, lambda );
        return OfDelegateParameters( formal, shape );
    }

    internal static TupleShape OfByRef( MethodBase method, int index, ByRefArgumentExpression argument ) => OfParameter( method, index, argument ).Shape;

    // An Expression<Func<...>> has the names of its Func

    private static (Type Type, TupleShape Shape) OfTree( Type type, TupleShape shape ) =>
        ExpressionTree.IsTree( type ) ? (type.GetGenericArguments()[0], shape?.Parts[0]) : (type, shape);

    internal static TupleShape[] OfDelegateParameters( Type type, TupleShape shape )
    {
        (type, shape) = OfTree( type, shape );

        if ( !typeof( Delegate ).IsAssignableFrom( type ) )
            return null;

        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        var map = Map( type, shape );

        return definition.GetMethod( "Invoke" ) is { } invoke
            ? [.. invoke.GetParameters().Select( parameter => Fill( parameter.ParameterType, parameter, map ) )]
            : null;
    }

    private static TupleShape OfDelegateResult( Type type, TupleShape shape )
    {
        (type, shape) = OfTree( type, shape );

        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;

        return typeof( Delegate ).IsAssignableFrom( type ) && definition.GetMethod( "Invoke" ) is { } invoke
            ? Fill( invoke.ReturnType, invoke.ReturnParameter, Map( type, shape ) )
            : null;
    }

    private static TupleShape OfLambda( LambdaExpression lambda )
    {
        if ( !lambda.Type.IsGenericType )
            return null;

        var definition = lambda.Type.GetGenericTypeDefinition();
        var map = new Dictionary<Type, TupleShape>();

        LearnLambda( definition, lambda, map );

        return TupleShape.Create( null, [.. definition.GetGenericArguments().Select( argument => map.TryGetValue( argument, out var shape ) ? shape : null )] );
    }

    // The names in the type arguments of a call. What the script writes comes first, then the values,
    // and then the lambdas before "end", because each one can depend on those before it.

    private static Dictionary<Type, TupleShape> Learn( MethodBase method, Type declaring, Expression target, IReadOnlyList<Expression> args, TupleShape[] typeArguments, int end )
    {
        var map = target == null ? [] : Map( declaring, View( declaring, target.Type, Of( target ) ) );

        if ( typeArguments != null && method.IsGenericMethodDefinition )
        {
            var own = method.GetGenericArguments();

            for ( var i = 0; i < own.Length && i < typeArguments.Length; i++ )
                map[own[i]] = typeArguments[i];

            return map;
        }

        var parameters = method.GetParameters();
        var count = Math.Min( args.Count, parameters.Length );
        var values = new Dictionary<Type, TupleShape>();

        for ( var i = 0; i < count; i++ )
        {
            if ( args[i] is { } value and not (LambdaExpression or TargetTypedExpression) && !IsNothing( value ) )
                Learn( parameters[i].ParameterType, value.Type, Of( value ), values, agree: true );
        }

        foreach ( var (parameter, shape) in values )
            map.TryAdd( parameter, shape );

        for ( var i = 0; i < count && i < end; i++ )
        {
            if ( (args[i] is UntypedLambdaExpression untyped ? untyped.Last : args[i] as LambdaExpression) is { } lambda )
                LearnLambda( parameters[i].ParameterType, lambda, map );
        }

        return map;
    }

    private static void LearnLambda( Type formal, LambdaExpression lambda, Dictionary<Type, TupleShape> map )
    {
        if ( ExpressionTree.DelegateOf( formal )?.GetMethod( "Invoke" ) is not { } invoke )
            return;

        var parameters = invoke.GetParameters();

        for ( var i = 0; i < parameters.Length && i < lambda.Parameters.Count; i++ )
            Learn( parameters[i].ParameterType, lambda.Parameters[i].Type, Of( lambda.Parameters[i] ), map, agree: false );

        Learn( invoke.ReturnType, lambda.ReturnType, Of( ScriptLambda.BodyOf( lambda ) ), map, agree: false );
    }

    private static void Learn( Type formal, Type actual, TupleShape shape, Dictionary<Type, TupleShape> map, bool agree )
    {
        if ( !HoldsTuple( actual ) )
            return;

        if ( formal.IsGenericParameter )
        {
            if ( !map.TryAdd( formal, shape ) && agree )
                map[formal] = TupleShape.Agree( map[formal], shape );

            return;
        }

        if ( formal.IsByRef )
        {
            Learn( formal.GetElementType()!, actual.IsByRef ? actual.GetElementType()! : actual, shape, map, agree );
            return;
        }

        if ( actual.IsArray )
        {
            var element = formal.IsArray ? formal.GetElementType() : formal.IsGenericType && formal.GetGenericArguments() is [var only] ? only : null;

            if ( element != null )
                Learn( element, actual.GetElementType()!, shape?.Parts[0], map, agree );

            return;
        }

        if ( !formal.IsGenericType || FindGeneric( actual, formal.GetGenericTypeDefinition() ) is not { } view )
            return;

        var parts = View( view, actual, shape )?.Parts;
        var (formals, actuals) = (TupleValue.TypesOf( formal ), TupleValue.TypesOf( view ));

        for ( var i = 0; i < formals.Length && formals.Length == actuals.Length; i++ )
            Learn( formals[i], actuals[i], parts?[i], map, agree );
    }

    // Names that a script writes

    /// <summary>
    /// The field that a name or an Item9 of a tuple stands for, or null when it has none.
    /// </summary>
    internal static MemberExpression FindField( Expression tuple, string name ) =>
        TupleValue.FindField( tuple, FindField( Of( tuple ), name ) ?? name );

    /// <summary>
    /// The same as the name of a field, or null when the script didn't give the name.
    /// </summary>
    internal static string FindField( TupleShape shape, string name ) =>
        shape?.Names != null && Array.IndexOf( shape.Names, name ) is >= 0 and var index ? $"Item{index + 1}" : null;

    /// <summary>
    /// What is wrong with a name in this place, or null.
    /// </summary>
    internal static string FindMistake( IReadOnlyList<string> before, string name )
    {
        if ( before.Contains( name ) )
            return $"The name '{name}' is used twice in this tuple.";

        if ( name is "Rest" or "CompareTo" or "Deconstruct" or "Equals" or "GetHashCode" or "ToString" )
            return $"'{name}' can't name a value of a tuple, because every tuple has a member with that name.";

        return name.StartsWith( "Item" ) && int.TryParse( name[4..], out var place ) && place > 0 && name == $"Item{place}" && place != before.Count + 1
            ? $"'{name}' can only name the value in place {place}."
            : null;
    }
}

/// <summary>
/// The names inside a type: those of a tuple, and those inside each of its type arguments. An array
/// has one part, for its elements. A tuple has one for each value, however .NET nests them.
/// </summary>
internal sealed class TupleShape
{
    public string[] Names { get; }
    public TupleShape[] Parts { get; }

    private TupleShape( string[] names, TupleShape[] parts ) => (Names, Parts) = (names, parts);

    public static TupleShape Create( string[] names, TupleShape[] parts )
    {
        if ( names != null && Array.TrueForAll( names, name => name == null ) )
            names = null;

        return names == null && Array.TrueForAll( parts, part => part == null ) ? null : new( names, parts );
    }

    /// <summary>
    /// The same from the shapes of the type arguments, where a long tuple has one for all the values in "Rest".
    /// </summary>
    public static TupleShape OfArguments( Type type, TupleShape[] arguments, string[] names = null ) =>
        Create( names, TupleValue.Flatten( type, arguments, rest => rest?.Parts ) );

    public static TupleShape Agree( TupleShape one, TupleShape other )
    {
        if ( one == null || other == null || one.Parts.Length != other.Parts.Length )
            return null;

        return Create(
            one.Names == null || other.Names == null ? null : [.. one.Names.Zip( other.Names, ( a, b ) => a == b ? a : null )],
            [.. one.Parts.Zip( other.Parts, Agree )] );
    }

    public static TupleShape Overlay( TupleShape under, TupleShape over )
    {
        if ( under == null || over == null )
            return over ?? under;

        return new( over.Names ?? under.Names, [.. under.Parts.Zip( over.Parts, Overlay )] );
    }

    public static bool AreEqual( TupleShape one, TupleShape other )
    {
        if ( one == null || other == null )
            return one == other;

        return one.Parts.Length == other.Parts.Length &&
            (one.Names ?? []).SequenceEqual( other.Names ?? [] ) &&
            one.Parts.Zip( other.Parts, AreEqual ).All( equal => equal );
    }
}

/// <summary>
/// A type as a script writes it, with the names of its tuples: List&lt;( int id, string name )&gt;.
/// </summary>
internal readonly record struct NamedType( Type Type, TupleShape Shape );

/// <summary>
/// What an argument that has no type yet is given to.
/// </summary>
internal sealed record CallSite( Expression Target, IReadOnlyList<Expression> Arguments, TupleShape[] TypeArguments );

/// <summary>
/// The names that are written in a tuple, and where they are. The ones it takes from its values are left out.
/// </summary>
internal sealed record TupleLiteral( XsContext Context, string[] Names, int[] Offsets )
{
    public void WarnUnless( string[] declared )
    {
        for ( var i = 0; i < Names.Length; i++ )
        {
            var name = declared?[i];

            if ( Names[i] == null || Names[i] == name )
                continue;

            Context?.Warnings?.Add( Offsets[i], $"The name '{Names[i]}' is ignored, because this value {(name == null ? "has no name" : $"is '{name}'")} where the tuple goes. The values go by their place." );
            return;
        }
    }
}
