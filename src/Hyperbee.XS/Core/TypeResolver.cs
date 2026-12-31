using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.Collections;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Internal;

namespace Hyperbee.XS.Core;

public interface ITypeResolver
{
    Type ResolveType( string typeName );
    MethodInfo ResolveMethod( Type type, string methodName, IReadOnlyList<Type> typeArgs, IReadOnlyList<Expression> args );
    MemberInfo ResolveMember( Type type, string memberName );
}
public interface ITypeRewriter
{
    Expression RewriteIndexerExpression( Expression targetExpression, IReadOnlyList<Expression> indexes );
    Expression RewriteMemberExpression( Expression targetExpression, string name, IReadOnlyList<Type> typeArgs, IReadOnlyList<Expression> args );
}

// The collection has indexes, and they can't be these

internal sealed class WrongIndexException( string message ) : InvalidOperationException( message );

public class TypeResolver : ITypeResolver, ITypeRewriter
{
    public ReferenceManager ReferenceManager { get; }

    private readonly ConcurrentDictionary<string, Type> _typeCache = [];
    private readonly ConcurrentDictionary<GenericMethodKey, MethodInfo> _genericResolutionCache = [];

    private readonly ConcurrentDictionary<string, OrderedSet<MethodInfo>> _extensionMethodCache = [];
    private readonly OrderedSet<Assembly> _extensionAssemblyCache = [];

