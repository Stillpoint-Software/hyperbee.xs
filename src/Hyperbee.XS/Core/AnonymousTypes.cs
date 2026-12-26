using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;

namespace Hyperbee.XS.Core;

/// <summary>
/// The types of objects such as <c>new { Id = 1, Name = "a" }</c>.
/// </summary>
/// <remarks>
/// There is one generic type for each list of names, so two objects with the same names and types,
/// in the same order, have the same type. As in C#, the values can't be changed, and two objects
/// with equal values are equal.
/// </remarks>
public static class AnonymousTypes
{
    private const string Prefix = "AnonymousType";
    private const string DefaultAssembly = "Hyperbee.XS.AnonymousTypes";

    private static readonly ConcurrentDictionary<string, Module> Modules = new();
    private static readonly ConditionalWeakTable<Type, string[]> Names = new();

    /// <summary>
    /// Adds the types that scripts have used to the assembly that a script is saved to.
    /// </summary>
    /// <param name="module">The module of the assembly.</param>
    /// <param name="assemblyName">The <see cref="XsCompileOptions.AssemblyName"/> the script was parsed with.</param>
    public static void Save( ModuleBuilder module, string assemblyName )
    {
        if ( module == null )
            throw new ArgumentNullException( nameof( module ) );

        if ( !Modules.TryGetValue( assemblyName ?? DefaultAssembly, out var source ) )
            return;

        foreach ( var names in source.GetNames() )
            Define( module, names );
    }

    /// <summary>
    /// Whether a type is one of these.
    /// </summary>
    public static bool IsAnonymous( Type type ) =>
        type != null && Names.TryGetValue( type.IsGenericType ? type.GetGenericTypeDefinition() : type, out _ );

    // Whether a script can't write the type, because it is one of these or has one as a part

    internal static bool HasNoName( Type type ) =>
        type.HasElementType ? HasNoName( type.GetElementType()! ) : IsAnonymous( type ) || type.IsGenericType && Array.Exists( type.GetGenericArguments(), HasNoName );

    internal static string[] NamesOf( Type type ) =>
        Names.TryGetValue( type.IsGenericType ? type.GetGenericTypeDefinition() : type, out var names ) ? names : null;

    internal static Type MakeType( string assemblyName, string[] names, Type[] types )
    {
        var definition = Modules.GetOrAdd( assemblyName ?? DefaultAssembly, static name => new Module( name ) ).Get( names );
        return types.Length == 0 ? definition : definition.MakeGenericType( types );
    }

    private sealed class Module( string assemblyName )
    {
        private readonly Dictionary<string, (string[] Names, Type Type)> _types = [];
        private ModuleBuilder _builder;

        public Type Get( string[] names )
        {
            lock ( _types )
            {
                var key = TypeName( names );

                if ( _types.TryGetValue( key, out var found ) )
                    return found.Type;

                _builder ??= AssemblyBuilder
                    .DefineDynamicAssembly( new AssemblyName( assemblyName ), AssemblyBuilderAccess.Run )
                    .DefineDynamicModule( "AnonymousTypes" );

                var type = Define( _builder, names );

                Names.Add( type, names );
                _types.Add( key, (names, type) );
                return type;
            }
        }

        public string[][] GetNames()
        {
            lock ( _types )
                return [.. _types.Values.Select( item => item.Names )];
        }
    }

    // No name has a "|", so two lists of names can't give the same text

    private static string TypeName( string[] names ) =>
        names.Length == 0 ? Prefix : $"{Prefix}|{string.Join( "|", names )}`{names.Length}";

    // Only members of .NET itself are used, so that a saved script doesn't need this library

