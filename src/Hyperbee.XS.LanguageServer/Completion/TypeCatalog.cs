using System.ComponentModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.LanguageServer.Completion;

/// <summary>
/// The types, namespaces and extension methods of the assemblies that a script can use.
/// </summary>
internal sealed class TypeCatalog
{
    private readonly ILookup<string?, Type> _types;
    private readonly string[] _namespaces;
    private readonly MethodInfo[] _extensions;

    public TypeCatalog( IEnumerable<Assembly> assemblies )
    {
        var types = assemblies.Distinct().SelectMany( ReadTypes ).Where( type => !IsHidden( type ) ).ToArray();

        _types = types.ToLookup( type => type.Namespace );
        _namespaces = [.. _types.Select( group => group.Key ).OfType<string>()];

        _extensions = [.. types
            .Where( type => type is { IsSealed: true, IsAbstract: true } && type.IsDefined( typeof( ExtensionAttribute ), false ) )
            .SelectMany( type => type.GetMethods( BindingFlags.Public | BindingFlags.Static ) )
            .Where( IsExtension )];
    }

    /// <summary>
    /// The types whose name starts with a text. Without a text, only those of the given namespaces.
    /// </summary>
    public IEnumerable<CompletionItem> FindTypes( string start, IReadOnlySet<string> namespaces )
    {
        return
            from space in _types
            where start.Length > 0 || space.Key != null && namespaces.Contains( space.Key )
            from item in Describe( space, space.Key != null && namespaces.Contains( space.Key ) ? 3 : 5 )
            where item.Name.StartsWith( start, StringComparison.OrdinalIgnoreCase )
            select item;
    }

    public IEnumerable<CompletionItem> TypesIn( string name ) => Describe( _types[name], 1 );

    /// <summary>
    /// The next part of the namespaces that start with a name, or the first part of all of them.
    /// </summary>
    public IEnumerable<CompletionItem> NamespacesIn( string name )
    {
        var start = name.Length == 0 ? "" : $"{name}.";

        return _namespaces
            .Where( space => space.StartsWith( start, StringComparison.Ordinal ) )
            .Select( space => space[start.Length..].Split( '.' )[0] )
            .Distinct()
            .Select( part => new CompletionItem( part, CompletionKind.Namespace, $"namespace {start}{part}", 2 ) );
    }

    /// <summary>
    /// The members that a script can use on a value, or on a type.
    /// </summary>
    public IEnumerable<CompletionItem> MembersOf( Expression target )
    {
        if ( target is ConstantExpression { Value: Type type } )
            return MembersOf( type, isStatic: true );

        var members = MembersOf( target.Type, isStatic: false );

        if ( AnonymousTypes.IsAnonymous( target.Type ) || TupleValue.IsTuple( target.Type ) )
            members = SetOrTestMembersOf( new Place( target ) ).Concat( members.Where( item => item.Kind is not (CompletionKind.Field or CompletionKind.Property) ) );

        return members;
    }

    /// <summary>
    /// The fields and properties of a value. Those of a tuple have the names that the script gives them.
    /// </summary>
    public static IEnumerable<CompletionItem> SetOrTestMembersOf( Place place )
    {
        var type = place.Type;

        if ( TupleValue.IsTuple( type ) )
        {
            var values = TupleValue.TypesOf( type ).Select( ( item, i ) => (Type: TypeNames.Of( item, place.Shape?.Parts[i] ), Name: place.Shape?.Names?[i], Item: $"Item{i + 1}") ).ToArray();

            return
            [
                .. values.Where( value => value.Name != null ).Select( value => new CompletionItem( value.Name!, CompletionKind.Field, $"{value.Type} {value.Name} ({value.Item})", 0 ) ),
                .. values.Where( value => value.Name != value.Item ).Select( value => new CompletionItem( value.Item, CompletionKind.Field, $"{value.Type} {value.Item}", 1 ) )
            ];
        }

        if ( AnonymousTypes.NamesOf( type ) is { } names )
            return names.Select( ( name, i ) => new CompletionItem( name, CompletionKind.Property, $"{TypeNames.Of( type.GetGenericArguments()[i], place.Shape?.Parts[i] )} {name}", 1 ) );

        return ValuesOf( type ).Select( Describe );
    }