    private static readonly Dictionary<Type, HashSet<Type>> WideningConversions = new()
    {
        { typeof(byte), [typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal)] },
        { typeof(sbyte), [typeof(short), typeof(int), typeof(long), typeof(float), typeof(double), typeof(decimal)] },
        { typeof(short), [typeof(int), typeof(long), typeof(float), typeof(double), typeof(decimal)] },
        { typeof(ushort), [typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal)] },
        { typeof(int), [typeof(long), typeof(float), typeof(double), typeof(decimal)] },
        { typeof(uint), [typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal)] },
        { typeof(long), [typeof(float), typeof(double), typeof(decimal)] },
        { typeof(ulong), [typeof(float), typeof(double), typeof(decimal)] },
        { typeof(char), [typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal)] },
        { typeof(float), [typeof(double)] }
    };

    public static TypeResolver Create( ReferenceManager referenceManager )
    {
        var typeResolver = new TypeResolver( referenceManager );

        typeResolver.RegisterExtensionMethods( referenceManager.Assemblies );

        return typeResolver;
    }

    public static TypeResolver Create( params Assembly[] references )
    {
        return Create( ReferenceManager.Create( references ) );
    }

    public TypeResolver( ReferenceManager referenceManager )
    {
        ThrowIf.Null( referenceManager );

        ReferenceManager = referenceManager;
    }

    public virtual Type ResolveType( string typeName )
    {
        return _typeCache.GetOrAdd( typeName, _ =>
        {
            var type = GetTypeFromKeyword( typeName );

            if ( type != null )
                return type;

            // SpinLock is the public type, and not the hidden one with that name inside another

            var types = ReferenceManager.Assemblies
                .SelectMany( GetLoadableTypes )
                .Where( compare => compare.Name == typeName || compare.FullName == typeName )
                .ToArray();

            return types.FirstOrDefault( found => found.FullName == typeName )
                ?? types.FirstOrDefault( found => found.IsVisible && !found.IsNested )
                ?? types.FirstOrDefault( found => found.IsVisible )
                ?? types.FirstOrDefault()

                // These names are newer than the others, so a type that the host calls so comes first
                ?? typeName switch { "nint" => typeof( nint ), "nuint" => typeof( nuint ), _ => null }

                // A lambda can always go to a method that reads it, also when the host doesn't reference the type
                ?? (typeName == typeof( Expression<> ).Name || typeName == typeof( Expression<> ).FullName ? typeof( Expression<> ) : null);
        } );

        static Type GetTypeFromKeyword( string typeName )
        {
            // Mapping of C# keywords to their corresponding types
            return typeName switch
            {
                "int" => typeof( int ),
                "double" => typeof( double ),
                "string" => typeof( string ),
                "bool" => typeof( bool ),
                "float" => typeof( float ),
                "decimal" => typeof( decimal ),
                "object" => typeof( object ),
                "byte" => typeof( byte ),
                "char" => typeof( char ),
                "short" => typeof( short ),
                "long" => typeof( long ),
                "uint" => typeof( uint ),
                "ushort" => typeof( ushort ),
                "ulong" => typeof( ulong ),
                "sbyte" => typeof( sbyte ),
                "void" => typeof( void ),
                _ => null, // Return null for unknown types
            };
        }
    }

    public virtual MethodInfo ResolveMethod( Type type, string methodName, IReadOnlyList<Type> typeArgs, IReadOnlyList<Expression> args )
    {
        // Pay( 1 ) finds a Pay( Money ) that converts from a decimal, when nothing else fits

        return NumberStep.Try( () => FindMethod( type, methodName, typeArgs, args ) );
    }

    private MethodInfo FindMethod( Type type, string methodName, IReadOnlyList<Type> typeArgs, IReadOnlyList<Expression> args )
    {
        // The conversions that only a constant, a lambda or "params" needs are tried when nothing
        // else matches, so they never take a call from a method that fits as it is.

        // They can also settle a call that is ambiguous without them.

        typeArgs ??= [];

        var ambiguous = false;

        // An argument that takes its type from the parameter has none to look at yet, and neither has the
        // result of () => x ? 1 : "a". A Task<int> is a Task too, and only comparing the arguments finds the
        // method that keeps its result. A list is an object[] sooner than one object.
        var method = args.Any( arg => arg is MissingArgumentExpression || TargetTypedExpression.Find( arg ) != null || arg != null && (HoldsTaskResult( arg.Type ) || ListValue.IsList( arg )) )
            ? null
            : ResolveMethod( type, methodName, typeArgs, args, extended: false, out ambiguous );

        if ( method == null || ambiguous || WidensConstant( method ) )
        {
            var other = ResolveMethod( type, methodName, typeArgs, args, extended: true, out var stillAmbiguous );

            if ( other != null && (method == null || ambiguous || !stillAmbiguous) )
                (method, ambiguous) = (other, stillAmbiguous);
        }

        if ( method == null && args.Any( MayBecomeSpan ) )
            method = ResolveMethod( type, methodName, typeArgs, args, extended: true, out ambiguous, toSpans: true );

        return ambiguous
            ? throw new AmbiguousMatchException( $"Ambiguous match for method '{methodName}'." )
            : method;

        // Math.Max( 1, someUint ) is for a uint, not for the long that both widen to
        bool WidensConstant( MethodInfo candidate )
        {
            if ( IsExtensionCall( candidate, type ) )
                return false;

            var parameters = candidate.GetParameters();

            for ( var i = 0; i < args.Count && i < parameters.Length; i++ )
            {
                if ( IsWholeConstant( args[i] ) && IsWideningConversion( args[i].Type, parameters[i].ParameterType ) )
                    return true;
            }

            return false;
        }

        static bool IsWholeConstant( Expression arg ) => ImplicitConversion.TryGetInteger( arg, out _ ) ||
            arg is BinaryExpression or UnaryExpression && (arg.Type == typeof( int ) || arg.Type == typeof( long )) && XsParser.ResultOfConstant( arg ) != null;
    }

    // An array, text or a span can go to a span

    private static bool MayBecomeSpan( Expression arg ) => arg != null && (arg.Type.IsSZArray || arg.Type == typeof( string ) || SpanItems.TypeOf( arg.Type ) != null);

    // .NET calls a span an object, but it can't be one

    private static bool IsBoxedSpan( Type type, Type target ) => type.IsByRefLike && !target.IsByRefLike;

    private static bool HoldsTaskResult( Type type ) =>
        type.IsArray ? HoldsTaskResult( type.GetElementType()! )
        : type.IsGenericType && (type.GetGenericTypeDefinition() == typeof( Task<> ) || type.GetGenericArguments().Any( HoldsTaskResult ));

    private MethodInfo ResolveMethod( Type type, string methodName, IReadOnlyList<Type> typeArgs, IReadOnlyList<Expression> args, bool extended, out bool ambiguousMatch, bool toSpans = false )
    {
        var candidateMethods = GetCandidateMethods( methodName, type );
        var callerTypes = GetCallerTypes( type, args );

        MethodInfo bestMatch = null;
        ambiguousMatch = false;

        foreach ( var candidate in candidateMethods )
        {
            var isExtension = IsExtensionCall( candidate, type );

            var argumentTypes = isExtension ? callerTypes : callerTypes[1..]; // extension methods have the first argument as the caller
            MethodInfo method = candidate;

            if ( args is OrderedArguments ordered && !ordered.Fits( candidate.GetParameters().Skip( isExtension ? 1 : 0 ) ) )
                continue;

            // list.Reverse<int>() is not the Reverse of List<T>, which has no type arguments
            if ( typeArgs.Count > 0 && !candidate.IsGenericMethodDefinition )
                continue;

            if ( candidate.IsGenericMethodDefinition &&
                 !TryResolveGenericDefinition( candidate, typeArgs, argumentTypes, isExtension ? [null, .. args] : args, out method ) )
            {
                continue;
            }

            var parameters = method.GetParameters();

            for ( var i = 0; i < args.Count; i++ )
            {
                if ( args[i] is UntypedLambdaExpression lambda )
                    lambda.ExpectNames( TupleNames.OfLambdaParameters( method, isExtension ? i + 1 : i, lambda ) );
            }

            var isApplicable = extended
                ? IsApplicableExtended( parameters, argumentTypes, isExtension ? [null, .. args] : args, toSpans )
                : IsApplicable( parameters, argumentTypes );

            if ( !isApplicable )
                continue;

            if ( bestMatch != null )
            {
                var compare = extended
                    ? CompareExtended( bestMatch, method, args, type )
                    : CompareMethods( bestMatch, method );

                switch ( compare )
                {
                    case > 0:
                        bestMatch = method;
                        ambiguousMatch = false;
                        break;
                    case 0:
                        ambiguousMatch = true;
                        break;
                }
            }
            else
            {
                bestMatch = method;
            }
        }

        return bestMatch;
    }

    public virtual MemberInfo ResolveMember( Type type, string memberName )
    {
        const BindingFlags BindingAttr = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        return WithInterfaces( type )
            .SelectMany( owner => owner.GetMember( memberName, BindingAttr ) )
            .FirstOrDefault();
    }

    public virtual Expression RewriteIndexerExpression( Expression targetExpression, IReadOnlyList<Expression> indexes )
    {
        var indexers = WithInterfaces( targetExpression.Type )
            .SelectMany( owner => owner.GetProperties() )
            .Where( p => p.GetIndexParameters().Length == indexes.Count )
            .ToArray();

        if ( indexers.Length == 0 )
        {
            if ( !targetExpression.Type.IsArray )
                throw new InvalidOperationException( $"A '{targetExpression.Type}' has no elements to get with [ ]." );

            foreach ( var index in indexes )
                TargetTypedExpression.ThrowIfNoTarget( index );

            var rank = targetExpression.Type.GetArrayRank();

            if ( rank != indexes.Count )
                throw new InvalidOperationException( $"This array has {rank} dimension{(rank == 1 ? "" : "s")}, but was given {indexes.Count} index{(indexes.Count == 1 ? "" : "es")}." );

            try
            {
                return Expression.ArrayAccess( targetExpression, indexes.Select( XsParser.FromNative ).Select( ToArrayIndex ) );
            }
            catch ( Exception exception ) when ( exception is not SyntaxException && ScriptError.IsMistake( exception ) )
            {
                throw new WrongIndexException( $"The index of an array has to be a whole number, but this is {Describe( indexes.Select( index => index.Type ) )}." );
            }
        }

        // Find the best match based on parameter types
        var indexer = indexers.FirstOrDefault( p =>
                p.GetIndexParameters()
                    .Select( param => param.ParameterType )
                    .SequenceEqual( indexes.Select( i => i.Type ) ) )
            ?? NumberStep.Try( () => Array.Find( indexers, Takes ) );

        if ( indexer == null )
        {
            foreach ( var index in indexes )
                TargetTypedExpression.ThrowIfNoTarget( index );

            throw new WrongIndexException( $"The indexer of '{targetExpression.Type}' can't be used with {Describe( indexes.Select( index => index.Type ) )}." );
        }

        if ( SpanItems.TypeOf( targetExpression.Type ) != null )
            return SpanItems.Item( targetExpression, ImplicitConversion.ConvertOrKeep( indexes[0], typeof( int ) ) );

        // An expression tree can't hold a reference to an item

        if ( indexer.PropertyType.IsByRef )
            throw new InvalidOperationException( $"The items of a '{targetExpression.Type}' can't be used one by one in a script. Copy the items first, as in 'ToArray()'." );

        return Expression.Property( targetExpression, indexer, indexer.GetIndexParameters()
            .Zip( indexes, ( param, index ) => ImplicitConversion.ConvertInStepsOrKeep( index, param.ParameterType ) ) );

        bool Takes( PropertyInfo property ) =>
            property.GetIndexParameters()
                .Zip( indexes, ( param, index ) => ImplicitConversion.TryConvert( index, param.ParameterType, out _ ) )
                .All( converts => converts );

        // Any whole number can be the index of an array. One that is too large for an int is an error, and not
        // another item.
        static Expression ToArrayIndex( Expression index ) => Type.GetTypeCode( index.Type ) switch
        {
            _ when index.Type.IsEnum => index,
            TypeCode.Int64 or TypeCode.UInt64 when index is not ConstantExpression => Expression.ConvertChecked( index, typeof( int ) ),
            >= TypeCode.Char and <= TypeCode.UInt64 when index.Type != typeof( int ) => ImplicitConversion.ConvertNumber( index, typeof( int ) ),
            _ => index
        };
    }

    public virtual Expression RewriteMemberExpression( Expression targetExpression, string name, IReadOnlyList<Type> typeArgs, IReadOnlyList<Expression> args )
    {
        var type = TypeOf( targetExpression );

        // method

        if ( args != null )
        {
            var method = ResolveMethod( type, name, typeArgs, args );

            if ( method == null && args.OfType<UntypedLambdaExpression>().FirstOrDefault( lambda => lambda.Error != null ) is { } wrong )
                throw wrong.Error;

            // The result of the lambda in list.Select( x => x > 0 ? 1 : "a" ) has no type

            if ( method == null && args.Select( FindResult ).FirstOrDefault( result => result != null ) is { } untyped )
                throw untyped.NoTarget();

            // A span has no methods of an object: it can't be one

            if ( method == null || type.IsByRefLike && method.DeclaringType!.IsAssignableFrom( type ) && method.DeclaringType != type )
                throw NoMethod( type, name, args );

            var arguments = ConvertArguments( method, IsExtensionCall( method, type ) ? [targetExpression, .. args] : args );

            return method.IsStatic
                ? Expression.Call( method, arguments )
                : Expression.Call( targetExpression, method, arguments );
        }

        // property or field

        var member = ResolveMember( type, name );

        if ( member == null )
            throw NoMember( type, name );

        // a static member takes no instance: the target names its type

        return member switch
        {
            PropertyInfo property => Expression.Property( (property.GetMethod ?? property.SetMethod)!.IsStatic ? null : targetExpression, property ),
            FieldInfo field => Expression.Field( field.IsStatic ? null : targetExpression, field ),
            _ => throw new InvalidOperationException( $"Member '{name}' is not a property or field." )
        };
    }

    private InvalidOperationException NoMethod( Type type, string name, IReadOnlyList<Expression> args )
    {
        return GetCandidateMethods( name, type ).Any( method => !IsExtensionCall( method, type ) || TakesInstance( method.GetParameters()[0].ParameterType, type ) )
            ? new InvalidOperationException( $"The method '{name}' of '{type}' can't be called with {DescribeArguments( args )}.{WhyNotLambda()}" )
            : new InvalidOperationException( $"Method '{name}' not found on type '{type}'.{SuggestMember( type, name )}" );

        // What a lambda gives, when that is the only thing wrong with it

        string WhyNotLambda()
        {
            for ( var i = 0; i < args.Count; i++ )
            {
                if ( args[i] is not UntypedLambdaExpression { Last.ReturnType: var given } lambda )
                    continue;

                var expected = GetCandidateMethods( name, type )
                    .Select( method => method.GetParameters().Skip( IsExtensionCall( method, type ) ? 1 : 0 ).Skip( i ).FirstOrDefault()?.ParameterType )
                    .Select( parameter => parameter == null ? null : ExpressionTree.DelegateOf( parameter )?.GetMethod( "Invoke" ) )
                    .Where( invoke => invoke != null && invoke.GetParameters().Length == lambda.ParameterCount )
                    .Select( invoke => invoke.ReturnType )
                    .Distinct()
                    .ToArray();

                if ( expected is [{ ContainsGenericParameters: false } only] && only != given )
                    return $" '{lambda}' gives a '{given}', but it has to give a '{only}'.";
            }

            return "";
        }
    }

    // Whether an extension method is one of this type: Select is one of a list, and not of an int

    private static bool TakesInstance( Type parameter, Type type ) => parameter.IsGenericParameter || parameter.IsArray && type.IsArray || (parameter.ContainsGenericParameters
        ? parameter.IsGenericType && type.GetInterfaces().Append( type ).Any( candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == parameter.GetGenericTypeDefinition() )
        : parameter.IsAssignableFrom( type ));

    /// <summary>
    /// The types of arguments, as an error shows them. A null is one that is not known.
    /// </summary>
    private static TargetTypedExpression FindResult( Expression arg ) => arg switch
    {
        UntypedLambdaExpression lambda => lambda.Result,
        LambdaExpression => TargetTypedExpression.Find( arg ),
        _ => null
    };

    internal static string DescribeArguments( IEnumerable<Expression> arguments )
    {
        var texts = arguments
            .Where( argument => argument is not MissingArgumentExpression )
            .Select( argument => argument switch
            {
                UntypedLambdaExpression => $"'{argument}'",
                ByRefArgumentExpression { Keyword: var keyword, DeclaredType: var declared } => declared == null ? $"'{keyword}'" : $"'{keyword} {declared}'",
                UntypedListExpression { Items.Count: 0 } => "'[]'",
                UntypedListExpression => "'[...]'",
                TargetTypedExpression => "a value without a type",
                _ => $"'{argument.Type}'"
            } )
            .ToArray();

        return texts.Length == 0 ? "no arguments" : string.Join( ", ", texts );
    }

    internal InvalidOperationException NoMember( Type type, string name ) => new( $"Member '{name}' not found on type '{type}'.{SuggestMember( type, name )}" );

    private string SuggestMember( Type type, string name )
    {
        if ( AnonymousTypes.IsFunction( type ) || type.IsPointer )
            return "";

        // The number of items has two names

        var members = WithInterfaces( type )
            .SelectMany( owner => owner.GetMembers( BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static ) )
            .Where( member => member is PropertyInfo { Name: not "Item" } or FieldInfo or MethodInfo { IsSpecialName: false } )
            .Select( member => member.Name )
            .Concat( _extensionMethodCache
                .Where( methods => methods.Value.Any( method => TakesInstance( method.GetParameters()[0].ParameterType, type ) ) )
                .Select( methods => methods.Key )
                .OrderBy( method => method, StringComparer.Ordinal ) )
            .Distinct()
            .ToArray();

        var other = name is "Length" or "Size" && Array.IndexOf( members, "Count" ) >= 0 ? "Count"
            : name is "Count" or "Size" && Array.IndexOf( members, "Length" ) >= 0 ? "Length"
            : null;

        return other != null ? $" Did you mean '{other}'?" : Suggestion.For( name, members );
    }

    internal static readonly string[] Keywords =
    [
        "bool", "byte", "char", "decimal", "double", "float", "int", "long", "nint", "nuint", "object", "sbyte", "short", "string", "uint", "ulong", "ushort", "void"
    ];

    private string[] _typeNames;

    /// <summary>
    /// The names of the types that a script can use, without their type arguments.
    /// </summary>
    internal string[] GetTypeNames() => _typeNames ??=
    [
        .. ReferenceManager.Assemblies
            .SelectMany( GetLoadableTypes )
            .Where( type => type.IsPublic )
            .Select( type => type.Name.Split( '`' )[0] )
            .Distinct()
            .OrderBy( name => name, StringComparer.Ordinal )
    ];

    internal bool HasType( string name ) => ResolveType( name ) != null || Array.BinarySearch( GetTypeNames(), name, StringComparer.Ordinal ) >= 0;

    internal static string Describe( IEnumerable<Type> types )
    {
        var names = types.Select( type => type == null ? "?" : $"'{type}'" ).ToArray();
        return names.Length == 0 ? "no arguments" : string.Join( ", ", names );
    }

    // An extension method can also be called as the static method it is: Enumerable.Count( list )
    private static bool IsExtensionCall( MethodInfo method, Type type ) =>
        method.DeclaringType != type && method.IsDefined( typeof( ExtensionAttribute ), false );

    /// <summary>
    /// Finds the constructor that C# would call. Returns null when there is none.
    /// </summary>
    internal static ConstructorInfo ResolveConstructor( Type type, IReadOnlyList<Expression> args ) =>
        NumberStep.Try( () => FindConstructor( type, args ) );

    private static ConstructorInfo FindConstructor( Type type, IReadOnlyList<Expression> args, bool toSpans = false )
    {
        var types = GetCallerTypes( type, args )[1..].ToArray();
        var constructors = type.GetConstructors();

        // GetConstructor would widen the arguments too, and calls some of the choices ambiguous
        var exact = args is OrderedArguments ? null : constructors.FirstOrDefault( constructor =>
            constructor.GetParameters().Select( parameter => parameter.ParameterType ).SequenceEqual( args.Select( arg => arg.Type ) ) );

        if ( exact != null )
            return exact;

        ConstructorInfo best = null;
        var ambiguous = false;

        foreach ( var constructor in constructors )
        {
            if ( args is OrderedArguments ordered && !ordered.Fits( constructor.GetParameters() ) )
                continue;

            if ( !IsApplicableExtended( constructor.GetParameters(), types, args, toSpans ) )
                continue;

            var compare = best == null ? 1 : CompareExtended( best, constructor, args, type );

            if ( compare > 0 )
                best = constructor;

            ambiguous = compare == 0 || ambiguous && compare < 0;
        }

        // As for a method, an argument goes to a span only when nothing else takes it

        if ( best == null && !toSpans && args.Any( MayBecomeSpan ) )
            return FindConstructor( type, args, toSpans: true );

        return ambiguous ? throw new AmbiguousMatchException( $"Ambiguous match for a constructor of type '{type.Name}'." ) : best;
    }

    /// <summary>
    /// Converts the arguments of a call to the types of its parameters, gathers the ones that
    /// "params" takes into an array, and adds the defaults of the ones left out.
    /// </summary>
    internal static IReadOnlyList<Expression> ConvertArguments( MethodBase method, IReadOnlyList<Expression> args )
    {
        if ( method == null )
            return args;

        var parameters = method.GetParameters();
        var isExpanded = IsParams( parameters ) && !IsNormalForm( parameters, args );
        var single = isExpanded ? parameters.Length - 1 : parameters.Length;

        if ( !isExpanded && args.Count > parameters.Length )
            return args; // the call says that there are too many

        var result = new Expression[parameters.Length];

        for ( var i = 0; i < single; i++ )
        {
            if ( i < args.Count && args[i] is MissingArgumentExpression )
            {
                result[i] = DefaultArgument( parameters[i] );
                continue;
            }

            if ( i < args.Count && args[i] is UntypedLambdaExpression lambda )
                lambda.ExpectNames( TupleNames.OfLambdaParameters( method, i, lambda ) );
            else if ( i < args.Count && args[i] is ByRefArgumentExpression byRef )
                byRef.ExpectNames( TupleNames.OfByRef( method, i, byRef ) );

            if ( i < args.Count )
            {
                var type = TargetType( parameters[i], args[i] );
                TupleNames.ExpectArgument( method, i, args[i], type, isElement: false );
                result[i] = ConvertArgument( args[i], type );
            }
            else if ( parameters[i].HasDefaultValue )
                result[i] = DefaultArgument( parameters[i] );
            else
                throw new ArgumentException( $"Missing required parameter: {parameters[i].Name}" );
        }

        if ( isExpanded )
        {
            var elementType = parameters[^1].ParameterType.GetElementType()!;

            for ( var i = single; i < args.Count; i++ )
                TupleNames.ExpectArgument( method, i, args[i], elementType, isElement: true );

            result[^1] = Expression.NewArrayInit( elementType, args.Skip( single ).Select( arg => ConvertArgument( arg, elementType ) ) );
        }

        return result;

        static Expression ConvertArgument( Expression arg, Type type )
        {
            if ( arg is ByRefArgumentExpression argument )
                return argument.Bind( type.GetElementType()! );

            if ( ImplicitConversion.TryConvertInSteps( arg, type, out var converted ) )
                return converted;

            TargetTypedExpression.ThrowIfNoTarget( arg );

            // A constant is matched by the type of its value, which can be more than the type it has
            return arg is ConstantExpression { Value: { } value } && type.IsInstanceOfType( value ) ? Expression.Convert( arg, type ) : arg;
        }

        // The default of a struct or an enum is stored as null or as a number
        static Expression DefaultArgument( ParameterInfo parameter )
        {
            var type = parameter.ParameterType;
            var value = parameter.DefaultValue;

            if ( value == null )
                return Expression.Default( type );

            var enumType = Nullable.GetUnderlyingType( type ) ?? type;

            return Expression.Constant( enumType.IsEnum ? Enum.ToObject( enumType, value ) : value, type );
        }
    }

    // An "in" parameter also takes a plain value
    private static Type TargetType( ParameterInfo parameter, Expression arg ) =>
        parameter.IsIn && parameter.ParameterType.IsByRef && arg is not (null or ByRefArgumentExpression)
            ? parameter.ParameterType.GetElementType()
            : parameter.ParameterType;

    private static bool IsParams( ParameterInfo[] parameters ) =>
        parameters.Length > 0 && parameters[^1].IsDefined( typeof( ParamArrayAttribute ), false );

    private static bool IsNormalForm( ParameterInfo[] parameters, IReadOnlyList<Expression> args ) =>
        args.Count == parameters.Length && ImplicitConversion.TryConvert( args[^1], parameters[^1].ParameterType, out _ );

    private static bool IsApplicableExtended( ParameterInfo[] parameters, ReadOnlySpan<Type> argumentTypes, IReadOnlyList<Expression> args, bool toSpans = false )
    {
        var isExpanded = IsParams( parameters ) && !IsNormalForm( parameters, args );
        var single = isExpanded ? parameters.Length - 1 : parameters.Length;

        if ( !isExpanded && argumentTypes.Length > parameters.Length )
            return false;

        for ( var i = 0; i < argumentTypes.Length; i++ )
        {
            if ( args[i] is MissingArgumentExpression )
            {
                if ( i >= single || !parameters[i].IsOptional )
                    return false;

                continue;
            }

            if ( args[i] is ByRefArgumentExpression byRef )
            {
                if ( i >= single || !byRef.Fits( parameters[i] ) )
                    return false;

                continue;
            }

            var type = i < single ? TargetType( parameters[i], args[i] ) : parameters[^1].ParameterType.GetElementType()!;

            if ( !Accepts( type, argumentTypes[i], args[i], toSpans ) )
                return false;
        }

        for ( var i = argumentTypes.Length; i < single; i++ )
        {
            if ( !parameters[i].IsOptional )
                return false;
        }

        return true;

        static bool Accepts( Type type, Type argumentType, Expression arg, bool toSpans ) =>
            TargetTypedExpression.Find( arg ) == null && argumentType != null && !IsBoxedSpan( argumentType, type ) && (type.IsAssignableFrom( argumentType ) || IsWideningConversion( argumentType, type )) ||
            arg != null && (toSpans || !ImplicitConversion.TryConvertToSpan( arg, type, out _ )) && ImplicitConversion.TryConvertTo( arg, type, out _ );
    }

    /// <summary>
    /// Negative when the first type is the better one for an argument, and 0 when neither is.
    /// </summary>
    internal static int CompareTargets( Expression arg, Type first, Type second )
    {
        if ( first == second )
            return 0;

        if ( !ImplicitConversion.IsNull( arg ) && (first == arg.Type || second == arg.Type) )
            return first == arg.Type ? -1 : 1;

        if ( ListValue.IsList( arg ) && ListValue.Compare( arg, first, second ) is var order and not 0 )
            return order;

        if ( first.IsAssignableFrom( second ) || IsWideningConversion( second, first ) )
            return 1;

        return second.IsAssignableFrom( first ) || IsWideningConversion( first, second ) ? -1 : 0;
    }

    // Negative when m1 is the better one for these arguments

    private static int CompareExtended( MethodBase m1, MethodBase m2, IReadOnlyList<Expression> args, Type type )
    {
        var p1 = Own( m1 );
        var p2 = Own( m2 );

        for ( var i = 0; i < args.Count; i++ )
        {
            var t1 = ParameterType( p1, i );
            var t2 = ParameterType( p2, i );

            if ( t1 == t2 || args[i] is MissingArgumentExpression )
                continue;

            var argType = args[i].Type;

            if ( t1 == argType || t2 == argType )
                return t1 == argType ? -1 : 1;

            if ( ListValue.IsList( args[i] ) && ListValue.Compare( args[i], t1, t2 ) is var order and not 0 )
                return order;

            // A lambda goes to the delegate that returns what it does, or what comes closest
            if ( ReturnType( t1 ) is { } r1 && ReturnType( t2 ) is { } r2 && r1 != r2 && LambdaReturnType( args[i], t1 ) is { } returned )
            {
                if ( r1 == returned || r2 == returned )
                    return r1 == returned ? -1 : 1;

                // An async block that gives an int is closer to a Task<double> than to a Task<object>
                if ( ResultType( r1 ) is { } result1 && ResultType( r2 ) is { } result2 && ResultType( returned ) != null )
                    (r1, r2) = (result1, result2);

                if ( IsCloser( r1, r2 ) != IsCloser( r2, r1 ) )
                    return IsCloser( r1, r2 ) ? -1 : 1;
            }

            if ( t1.IsAssignableFrom( t2 ) || IsWideningConversion( t2, t1 ) )
                return 1;

            if ( t2.IsAssignableFrom( t1 ) || IsWideningConversion( t1, t2 ) )
                return -1;

            // An array goes to a ReadOnlySpan sooner than to a Span, as in C#
            if ( SpanItems.TypeOf( t1 ) is { } item1 && SpanItems.TypeOf( t2 ) is { } item2 && item1 == item2 )
                return t1.GetGenericTypeDefinition() == typeof( ReadOnlySpan<> ) ? -1 : 1;

            // A lambda runs, unless only a method that reads it fits
            if ( args[i] is LambdaExpression or UntypedLambdaExpression && ExpressionTree.IsTree( t1 ) != ExpressionTree.IsTree( t2 ) && !HasOtherReceiver() )
                return ExpressionTree.IsTree( t1 ) ? 1 : -1;

            // C# prefers the signed type of two that take the same constant
            if ( IsUnsigned( t1 ) != IsUnsigned( t2 ) )
                return IsUnsigned( t1 ) ? 1 : -1;
        }

        // An IQueryable goes to Queryable.Where sooner than to Enumerable.Where

        if ( HasOtherReceiver() )
            return m1.GetParameters()[0].ParameterType.IsAssignableFrom( m2.GetParameters()[0].ParameterType ) ? 1 : -1;

        var isExpanded1 = IsExpanded( p1 );

        if ( isExpanded1 != IsExpanded( p2 ) )
            return isExpanded1 ? 1 : -1;

        if ( m1.IsGenericMethod != m2.IsGenericMethod )
            return m1.IsGenericMethod ? 1 : -1;

        // Max( Func<T, int> ) says more about its parameter than Max( Func<T, TResult> )
        if ( Generality( m1 ) != Generality( m2 ) )
            return Generality( m1 ).CompareTo( Generality( m2 ) );

        // More parameters of their own means fewer in "params"
        return p1.Length == p2.Length ? Depth( m2 ).CompareTo( Depth( m1 ) )
            : isExpanded1 ? p2.Length.CompareTo( p1.Length ) : p1.Length.CompareTo( p2.Length );

        // Whether both are extension methods, and one of them is for a type that the other one takes too

        bool HasOtherReceiver() =>
            m1 is MethodInfo info1 && m2 is MethodInfo info2 && IsExtensionCall( info1, type ) && IsExtensionCall( info2, type ) &&
            info1.GetParameters()[0].ParameterType is var r1 && info2.GetParameters()[0].ParameterType is var r2 &&
            r1.IsAssignableFrom( r2 ) != r2.IsAssignableFrom( r1 );

        static int Generality( MethodBase method )
        {
            return method is MethodInfo { IsGenericMethod: true } info
                ? info.GetGenericMethodDefinition().GetParameters().Sum( parameter => Count( parameter.ParameterType ) )
                : 0;

            static int Count( Type candidate ) =>
                candidate.IsGenericParameter ? 1
                : candidate.HasElementType ? Count( candidate.GetElementType()! )
                : candidate.IsGenericType ? candidate.GetGenericArguments().Sum( Count ) : 0;
        }

        ParameterInfo[] Own( MethodBase method ) =>
            method is MethodInfo info && IsExtensionCall( info, type ) ? method.GetParameters()[1..] : method.GetParameters();

        bool IsExpanded( ParameterInfo[] parameters ) => IsParams( parameters ) && !IsNormalForm( parameters, args );

        Type ParameterType( ParameterInfo[] parameters, int i ) =>
            IsExpanded( parameters ) && i >= parameters.Length - 1
                ? parameters[^1].ParameterType.GetElementType()!
                : parameters[i].ParameterType;

        static Type ReturnType( Type delegateType ) =>
            ExpressionTree.DelegateOf( delegateType )?.GetMethod( "Invoke" )?.ReturnType;

        static Type LambdaReturnType( Expression arg, Type delegateType ) => arg switch
        {
            LambdaExpression lambda => lambda.ReturnType,
            UntypedLambdaExpression lambda when lambda.GetParameterTypes( delegateType ) is { } types => lambda.GetReturnType( types ),
            _ => null
        };

        static Type ResultType( Type task ) =>
            task.IsGenericType && task.GetGenericTypeDefinition() == typeof( Task<> ) ? task.GetGenericArguments()[0] : null;

        // Anything beats no value, and int beats int? and long
        static bool IsCloser( Type one, Type other ) =>
            one != typeof( void ) && (other == typeof( void ) || other.IsAssignableFrom( one ) || IsWideningConversion( one, other ) ||
                Nullable.GetUnderlyingType( other ) is { } inner && (inner == one || IsWideningConversion( Nullable.GetUnderlyingType( one ) ?? one, inner )));

        // Run( Func<Task<T>> ) says more about its parameter than Run( Func<T> )
        static int Depth( MethodBase method )
        {
            return method is MethodInfo { IsGenericMethod: true } info
                ? info.GetGenericMethodDefinition().GetParameters().Sum( parameter => Count( parameter.ParameterType ) )
                : 0;

            static int Count( Type candidate ) =>
                candidate.HasElementType ? 1 + Count( candidate.GetElementType()! )
                : candidate.IsGenericType ? 1 + candidate.GetGenericArguments().Sum( Count ) : 0;
        }

        static bool IsUnsigned( Type candidate ) =>
            candidate == typeof( byte ) || candidate == typeof( ushort ) || candidate == typeof( uint ) || candidate == typeof( ulong );
    }

    public void RegisterExtensionMethods( IEnumerable<Assembly> assemblies )
    {
        // An assembly that was added before has its methods already

        var found = assemblies
            .Where( _extensionAssemblyCache.Add )
            .ToArray()
            .AsParallel()
            .AsOrdered()
            .Select( assembly => FindMethods( assembly ).ToArray() );

        // The methods keep the order of the assemblies

        foreach ( var method in found.AsEnumerable().SelectMany( methods => methods ) )
            _extensionMethodCache.GetOrAdd( method.Name, _ => [] ).Add( method );

        static IEnumerable<MethodInfo> FindMethods( Assembly assembly )
        {
            foreach ( var type in GetLoadableTypes( assembly ) )
            {
                if ( !type.IsPublic || !type.IsSealed || !type.IsAbstract ) // Only static classes
                    continue;

                foreach ( var method in type.GetMethods( BindingFlags.Static | BindingFlags.Public ) )
                {
                    if ( IsLoadableExtension( method ) )
                        yield return method;
                }
            }
        }

        static bool IsLoadableExtension( MethodInfo method )
        {
            try
            {
                // Reading the parameters loads their types, which fails here rather than
                // while a script is being resolved.
                return method.IsDefined( typeof( ExtensionAttribute ), false ) && method.GetParameters().Length > 0;
            }
            catch ( Exception ex ) when ( ex is FileNotFoundException or FileLoadException or TypeLoadException )
            {
                return false;
            }
        }
    }

    // A package can hold types that need an assembly this host does not have, such as
    // ASP.NET Core. The rest of the package is still usable.
    private static IEnumerable<Type> GetLoadableTypes( Assembly assembly )
    {
        try
        {
            return assembly.GetTypes();
        }
        catch ( ReflectionTypeLoadException ex )
        {
            return ex.Types.Where( type => type != null );
        }
    }

    private static Span<Type> GetCallerTypes( Type type, IReadOnlyList<Expression> args )
    {
        var types = new Type[args.Count + 1].AsSpan();
        types[0] = type;

        for ( var i = 0; i < args.Count; i++ )
        {
            types[i + 1] = args[i] is ConstantExpression constant ? constant.Value?.GetType() : args[i].Type;
        }

        return types;
    }

    /// <summary>
    /// The names of the parameters of each method with a name, without what stands before the "." of a call.
    /// </summary>
    internal IReadOnlyList<string[]> GetParameterNames( Type type, string methodName ) =>
        [.. GetCandidateMethods( methodName, type ).Select( method => method.GetParameters().Skip( IsExtensionCall( method, type ) ? 1 : 0 ).Select( parameter => parameter.Name ).ToArray() )];

    private IEnumerable<MethodInfo> GetCandidateMethods( string methodName, Type type )
    {
        var extensionMethods = _extensionMethodCache.TryGetValue( methodName, out var extensions )
            ? extensions
            : Enumerable.Empty<MethodInfo>();

        var methods = WithInterfaces( type )
            .SelectMany( owner => owner.GetMethods( BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static ) )
            .Where( method => method.Name == methodName )
            .ToArray();

        return methods
            .Where( method => !Array.Exists( methods, other => Replaces( other, method ) ) )
            .Concat( extensionMethods.Where( method => method.DeclaringType != type ) ); // Enumerable.Count( list )
    }

    // .NET lists only the members that an interface declares itself. A value of that type also has the ones
    // of the interfaces below it, the nearest first, and those of an object.

    private static IEnumerable<Type> WithInterfaces( Type type ) => type.IsInterface
        ? [type, .. type.GetInterfaces().OrderByDescending( other => other.GetInterfaces().Length ), typeof( object )]
        : [type];

    // Whether a method takes the place of one of a base type, as Task<T>.ConfigureAwait does. .NET lists
    // both when they return different types.

    private static bool Replaces( MethodInfo method, MethodInfo other )
    {
        return method.DeclaringType != other.DeclaringType &&
            (other.DeclaringType!.IsAssignableFrom( method.DeclaringType ) || other.DeclaringType == typeof( object )) &&
            method.GetGenericArguments().Length == other.GetGenericArguments().Length &&
            method.GetParameters().Select( parameter => parameter.ParameterType )
                .SequenceEqual( other.GetParameters().Select( parameter => parameter.ParameterType ), new SignatureComparer() );
    }

    // The T of one generic method is the T of another when it has the same position

    private sealed class SignatureComparer : IEqualityComparer<Type>
    {
        public bool Equals( Type first, Type second )
        {
            if ( first == second )
                return true;

            if ( first!.IsGenericMethodParameter && second!.IsGenericMethodParameter )
                return first.GenericParameterPosition == second.GenericParameterPosition;

            if ( first.HasElementType && second!.HasElementType )
                return first.IsArray == second.IsArray && first.IsByRef == second.IsByRef &&
                    (!first.IsArray || first.GetArrayRank() == second.GetArrayRank()) &&
                    Equals( first.GetElementType(), second.GetElementType() );

            return first.IsGenericType && second!.IsGenericType && first.GetGenericTypeDefinition() == second.GetGenericTypeDefinition() &&
                first.GetGenericArguments().SequenceEqual( second.GetGenericArguments(), this );
        }

        public int GetHashCode( Type type ) => 0;
    }

    private static bool IsApplicable( ParameterInfo[] parameters, ReadOnlySpan<Type> argumentTypes )
    {
        for ( var i = 0; i < argumentTypes.Length; i++ )
        {
            if ( i >= parameters.Length )
                return false;

            var paramType = parameters[i].ParameterType;
            var argType = argumentTypes[i];

            if ( argType == null )
            {
                if ( !paramType.IsClass && Nullable.GetUnderlyingType( paramType ) == null )
                    return false;
            }
            else if ( IsBoxedSpan( argType, paramType ) || !paramType.IsAssignableFrom( argType ) && !IsWideningConversion( argType, paramType ) )
            {
                return false;
            }
        }

        for ( var i = argumentTypes.Length; i < parameters.Length; i++ )
        {
            if ( !parameters[i].IsOptional )
                return false;
        }

        return true;
    }

    internal static bool IsWideningConversion( Type from, Type to )
    {
        return WideningConversions.TryGetValue( from, out var targets ) && targets.Contains( to );
    }

    private bool TryResolveGenericDefinition( MethodInfo method, IReadOnlyList<Type> typeArgs, ReadOnlySpan<Type> argumentTypes, IReadOnlyList<Expression> args, out MethodInfo resolvedMethod )
    {
        resolvedMethod = method;

        // Inferred type arguments depend on the call's argument types, so infer
        // first and key the cache on the type arguments actually used.
        if ( typeArgs.Count == 0 )
        {
            typeArgs = InferGenericArguments( method, argumentTypes, args );

            if ( typeArgs == null )
                return false;
        }

        if ( method.GetGenericArguments().Length != typeArgs.Count )
        {
            return false;
        }

        var key = new GenericMethodKey( method, [.. typeArgs] );

        if ( _genericResolutionCache.TryGetValue( key, out var cachedResult ) )
        {
            resolvedMethod = cachedResult;
            return true;
        }

        try
        {
            resolvedMethod = method.MakeGenericMethod( key.TypeArgs );
        }
        catch
        {
            return false;
        }

        _genericResolutionCache[key] = resolvedMethod;
        return true;
    }

    // A generic method definition and its type arguments, compared by value.
    private readonly struct GenericMethodKey : IEquatable<GenericMethodKey>
    {
        public MethodInfo Method { get; }
        public Type[] TypeArgs { get; }

        public GenericMethodKey( MethodInfo method, Type[] typeArgs )
        {
            Method = method;
            TypeArgs = typeArgs;
        }

        public bool Equals( GenericMethodKey other )
        {
            if ( Method != other.Method || TypeArgs.Length != other.TypeArgs.Length )
                return false;

            for ( var i = 0; i < TypeArgs.Length; i++ )
            {
                if ( TypeArgs[i] != other.TypeArgs[i] )
                    return false;
            }

            return true;
        }

        public override bool Equals( object obj ) => obj is GenericMethodKey other && Equals( other );

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add( Method );

            foreach ( var typeArg in TypeArgs )
                hash.Add( typeArg );

            return hash.ToHashCode();
        }
    }

    private static Type[] InferGenericArguments( MethodInfo method, ReadOnlySpan<Type> argumentTypes, IReadOnlyList<Expression> args )
    {
        var genericParameters = method.GetGenericArguments();
        var inferredTypes = new Type[genericParameters.Length];
        var parameters = method.GetParameters();

        for ( var i = 0; i < parameters.Length; i++ )
        {
            if ( i >= argumentTypes.Length || args[i] is MissingArgumentExpression )
            {
                if ( !parameters[i].HasDefaultValue )
                    return null; // Missing argument for non-default parameter

                continue; // Skip inference for default parameters
            }

            // Each value that "params" gathers says what its element type is

            if ( i == parameters.Length - 1 && IsParams( parameters ) && !IsWholeArray( argumentTypes ) )
            {
                var element = parameters[i].ParameterType.GetElementType()!;

                for ( var j = i; j < argumentTypes.Length; j++ )
                {
                    if ( args[j] is not TargetTypedExpression && !ImplicitConversion.IsNull( args[j] ) && !TryInferTypes( element, argumentTypes[j], genericParameters, inferredTypes ) )
                        return null;
                }

                continue;
            }

            var parameterType = TargetType( parameters[i], args[i] );
            var argumentType = argumentTypes[i];

            switch ( args[i] )
            {
                case ByRefArgumentExpression byRef when parameterType.IsByRef:
                    if ( byRef.DeclaredType == null )
                        continue;

                    (parameterType, argumentType) = (parameterType.GetElementType(), byRef.DeclaredType);
                    break;

                case TargetTypedExpression:
                    continue;

                // Converter<int, string> takes ( int x ) => x.ToString() as well as a Func does

                case LambdaExpression typed when ExpressionTree.DelegateOf( parameterType )?.GetMethod( "Invoke" ) is { } signature:
                    var declared = signature.GetParameters();

                    if ( declared.Length != typed.Parameters.Count )
                        return null;

                    for ( var j = 0; j < declared.Length; j++ )
                    {
                        if ( !TryInferTypes( declared[j].ParameterType, typed.Parameters[j].Type, genericParameters, inferredTypes ) )
                            return null;
                    }

                    if ( typed.ReturnType != typeof( void ) && ScriptLambda.BodyOf( typed ) is not TargetTypedExpression && !TryInferTypes( signature.ReturnType, typed.ReturnType, genericParameters, inferredTypes ) )
                        return null;

                    continue;
            }

            if ( !TryInferTypes( parameterType, argumentType, genericParameters, inferredTypes ) )
                return null;
        }

        // A lambda gives the type that it returns, once the types of its parameters are known. That
        // can settle the parameters of another one.

        var isDone = false;

        while ( !isDone )
        {
            isDone = true;

            for ( var i = 0; i < argumentTypes.Length && i < parameters.Length; i++ )
            {
                if ( args[i] is not UntypedLambdaExpression lambda || !IsUnsettled( parameters[i].ParameterType, out var invoke ) )
                    continue;

                var types = invoke.GetParameters().Select( parameter => Close( parameter.ParameterType ) ).ToArray();

                if ( types.Length != lambda.ParameterCount || types.Any( type => type == null || type.IsByRef ) )
                    continue;

                lambda.ExpectNames( TupleNames.OfLambdaParameters( method, i, lambda ) );

                if ( lambda.Parse( types ) is not { } parsed || parsed.ReturnType == typeof( void ) || ImplicitConversion.IsNull( ScriptLambda.BodyOf( parsed ) ) || ScriptLambda.BodyOf( parsed ) is TargetTypedExpression )
                    return null;

                var count = inferredTypes.Count( type => type != null );

                if ( !TryInferTypes( invoke.ReturnType, parsed.ReturnType, genericParameters, inferredTypes ) )
                    return null;

                isDone &= inferredTypes.Count( type => type != null ) == count;
            }
        }

        return Array.IndexOf( inferredTypes, null ) < 0 ? inferredTypes : null;

        // True when the last argument is the array of "params" itself
        bool IsWholeArray( ReadOnlySpan<Type> types ) =>
            types.Length == parameters.Length && types[^1] is { IsArray: true } array &&
            TryInferTypes( parameters[^1].ParameterType, array, genericParameters, [.. inferredTypes] );

        // True for a delegate that returns a type which is not known yet
        bool IsUnsettled( Type type, out MethodInfo invoke )
        {
            invoke = ExpressionTree.DelegateOf( type )?.GetMethod( "Invoke" );
            return invoke != null && Close( invoke.ReturnType ) == null;
        }

        // The type with what is known filled in, or null when something is missing
        Type Close( Type type )
        {
            if ( type.IsGenericParameter )
            {
                var index = Array.IndexOf( genericParameters, type );
                return index < 0 ? null : inferredTypes[index];
            }

            if ( !type.ContainsGenericParameters )
                return type;

            if ( type.IsArray )
                return Close( type.GetElementType()! ) is not { } element ? null
                    : type.GetArrayRank() == 1 ? element.MakeArrayType() : element.MakeArrayType( type.GetArrayRank() );

            if ( !type.IsGenericType )
                return null;

            var typeArguments = type.GetGenericArguments().Select( Close ).ToArray();
            return Array.IndexOf( typeArguments, null ) < 0 ? type.GetGenericTypeDefinition().MakeGenericType( typeArguments ) : null;
        }
    }

    private static bool TryInferTypes( Type parameterType, Type argumentType, Type[] genericParameters, Type[] inferredTypes )
    {
        while ( true )
        {
            // Handle direct generic parameters

            if ( parameterType.IsGenericParameter )
            {
                var index = Array.IndexOf( genericParameters, parameterType );

                if ( index < 0 )
                    return true;

                switch ( inferredTypes[index] )
                {
                    case null:
                        inferredTypes[index] = argumentType;
                        break;
                    default:
                        if ( inferredTypes[index] != argumentType )
                            return false;
                        break;
                }

                return true;
            }

            // T[]

            if ( parameterType.IsArray && argumentType is { IsArray: true } && parameterType.GetArrayRank() == argumentType.GetArrayRank() )
            {
                (parameterType, argumentType) = (parameterType.GetElementType()!, argumentType.GetElementType());
                continue;
            }

            // Handle array types explicitly for IEnumerable<T>

            if ( parameterType.IsGenericType && parameterType.GetGenericTypeDefinition() == typeof( IEnumerable<> ) && argumentType!.IsArray )
            {
                var elementType = argumentType.GetElementType();
                var genericArg = parameterType.GetGenericArguments()[0];

                parameterType = genericArg;
                argumentType = elementType;
                continue;
            }

            // An array, text or a span that goes to a span

            if ( SpanItems.TypeOf( parameterType ) is { ContainsGenericParameters: true } spanItem && argumentType != null &&
                 (argumentType.IsSZArray ? argumentType.GetElementType() : argumentType == typeof( string ) ? typeof( char ) : SpanItems.TypeOf( argumentType )) is { } given )
            {
                (parameterType, argumentType) = (spanItem, given);
                continue;
            }

            // Handle nested generic types

            if ( !parameterType.ContainsGenericParameters )
                return true;

            if ( !parameterType.IsGenericType || argumentType == null )
                return false;

            // The argument may reach the parameter's generic type through a base
            // type or an interface: List<string> is an IEnumerable<string>.
            argumentType = FindGenericType( argumentType, parameterType.GetGenericTypeDefinition() );

            if ( argumentType == null )
                return false;

            var paramArgs = parameterType.GetGenericArguments();
            var argArgs = argumentType.GetGenericArguments();

            for ( var i = 0; i < paramArgs.Length; i++ )
            {
                if ( !TryInferTypes( paramArgs[i], argArgs[i], genericParameters, inferredTypes ) )
                    return false;
            }

            return true;
        }
    }

    // Returns the closed form of genericDefinition that type is, derives from or
    // implements. Returns null when there is none, or when type implements it
    // more than once (IEnumerable<int> and IEnumerable<string>), since T is then
    // ambiguous.
    private static Type FindGenericType( Type type, Type genericDefinition )
    {
        for ( var current = type; current != null; current = current.BaseType )
        {
            if ( current.IsGenericType && current.GetGenericTypeDefinition() == genericDefinition )
                return current;
        }

        if ( !genericDefinition.IsInterface )
            return null;

        Type match = null;

        foreach ( var candidate in type.GetInterfaces() )
        {
            if ( !candidate.IsGenericType || candidate.GetGenericTypeDefinition() != genericDefinition )
                continue;

            if ( match != null )
                return null;

            match = candidate;
        }

        return match;
    }

    private static int CompareMethods( MethodInfo m1, MethodInfo m2 )
    {
        var p1 = m1.GetParameters();
        var p2 = m2.GetParameters();

        // A parameter type that converts implicitly to the other is the more specific
        // one, as in C#: Abs(int) beats Abs(long) because int widens to long.

        for ( var i = 0; i < Math.Min( p1.Length, p2.Length ); i++ )
        {
            var t1 = p1[i].ParameterType;
            var t2 = p2[i].ParameterType;

            if ( t1 == t2 )
                continue;

            if ( t1.IsAssignableFrom( t2 ) || IsWideningConversion( t2, t1 ) )
                return 1;

            if ( t2.IsAssignableFrom( t1 ) || IsWideningConversion( t1, t2 ) )
                return -1;
        }

        // With the same parameters, the method without type parameters is the more specific one

        if ( m1.IsGenericMethod != m2.IsGenericMethod )
            return m1.IsGenericMethod ? 1 : -1;

        return p1.Length.CompareTo( p2.Length );
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    internal static Type TypeOf( Expression expression )
    {
        ThrowIf.Null( expression );

        return expression switch
        {
            ConstantExpression ce => ce.Value as Type ?? ce.Type,
            _ => expression.Type
        };
    }

}

