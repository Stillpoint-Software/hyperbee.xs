using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.Collections;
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

public class TypeResolver : ITypeResolver, ITypeRewriter
{
    public ReferenceManager ReferenceManager { get; }

    private readonly ConcurrentDictionary<string, Type> _typeCache = [];
    private readonly ConcurrentDictionary<GenericMethodKey, MethodInfo> _genericResolutionCache = [];

    private readonly ConcurrentDictionary<string, ConcurrentSet<MethodInfo>> _extensionMethodCache = [];
    private readonly ConcurrentSet<Assembly> _extensionAssemblyCache = [];

    private static readonly ConcurrentDictionary<Type, bool> __nullableTypeCache = [];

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

            return ReferenceManager.Assemblies
                .SelectMany( GetLoadableTypes )
                .FirstOrDefault( compare => compare.Name == typeName || compare.FullName == typeName );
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
        var candidateMethods = GetCandidateMethods( methodName, type );
        var callerTypes = GetCallerTypes( type, args );

        typeArgs ??= [];

        MethodInfo bestMatch = null;
        var ambiguousMatch = false;

        foreach ( var candidate in candidateMethods )
        {
            var isExtension = candidate.IsDefined( typeof( ExtensionAttribute ), false );

            var argumentTypes = isExtension ? callerTypes : callerTypes[1..]; // extension methods have the first argument as the caller
            MethodInfo method = candidate;

            if ( candidate.IsGenericMethodDefinition &&
                 !TryResolveGenericDefinition( candidate, typeArgs, argumentTypes, out method ) )
            {
                continue;
            }

            var parameters = method.GetParameters();

            if ( !IsApplicable( parameters, argumentTypes ) )
                continue;

            if ( bestMatch != null )
            {
                var compare = CompareMethods( bestMatch, method );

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

        if ( ambiguousMatch )
            throw new AmbiguousMatchException( $"Ambiguous match for method '{methodName}'." );

        return bestMatch;
    }

    public virtual MemberInfo ResolveMember( Type type, string memberName )
    {
        const BindingFlags BindingAttr = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        return type.GetMember( memberName, BindingAttr ).FirstOrDefault();
    }

    public virtual Expression RewriteIndexerExpression( Expression targetExpression, IReadOnlyList<Expression> indexes )
    {
        var indexers = targetExpression.Type.GetProperties()
            .Where( p => p.GetIndexParameters().Length == indexes.Count )
            .ToArray();

        if ( indexers.Length == 0 )
            return Expression.ArrayAccess( targetExpression, indexes );

        // Find the best match based on parameter types
        var indexer = indexers.FirstOrDefault( p =>
            p.GetIndexParameters()
                .Select( param => param.ParameterType )
                .SequenceEqual( indexes.Select( i => i.Type ) ) );

        if ( indexer == null )
        {
            throw new InvalidOperationException(
                $"No matching indexer found on type '{targetExpression.Type}' with parameter types: " +
                $"{string.Join( ", ", indexes.Select( i => i.Type.Name ) )}." );
        }

        return Expression.Property( targetExpression, indexer, indexes.ToArray() );
    }

    public virtual Expression RewriteMemberExpression( Expression targetExpression, string name, IReadOnlyList<Type> typeArgs, IReadOnlyList<Expression> args )
    {
        var type = TypeOf( targetExpression );

        // method

        if ( args != null )
        {
            var method = ResolveMethod( type, name, typeArgs, args );

            if ( method == null )
                throw new InvalidOperationException( $"Method '{name}' not found on type '{type}'." );

            var arguments = GetArgumentsWithDefaults( method, targetExpression, args );

            return method.IsStatic
                ? Expression.Call( method, arguments )
                : Expression.Call( targetExpression, method, arguments );
        }

        // property or field

        var member = ResolveMember( type, name );

        if ( member == null )
            throw new InvalidOperationException( $"Member '{name}' not found on type '{type}'." );

        // a static member takes no instance: the target names its type

        return member switch
        {
            PropertyInfo property => Expression.Property( (property.GetMethod ?? property.SetMethod)!.IsStatic ? null : targetExpression, property ),
            FieldInfo field => Expression.Field( field.IsStatic ? null : targetExpression, field ),
            _ => throw new InvalidOperationException( $"Member '{name}' is not a property or field." )
        };

        static IReadOnlyList<Expression> GetArgumentsWithDefaults( MethodInfo method, Expression targetExpression, IReadOnlyList<Expression> providedArgs )
        {
            var parameters = method.GetParameters();
            var isExtension = method.IsDefined( typeof( ExtensionAttribute ), false );

            var providedOffset = isExtension ? 1 : 0;
            var providedCount = providedArgs.Count;
            var totalParameters = parameters.Length;

            if ( providedCount == totalParameters )
                return providedArgs;

            var methodArgs = new Expression[totalParameters];

            // add provided arguments
            if ( isExtension )
                methodArgs[0] = targetExpression;

            for ( var i = 0; i < providedCount; i++ )
            {
                methodArgs[i + providedOffset] = providedArgs[i];
            }

            // add missing optional parameters
            for ( var i = providedCount + providedOffset; i < totalParameters; i++ )
            {
                methodArgs[i] = parameters[i].HasDefaultValue
                    ? Expression.Constant( parameters[i].DefaultValue, parameters[i].ParameterType )
                    : throw new ArgumentException( $"Missing required parameter: {parameters[i].Name}" );
            }

            return methodArgs;
        }
    }

    public void RegisterExtensionMethods( IEnumerable<Assembly> assemblies )
    {
        Parallel.ForEach( assemblies, assembly =>
        {
            if ( !_extensionAssemblyCache.TryAdd( assembly ) )
            {
                return; // Already processed
            }

            foreach ( var type in GetLoadableTypes( assembly ) )
            {
                if ( !type.IsPublic || !type.IsSealed || !type.IsAbstract ) // Only static classes
                    continue;

                foreach ( var method in type.GetMethods( BindingFlags.Static | BindingFlags.Public ) )
                {
                    if ( !IsLoadableExtension( method ) )
                        continue;

                    var methods = _extensionMethodCache.GetOrAdd( method.Name, _ => [] );
                    methods.TryAdd( method );
                }
            }
        } );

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

    private IEnumerable<MethodInfo> GetCandidateMethods( string methodName, Type type )
    {
        var extensionMethods = _extensionMethodCache.TryGetValue( methodName, out var extensions )
            ? extensions
            : Enumerable.Empty<MethodInfo>();

        return type.GetMethods( BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static )
            .Where( method => method.Name == methodName )
            .Concat( extensionMethods );
    }

    private static bool IsApplicable( ParameterInfo[] parameters, ReadOnlySpan<Type> argumentTypes )
    {
        for ( var i = 0; i < argumentTypes.Length; i++ )
        {
            if ( i >= parameters.Length )
                return parameters.Length > 0 && parameters[^1].IsDefined( typeof( ParamArrayAttribute ), false );

            var paramType = parameters[i].ParameterType;
            var argType = argumentTypes[i];

            if ( argType == null )
            {
                if ( !paramType.IsClass && !__nullableTypeCache.GetOrAdd( paramType, x => Nullable.GetUnderlyingType( x ) != null ) )
                    return false;
            }
            else if ( !paramType.IsAssignableFrom( argType ) && !IsWideningConversion( argType, paramType ) )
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

    private bool TryResolveGenericDefinition( MethodInfo method, IReadOnlyList<Type> typeArgs, ReadOnlySpan<Type> argumentTypes, out MethodInfo resolvedMethod )
    {
        resolvedMethod = method;

        // Inferred type arguments depend on the call's argument types, so infer
        // first and key the cache on the type arguments actually used.
        if ( typeArgs.Count == 0 )
        {
            typeArgs = InferGenericArguments( method, argumentTypes );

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

    private static Type[] InferGenericArguments( MethodInfo method, ReadOnlySpan<Type> argumentTypes )
    {
        var genericParameters = method.GetGenericArguments();
        var inferredTypes = new Type[genericParameters.Length];
        var parameters = method.GetParameters();

        for ( var i = 0; i < parameters.Length; i++ )
        {
            if ( i >= argumentTypes.Length )
            {
                if ( !parameters[i].HasDefaultValue )
                    return null; // Missing argument for non-default parameter

                continue; // Skip inference for default parameters
            }

            if ( !TryInferTypes( parameters[i].ParameterType, argumentTypes[i], genericParameters, inferredTypes ) )
                return null;
        }

        return inferredTypes;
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

            // Handle array types explicitly for IEnumerable<T>

            if ( parameterType.IsGenericType && parameterType.GetGenericTypeDefinition() == typeof( IEnumerable<> ) && argumentType!.IsArray )
            {
                var elementType = argumentType.GetElementType();
                var genericArg = parameterType.GetGenericArguments()[0];

                parameterType = genericArg;
                argumentType = elementType;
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
        switch ( m1.IsGenericMethod )
        {
            case false when m2.IsGenericMethod:
                return -1;

            case true when !m2.IsGenericMethod:
                return 1;
        }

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

        return p1.Length.CompareTo( p2.Length );
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    private static Type TypeOf( Expression expression )
    {
        ThrowIf.Null( expression );

        return expression switch
        {
            ConstantExpression ce => ce.Value as Type ?? ce.Type,
            _ => expression.Type
        };
    }

}