    /// <summary>
    /// The fields and properties of a type that an initializer can set, or fill as in "Items = { 1, 2 }".
    /// </summary>
    public static IEnumerable<CompletionItem> SettableMembersOf( Type type ) => ValuesOf( type )
        .Where( member => member switch
        {
            FieldInfo field => !field.IsInitOnly && !field.IsLiteral,
            PropertyInfo property => property.SetMethod is { IsPublic: true } || property.GetMethod is { IsPublic: true } && !property.PropertyType.IsValueType && CanBeFilled( property.PropertyType ),
            _ => false
        } )
        .Select( Describe );

    private static bool CanBeFilled( Type type ) => IsCollection( type ) || ValuesOf( type ).Any( member => member is PropertyInfo { SetMethod.IsPublic: true } );

    /// <summary>
    /// Whether an initializer can add items to a type.
    /// </summary>
    public static bool IsCollection( Type type ) =>
        typeof( System.Collections.IEnumerable ).IsAssignableFrom( type ) && type != typeof( string ) && OwnersOf( type ).Any( owner => owner.GetMethods().Any( method => method.Name == "Add" ) );

    /// <summary>
    /// The fields and properties of a type, without the indexers.
    /// </summary>
    public static IEnumerable<MemberInfo> ValuesOf( Type type ) => OwnersOf( type )
        .SelectMany( owner => owner.GetMembers( BindingFlags.Public | BindingFlags.DeclaredOnly | BindingFlags.Instance ) )
        .Where( member => member is FieldInfo || member is PropertyInfo property && property.GetIndexParameters().Length == 0 )
        .Where( member => !IsHidden( member ) )
        .DistinctBy( member => member.Name );

    /// <summary>
    /// The parameters of the methods with a name that can be called on a value or a type. The one that an
    /// extension method is called on is left out.
    /// </summary>
    public IEnumerable<ParameterInfo[]> ParametersOf( Expression target, string name )
    {
        if ( target is ConstantExpression { Value: Type type } )
        {
            return type.GetMethods( BindingFlags.Public | BindingFlags.Static ).Where( method => method.Name == name ).Select( method => method.GetParameters() )
                .Concat( ParametersOf( type.GetProperty( name, BindingFlags.Public | BindingFlags.Static )?.PropertyType ?? type.GetField( name, BindingFlags.Public | BindingFlags.Static )?.FieldType ) );
        }

        var own = OwnersOf( target.Type )
            .SelectMany( owner => owner.GetMethods( BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly ) )
            .Where( method => method.Name == name )
            .Select( method => method.GetParameters() );

        return own
            .Concat( _extensions.Where( method => method.Name == name && Takes( method, target.Type ) ).Select( method => method.GetParameters()[1..] ) )
            .Concat( ParametersOf( new Place( target ).MemberOf( name )?.Type ) );
    }

    /// <summary>
    /// The parameters of a call to a value. Only a delegate has any, with the names of its type.
    /// </summary>
    public static IEnumerable<ParameterInfo[]> ParametersOf( Type? type ) =>
        typeof( Delegate ).IsAssignableFrom( type ) && type.GetMethod( "Invoke" ) is { } invoke ? [invoke.GetParameters()] : [];

    // An interface doesn't list what it inherits

    private static IEnumerable<Type> OwnersOf( Type type ) => type.IsInterface ? [type, .. type.GetInterfaces(), typeof( object )] : BaseTypes( type );

    private IEnumerable<CompletionItem> MembersOf( Type type, bool isStatic )
    {
        const BindingFlags Public = BindingFlags.Public | BindingFlags.DeclaredOnly;

        // Static members are not inherited in XS

        var owners = isStatic ? [type] : OwnersOf( type );

        var members = owners
            .SelectMany( owner => owner.GetMembers( Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance) ) )
            .Where( member => !IsHidden( member ) )
            .ToArray();

        var values = members
            .Where( member => member is FieldInfo or PropertyInfo && (member as PropertyInfo)?.GetIndexParameters().Length is null or 0 )
            .DistinctBy( member => member.Name )
            .Select( Describe );

        var own = Describe( members.OfType<MethodInfo>().Where( method => !method.IsSpecialName ), 1 );

        if ( isStatic )
            return values.Concat( own );

        // A method of the type itself wins over an extension method, which still can be there with other parameters

        var ownItems = own.ToArray();
        var names = ownItems.Select( item => item.Name ).ToHashSet();

