using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.LanguageServer.Completion;

/// <summary>
/// Writes types and members the way a script does.
/// </summary>
internal static class TypeNames
{
    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof( int )] = "int",
        [typeof( long )] = "long",
        [typeof( short )] = "short",
        [typeof( byte )] = "byte",
        [typeof( sbyte )] = "sbyte",
        [typeof( uint )] = "uint",
        [typeof( ulong )] = "ulong",
        [typeof( ushort )] = "ushort",
        [typeof( float )] = "float",
        [typeof( double )] = "double",
        [typeof( decimal )] = "decimal",
        [typeof( nint )] = "nint",
        [typeof( nuint )] = "nuint",
        [typeof( bool )] = "bool",
        [typeof( char )] = "char",
        [typeof( string )] = "string",
        [typeof( object )] = "object",
        [typeof( void )] = "void"
    };

    public static IEnumerable<string> BuiltIn => Keywords.Values;

    /// <summary>
    /// The type of a value, with the names that the values of its tuples have.
    /// </summary>
    public static string Of( Expression value ) => Of( value.Type, TupleNames.Of( value ) );

    public static string Of( Type type, TupleShape? shape = null )
    {
        if ( Keywords.TryGetValue( type, out var keyword ) )
            return keyword;

        if ( type.IsByRef )
            return Of( type.GetElementType()!, shape );

        if ( type.IsArray )
        {
            // The first brackets are those of the outermost array

            var ranks = "";

            for ( ; type.IsArray; type = type.GetElementType()! )
            {
                ranks += $"[{new string( ',', type.GetArrayRank() - 1 )}]";
                shape = shape?.Parts[0];
            }

            return Of( type, shape ) + ranks;
        }

        if ( Nullable.GetUnderlyingType( type ) is { } value )
            return $"{Of( value, shape?.Parts[0] )}?";

        if ( type.IsGenericTypeDefinition )
            return WithArguments( type, [.. type.GetGenericArguments().Select( argument => argument.Name )] );

        var arguments = TupleValue.TypesOf( type ).Select( ( argument, i ) => Of( argument, shape?.Parts.ElementAtOrDefault( i ) ) );

        if ( AnonymousTypes.NamesOf( type ) is { } names )
            return names.Length == 0 ? "{ }" : $"{{ {string.Join( ", ", arguments.Zip( names, ( argument, name ) => $"{argument} {name}" ) )} }}";

        return TupleValue.IsTuple( type )
            ? $"( {string.Join( ", ", arguments.Select( ( argument, i ) => shape?.Names?[i] is { } name ? $"{argument} {name}" : argument ) )} )"
            : WithArguments( type, [.. arguments] );
    }

    private static string WithArguments( Type type, string[] arguments )
    {
        var name = WithoutArity( type.Name );
        return arguments.Length == 0 ? name : $"{name}<{string.Join( ", ", arguments )}>";
    }

    public static string WithoutArity( string name )
    {
        var end = name.IndexOf( '`' );
        return end < 0 ? name : name[..end];
    }

    public static string Describe( MethodInfo method )
    {
        var types = method.IsGenericMethod ? $"<{string.Join( ", ", method.GetGenericArguments().Select( type => Of( type ) ) )}>" : "";
        var parameters = method.GetParameters().Select( Describe ).ToArray();

        return $"{Of( method.ReturnType )} {Of( method.DeclaringType! )}.{method.Name}{types}{(parameters.Length == 0 ? "()" : $"( {string.Join( ", ", parameters )} )")}";
    }

    public static string Describe( LocalFunction function )
    {
        var parameters = Enumerable.Range( 0, function.Parameters.Length ).Select( i => Describe( function, i ) ).ToArray();

        return $"{Of( function.ReturnType, function.ReturnShape )} {function.Name}{(parameters.Length == 0 ? "()" : $"( {string.Join( ", ", parameters )} )")}";
    }

    /// <summary>
    /// A parameter of a function of the script.
    /// </summary>
    public static string Describe( LocalFunction function, int index )
    {
        var (name, type, shape, modifier) = function.Parameters[index];
        var value = function.Defaults.ElementAtOrDefault( index );

        return $"{(modifier == null ? "" : $"{modifier} ")}{Of( type, shape )} {name}{(value == null ? "" : $" = {DescribeDefault( value )}")}";
    }

    private static string DescribeDefault( Expression value )
    {
        while ( value is UnaryExpression { NodeType: ExpressionType.Convert } convert )
            value = convert.Operand;

        return value switch
        {
            ConstantExpression { Value: null } => "null",
            DefaultExpression { Type.IsValueType: false } => "null",
            ConstantExpression { Value: string text } => $"\"{text}\"",
            ConstantExpression { Value: char character } => $"'{character}'",
            ConstantExpression { Value: bool condition } => condition ? "true" : "false",
            ConstantExpression { Value: Enum item } => $"{Of( item.GetType() )}.{item}",
            ConstantExpression constant => Convert.ToString( constant.Value, System.Globalization.CultureInfo.InvariantCulture )!,
            _ => "default"
        };
    }

    public static string Describe( ParameterInfo parameter )
    {
        var kind = parameter.IsOut ? "out " : parameter.ParameterType.IsByRef && parameter.IsIn ? "in " : parameter.ParameterType.IsByRef ? "ref " : parameter.IsDefined( typeof( ParamArrayAttribute ), false ) ? "params " : "";
        return $"{kind}{Of( parameter.ParameterType )} {parameter.Name}";
    }
}
