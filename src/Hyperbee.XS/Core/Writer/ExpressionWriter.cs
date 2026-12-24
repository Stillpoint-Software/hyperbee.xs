using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Hyperbee.XS.Core.Writer;

public sealed class ExpressionWriter( ExpressionWriterContext context, Action<ExpressionWriter> dispose ) : IDisposable
{
    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public Expression WriteExpression( Expression node )
    {
        return context.Visitor.Visit( node );
    }

    // Writes "null" for an expression that is not there.
    internal void WriteOptional( Expression node )
    {
        if ( node != null )
            WriteExpression( node );
        else
            Write( "null", indent: true );
    }

    public void WriteMemberInfo( MemberInfo memberInfo )
    {
        var flags = memberInfo switch
        {
            FieldInfo { IsPublic: false } field => NonPublic( field.IsStatic ),
            PropertyInfo property when property.GetAccessors().Length == 0 => NonPublic( property.GetAccessors( true )[0].IsStatic ),
            _ => null
        };

        var lookup = flags == null ? string.Empty : $", {flags}";

        Write( $"{GetTypeExpression( memberInfo.DeclaringType )}.GetMember(\"{memberInfo.Name}\"{lookup})[0]", indent: true );
    }

    public void WriteMethodInfo( MethodInfo methodInfo )
    {
        var name = methodInfo.Name;
        var declaringType = GetTypeExpression( methodInfo.DeclaringType );

        if ( name is "op_Implicit" or "op_Explicit" )
        {
            // Conversions may differ only by what they return, which GetMethod does not look at.
            var from = GetTypeExpression( methodInfo.GetParameters()[0].ParameterType );
            var to = GetTypeExpression( methodInfo.ReturnType );

            Write( $"Array.Find({declaringType}.GetMethods(), method => method.Name == \"{name}\" && method.ReturnType == {to} && method.GetParameters()[0].ParameterType == {from})", indent: true );
            return;
        }

        // The definition's own parameters tell the overloads of a generic method apart.
        var definition = methodInfo.IsGenericMethod ? methodInfo.GetGenericMethodDefinition() : methodInfo;

        var arity = methodInfo.IsGenericMethod ? $", {methodInfo.GetGenericArguments().Length}" : string.Empty;
        var parameterTypes = GetParameterTypes( definition );

        var lookup = methodInfo.IsPublic
            ? $"\"{name}\"{arity}, {parameterTypes}"
            : $"\"{name}\"{arity}, {NonPublic( methodInfo.IsStatic )}, null, {parameterTypes}, null";

        var arguments = methodInfo.IsGenericMethod
            ? $".MakeGenericMethod({string.Join( ", ", methodInfo.GetGenericArguments().Select( GetTypeExpression ) )})"
            : string.Empty;

        Write( $"{declaringType}.GetMethod({lookup}){arguments}", indent: true );
    }

    public void WriteConstructorInfo( ConstructorInfo constructorInfo )
    {
        var parameterTypes = GetParameterTypes( constructorInfo );

        var lookup = constructorInfo.IsPublic
            ? parameterTypes
            : $"{NonPublic( isStatic: false )}, null, {parameterTypes}, null";

        Write( $"{GetTypeExpression( constructorInfo.DeclaringType )}.GetConstructor({lookup})", indent: true );
    }

    private string GetParameterTypes( MethodBase method )
    {
        var parameters = method.GetParameters();

        return parameters.Length > 0
            ? $"new[] {{ {string.Join( ", ", parameters.Select( parameter => GetTypeExpression( parameter.ParameterType ) ) )} }}"
            : "Type.EmptyTypes";
    }

    private static string NonPublic( bool isStatic ) =>
        $"System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.{(isStatic ? "Static" : "Instance")}";

    // C# that gives the type. Most are a typeof, but it cannot name a reference or a type parameter.
    internal string GetTypeExpression( Type type )
    {
        if ( type.IsByRef )
            return $"{GetTypeExpression( type.GetElementType() )}.MakeByRefType()";

        if ( type.IsGenericMethodParameter )
            return $"Type.MakeGenericMethodParameter({type.GenericParameterPosition})";

        if ( type.IsGenericTypeDefinition )
            return $"typeof({GetTypeName( type, isOpen: true )})";

        if ( !type.ContainsGenericParameters )
            return $"typeof({GetTypeString( type )})";

        if ( type.IsArray )
            return $"{GetTypeExpression( type.GetElementType() )}.MakeArrayType({(type.IsSZArray ? string.Empty : type.GetArrayRank())})";

        var arguments = string.Join( ", ", type.GetGenericArguments().Select( GetTypeExpression ) );

        return $"typeof({GetTypeName( type, isOpen: true )}).MakeGenericType({arguments})";
    }

    public string GetTypeString( Type type )
    {
        if ( type == typeof( void ) )
            return "void";

        if ( type.IsPointer )
            return $"{GetTypeString( type.GetElementType() )}*";

        if ( !type.IsArray )
            return GetTypeName( type, isOpen: false );

        // C# writes the outermost array first.
        var ranks = string.Empty;

        for ( ; type.IsArray; type = type.GetElementType() )
            ranks += $"[{new string( ',', type.GetArrayRank() - 1 )}]";

        return GetTypeString( type ) + ranks;
    }