        return values.Concat( ownItems ).Concat( Describe( _extensions.Where( method => !names.Contains( method.Name ) && Takes( method, type ) ), 2 ) );
    }

    private static IEnumerable<Type> BaseTypes( Type? type )
    {
        for ( ; type != null; type = type.BaseType )
            yield return type;
    }

    private static CompletionItem Describe( MemberInfo member )
    {
        var type = member is FieldInfo field ? field.FieldType : ((PropertyInfo) member).PropertyType;

        var kind = member switch
        {
            FieldInfo when member.DeclaringType!.IsEnum => CompletionKind.EnumMember,
            FieldInfo { IsLiteral: true } => CompletionKind.Constant,
            FieldInfo => CompletionKind.Field,
            _ => CompletionKind.Property
        };

        return new CompletionItem( member.Name, kind, $"{TypeNames.Of( type )} {TypeNames.Of( member.DeclaringType! )}.{member.Name}", 1 );
    }

    private static IEnumerable<CompletionItem> Describe( IEnumerable<MethodInfo> methods, int rank ) =>
        from method in methods
        group method by method.Name into overloads
        let first = overloads.MinBy( method => method.GetParameters().Length )
        let others = overloads.DistinctBy( method => string.Join( ",", method.GetParameters().Select( parameter => parameter.ParameterType ) ) ).Count() - 1
        select new CompletionItem( first.Name, CompletionKind.Method, TypeNames.Describe( first ) + (others == 0 ? "" : $" (+{others} overload{(others == 1 ? "" : "s")})"), rank );

    private static IEnumerable<CompletionItem> Describe( IEnumerable<Type> types, int rank ) =>
        from type in types
        group type by TypeNames.WithoutArity( type.Name ) into versions
        let first = versions.MinBy( type => type.GetGenericArguments().Length )
        let kind = first.IsInterface ? CompletionKind.Interface : first.IsEnum ? CompletionKind.Enum : first.IsValueType ? CompletionKind.Struct : CompletionKind.Class
        select new CompletionItem( versions.Key, kind, $"{first.Namespace}.{TypeNames.Of( first )}", rank );

    // Whether an extension method can be called on a value of a type

    private static bool Takes( MethodInfo method, Type type )
    {
        var known = new Dictionary<Type, Type>();

        if ( !Fits( method.GetParameters()[0].ParameterType, type, known ) )
            return false;

        return known.All( pair => pair.Key.GetGenericParameterConstraints().All( constraint => constraint.ContainsGenericParameters || constraint.IsAssignableFrom( pair.Value ) ) &&
            (!pair.Key.GenericParameterAttributes.HasFlag( GenericParameterAttributes.NotNullableValueTypeConstraint ) || pair.Value.IsValueType) &&
            (!pair.Key.GenericParameterAttributes.HasFlag( GenericParameterAttributes.ReferenceTypeConstraint ) || !pair.Value.IsValueType) );
    }

    private static bool Fits( Type parameter, Type type, Dictionary<Type, Type> known )
    {
        if ( !parameter.ContainsGenericParameters )
            return parameter.IsAssignableFrom( type );

        if ( parameter.IsGenericParameter )
            return known.TryAdd( parameter, type ) || known[parameter] == type;

        if ( parameter.IsArray )
            return type.IsArray && Fits( parameter.GetElementType()!, type.GetElementType()!, known );

        if ( !parameter.IsGenericType )
            return false;

        var definition = parameter.GetGenericTypeDefinition();

        return BaseTypes( type ).Concat( type.GetInterfaces() )
            .Where( candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == definition )
            .Any( candidate => parameter.GetGenericArguments().Zip( candidate.GetGenericArguments() ).All( pair => Fits( pair.First, pair.Second, known ) ) );
    }

    private static IEnumerable<Type> ReadTypes( Assembly assembly )
    {
        try
        {
            return assembly.GetExportedTypes().Where( type => !type.IsNested );
        }
        catch ( Exception exception ) when ( exception is IOException or TypeLoadException or ReflectionTypeLoadException )
        {
            return []; // one of the assemblies that it needs is not there
        }
    }

    private static bool IsExtension( MethodInfo method )
    {
        try
        {
            return method.IsDefined( typeof( ExtensionAttribute ), false ) && method.GetParameters().Length > 0 && !IsHidden( method );
        }
        catch ( Exception exception ) when ( exception is IOException or TypeLoadException )
        {
            return false;
        }
    }

    private static bool IsHidden( MemberInfo member ) =>
        member.Name.Contains( '<' ) || member.GetCustomAttribute<EditorBrowsableAttribute>( false ) is { State: EditorBrowsableState.Never };
}