    private static Type Define( ModuleBuilder module, string[] names )
    {
        var type = module.DefineType( TypeName( names ), TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class | TypeAttributes.BeforeFieldInit, typeof( object ) );

        type.SetCustomAttribute( new CustomAttributeBuilder( typeof( CompilerGeneratedAttribute ).GetConstructor( Type.EmptyTypes )!, [] ) );

        var parameters = names.Length == 0 ? [] : type.DefineGenericParameters( [.. names.Select( name => $"T{name}" )] );
        var self = names.Length == 0 ? type : type.MakeGenericType( parameters );
        var fields = names.Select( ( name, i ) => type.DefineField( $"<{name}>", parameters[i], FieldAttributes.Private | FieldAttributes.InitOnly ) ).ToArray();

        // Inside a generic type, a field belongs to the type with its own parameters

        var own = fields.Select( field => names.Length == 0 ? field : TypeBuilder.GetField( self, field ) ).ToArray();

        DefineConstructor();

        for ( var i = 0; i < names.Length; i++ )
            DefineProperty( i );

        DefineEquals();
        DefineGetHashCode();
        DefineToString();

        return type.CreateTypeInfo()!.AsType();

        void DefineConstructor()
        {
            var constructor = type.DefineConstructor( MethodAttributes.Public, CallingConventions.Standard, [.. parameters] );
            var il = constructor.GetILGenerator();

            il.Emit( OpCodes.Ldarg_0 );
            il.Emit( OpCodes.Call, typeof( object ).GetConstructor( Type.EmptyTypes )! );

            for ( var i = 0; i < names.Length; i++ )
            {
                constructor.DefineParameter( i + 1, ParameterAttributes.None, names[i] );
                il.Emit( OpCodes.Ldarg_0 );
                il.Emit( OpCodes.Ldarg, (short) (i + 1) );
                il.Emit( OpCodes.Stfld, own[i] );
            }

            il.Emit( OpCodes.Ret );
        }

        void DefineProperty( int i )
        {
            var getter = type.DefineMethod( $"get_{names[i]}", MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig, parameters[i], Type.EmptyTypes );
            var il = getter.GetILGenerator();

            il.Emit( OpCodes.Ldarg_0 );
            il.Emit( OpCodes.Ldfld, own[i] );
            il.Emit( OpCodes.Ret );

            type.DefineProperty( names[i], PropertyAttributes.None, parameters[i], null ).SetGetMethod( getter );
        }

        // other is this type && every value equals its own

        void DefineEquals()
        {
            var il = Override( nameof( Equals ), typeof( bool ), typeof( object ) );
            var other = il.DeclareLocal( self );
            var isDifferent = il.DefineLabel();

            il.Emit( OpCodes.Ldarg_1 );
            il.Emit( OpCodes.Isinst, self );
            il.Emit( OpCodes.Stloc, other );
            il.Emit( OpCodes.Ldloc, other );
            il.Emit( OpCodes.Brfalse, isDifferent );

            for ( var i = 0; i < names.Length; i++ )
            {
                var comparer = typeof( EqualityComparer<> ).MakeGenericType( parameters[i] );
                var item = typeof( EqualityComparer<> ).GetGenericArguments()[0];

                il.Emit( OpCodes.Call, TypeBuilder.GetMethod( comparer, typeof( EqualityComparer<> ).GetProperty( "Default" )!.GetMethod! ) );
                il.Emit( OpCodes.Ldarg_0 );
                il.Emit( OpCodes.Ldfld, own[i] );
                il.Emit( OpCodes.Ldloc, other );
                il.Emit( OpCodes.Ldfld, own[i] );
                il.Emit( OpCodes.Callvirt, TypeBuilder.GetMethod( comparer, typeof( EqualityComparer<> ).GetMethod( "Equals", [item, item] )! ) );
                il.Emit( OpCodes.Brfalse, isDifferent );
            }

            il.Emit( OpCodes.Ldc_I4_1 );
            il.Emit( OpCodes.Ret );
            il.MarkLabel( isDifferent );
            il.Emit( OpCodes.Ldc_I4_0 );
            il.Emit( OpCodes.Ret );
        }

        void DefineGetHashCode()
        {
            var il = Override( nameof( GetHashCode ), typeof( int ) );
            var hash = il.DeclareLocal( typeof( HashCode ) );
            var add = typeof( HashCode ).GetMethods().Single( method => method.Name == "Add" && method.GetParameters().Length == 1 );

            il.Emit( OpCodes.Ldloca, hash );
            il.Emit( OpCodes.Initobj, typeof( HashCode ) );

            for ( var i = 0; i < names.Length; i++ )
            {
                il.Emit( OpCodes.Ldloca, hash );
                il.Emit( OpCodes.Ldarg_0 );
                il.Emit( OpCodes.Ldfld, own[i] );
                il.Emit( OpCodes.Call, add.MakeGenericMethod( parameters[i] ) );
            }

            il.Emit( OpCodes.Ldloca, hash );
            il.Emit( OpCodes.Call, typeof( HashCode ).GetMethod( "ToHashCode" )! );
            il.Emit( OpCodes.Ret );
        }

        // { Id = 1, Name = a }

        void DefineToString()
        {
            var il = Override( nameof( ToString ), typeof( string ) );
            var addText = typeof( StringBuilder ).GetMethod( "Append", [typeof( string )] )!;
            var addValue = typeof( StringBuilder ).GetMethod( "Append", [typeof( object )] )!;

            il.Emit( OpCodes.Newobj, typeof( StringBuilder ).GetConstructor( Type.EmptyTypes )! );

            for ( var i = 0; i < names.Length; i++ )
            {
                il.Emit( OpCodes.Ldstr, $"{(i == 0 ? "{" : ",")} {names[i]} = " );
                il.Emit( OpCodes.Callvirt, addText );
                il.Emit( OpCodes.Ldarg_0 );
                il.Emit( OpCodes.Ldfld, own[i] );
                il.Emit( OpCodes.Box, parameters[i] );
                il.Emit( OpCodes.Callvirt, addValue );
            }

            il.Emit( OpCodes.Ldstr, names.Length == 0 ? "{ }" : " }" );
            il.Emit( OpCodes.Callvirt, addText );
            il.Emit( OpCodes.Callvirt, typeof( object ).GetMethod( nameof( ToString ) )! );
            il.Emit( OpCodes.Ret );
        }

        ILGenerator Override( string name, Type returnType, params Type[] types ) =>
            type.DefineMethod( name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig, returnType, types ).GetILGenerator();
    }
}