    private string GetTypeName( Type type, bool isOpen )
    {
        if ( !string.IsNullOrEmpty( type.Namespace ) )
            context.Usings.Add( type.Namespace );

        // A nested type also carries the arguments of the types around it.
        var arguments = type.GetGenericArguments();
        var levels = new Stack<Type>();

        for ( var level = type; level != null; level = level.DeclaringType )
            levels.Push( level );

        var names = new List<string>( levels.Count );
        var used = 0;

        foreach ( var level in levels )
        {
            var count = level.GetGenericArguments().Length - used;
            var name = level.Name;

            if ( count > 0 )
            {
                var own = isOpen
                    ? new string( ',', count - 1 )
                    : string.Join( ", ", arguments.Skip( used ).Take( count ).Select( GetTypeString ) );

                name = $"{name[..name.IndexOf( '`' )]}<{own}>";
                used += count;
            }

            names.Add( name );
        }

        return string.Join( ".", names );
    }

    public void WriteType( Type type )
    {
        Write( GetTypeExpression( type ), indent: true );
    }

    /// <summary>
    /// Writes text as a C# string literal.
    /// </summary>
    public void WriteString( string text )
    {
        Write( text == null ? "null" : CSharpLiteral.Quote( text ), indent: true );
    }

    public void WriteExpressions<T>( ReadOnlyCollection<T> collection, bool firstArgument = false ) where T : Expression
    {
        if ( collection.Count > 0 )
        {
            if ( !firstArgument )
                Write( "," );

            Write( "\n" );

            var count = collection.Count;

            for ( var i = 0; i < count; i++ )
            {
                WriteExpression( collection[i] );

                if ( i < count - 1 )
                {
                    Write( "," );
                }

                Write( "\n" );
            }
        }
    }

    public void WriteParamExpressions<T>( ReadOnlyCollection<T> collection, bool firstArgument = false ) where T : Expression
    {
        if ( collection.Count > 0 )
        {
            if ( !firstArgument )
                Write( ",\n" );

            // C# finds no common type when the expressions are of different kinds.
            Write( collection is ReadOnlyCollection<ParameterExpression> ? "new[] {\n" : "new Expression[] {\n", indent: true );
            Indent();

            var count = collection.Count;

            for ( var i = 0; i < count; i++ )
            {
                WriteExpression( collection[i] );

                if ( i < count - 1 )
                {
                    Write( "," );
                }

                Write( "\n" );
            }

            Outdent();
            Write( "}", indent: true );
        }
    }

    public void WriteParameter( ParameterExpression node )
    {
        if ( context.Parameters.TryGetValue( node, out var name ) )
        {
            Write( name, indent: true );
        }
        else
        {
            name = NameGenerator.GenerateIdentifier( node.Name, node.Type, context.IsNameTaken );

            context.Parameters.Add( node, name );

            Write( name, indent: true );

            context.ParameterOutput.Write( $"var {name} = {context.Prefix}Parameter( {GetTypeExpression( node.IsByRef ? node.Type.MakeByRefType() : node.Type )}, \"{name}\" );\n" );
        }
    }

    public void WriteLabel( LabelTarget node )
    {
        if ( !context.Labels.ContainsKey( node ) )
        {
            var name = NameGenerator.GenerateIdentifier( node.Name, node.Type, context.IsNameTaken );

            context.Labels.Add( node, name );

            if ( node.Type != null && node.Type != typeof( void ) )
            {
                context.LabelOutput.Write( $"var {name} = {context.Prefix}Label( typeof({GetTypeString( node.Type )}), \"{name}\" );\n" );
            }
            else
            {
                context.LabelOutput.Write( $"var {name} = {context.Prefix}Label( \"{name}\" );\n" );
            }
        }
    }

    // Writes a use of a label, and declares it when this is the first one.
    internal void WriteLabelTarget( LabelTarget node )
    {
        if ( node == null )
        {
            Write( "null", indent: true );
            return;
        }

        WriteLabel( node );
        Write( context.Labels[node], indent: true );
    }

    /// <summary>
    /// Writes the labels of a loop as its last arguments, when its body jumps to one of them.
    /// </summary>
    public void WriteLoopLabels( LabelTarget breakLabel, LabelTarget continueLabel )
    {
        var isUsed = breakLabel != null && context.Labels.ContainsKey( breakLabel ) ||
            continueLabel != null && context.Labels.ContainsKey( continueLabel );

        if ( !isUsed )
            return;

        Write( ",\n" );
        WriteLabelTarget( breakLabel );
        Write( ",\n" );
        WriteLabelTarget( continueLabel );
    }

    public void Write( object value, bool indent = false )
    {
        if ( indent )
        {
            for ( var i = 0; i < context.IndentDepth; i++ )
            {
                context.ExpressionOutput.Write( context.Indention );
            }
        }

        context.ExpressionOutput.Write( value );
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public void Indent()
    {
        context.IndentDepth++;
    }

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public void Outdent()
    {
        context.IndentDepth--;
    }

    public void Dispose() => dispose?.Invoke( this );

}
