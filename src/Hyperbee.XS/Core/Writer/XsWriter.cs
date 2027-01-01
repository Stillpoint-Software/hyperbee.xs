using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Hyperbee.XS.Core.Writer;

public sealed class XsWriter( XsWriterContext context, Action<XsWriter> dispose ) : IDisposable
{
    public Expression WriteExpression( Expression node ) => WriteExpression( node, isUsed: true );

    internal Expression WriteExpression( Expression node, bool isUsed )
    {
        var before = context.IsUsed;
        context.IsUsed = isUsed;

        var result = context.Visitor.Visit( node );

        context.IsUsed = before;
        return result;
    }

    /// <summary>
    /// Writes what a prefix operator applies to, in parentheses when it has an operator that binds less tightly.
    /// </summary>
    public void WriteOperand( Expression node ) => context.Visitor.WriteOperand( node, XsPrecedence.Unary );

    [MethodImpl( MethodImplOptions.AggressiveInlining )]
    public void WriteMemberInfo( MemberInfo memberInfo )
    {
        Write( memberInfo.Name );
    }

    public void WriteMethodInfo( MethodInfo methodInfo ) => WriteMethodInfo( methodInfo, null );

    internal void WriteMethodInfo( MethodInfo methodInfo, TupleShape[] shapes )
    {
        Write( methodInfo.Name );

        // Type arguments that the parameters say nothing about can't be left out: list.OfType<int>()

        if ( !methodInfo.IsGenericMethod )
            return;

        var definition = methodInfo.GetGenericMethodDefinition();
        var parameters = definition.GetParameters();

        if ( Array.Exists( methodInfo.GetGenericArguments(), AnonymousTypes.HasNoName ) )
            return;

        if ( shapes == null && Array.TrueForAll( definition.GetGenericArguments(), argument => parameters.Any( parameter => Mentions( parameter.ParameterType, argument ) ) ) )
            return;

        Write( $"<{string.Join( ", ", methodInfo.GetGenericArguments().Select( ( type, i ) => GetTypeString( type, shapes?[i] ) ) )}>" );

        static bool Mentions( Type type, Type argument ) =>
            type == argument ||
            type.HasElementType && Mentions( type.GetElementType()!, argument ) ||
            type.IsGenericType && type.GetGenericArguments().Any( inner => Mentions( inner, argument ) );
    }

    internal static bool IsPatternSwitch( BlockExpression block ) =>
        block.Expressions is [not SwitchExpression, LabelExpression label] && label.Target.Name == XsParser.SwitchBreakName;

    /// <summary>
    /// True when "var" would give a variable another type than it has.
    /// </summary>
    public bool NeedsType( ParameterExpression variable, Expression value )
    {
        // var f = ( int x ) => new { Id = x }, because the type can't be written

        if ( AnonymousTypes.HasNoName( variable.Type ) && value.Type == variable.Type &&
             value is LambdaExpression lambda && !lambda.Parameters.Any( parameter => AnonymousTypes.HasNoName( parameter.Type ) ) )
            return false;

        return !context.Parameters.ContainsKey( variable ) &&
            (value.Type != variable.Type || !TupleShape.AreEqual( TupleNames.Of( variable ), TupleNames.Of( value ) ) || value is LambdaExpression or ConstantExpression { Value: null });
    }

    /// <summary>
    /// Declares the variables of a block that the text would otherwise first name somewhere inside
    /// a statement, where nothing after that statement could see them.
    /// </summary>
    public void WriteDeclarations( IReadOnlyCollection<ParameterExpression> variables, IReadOnlyCollection<Expression> statements )
    {
        foreach ( var variable in variables )
        {
            if ( context.Parameters.ContainsKey( variable ) )
                continue;

            var first = statements.FirstOrDefault( statement => Finder.Mentions( statement, variable ) );

            if ( first == null || first is BinaryExpression { NodeType: ExpressionType.Assign } assign && assign.Left == variable && !Finder.Mentions( assign.Right, variable ) )
                continue;

            if ( XsParser.TupleTarget.FindWritten( first ) is { } taken && taken.Declares( variable ) )
                continue;

            // A type without a name comes from a value that has it

            if ( AnonymousTypes.HasNoName( variable.Type ) && GetEmpty( variable.Type, TupleNames.Of( variable ) ) is { } empty )
            {
                Write( $"var {GetParameterName( variable )} = {empty};\n" );
                continue;
            }

            WriteDeclaredType( variable );
            Write( $" {GetParameterName( variable )};\n" );
        }
    }

    /// <summary>
    /// Writes the condition of a loop, with the variables that each pass has for itself.
    /// </summary>
    /// <param name="variables">The variables that the condition or the step declares.</param>
    /// <param name="test">The condition.</param>
    /// <param name="step">What the loop does after each pass, which the caller writes after the condition, or null.</param>
    public void WriteCondition( IReadOnlyCollection<ParameterExpression> variables, Expression test, Expression step = null )
    {
        Expression[] parts = step is BlockExpression { Variables.Count: 0 } steps ? [test, .. steps.Expressions] : [test, step];

        var isWrapped = false;

        foreach ( var variable in variables )
        {
            if ( context.Parameters.ContainsKey( variable ) || DeclarationFinder.Declares( parts, variable ) )
                continue;

            // The text would first name it in a block, where nothing after the block could see it. This declares it before.

            var empty = GetEmpty( variable.Type, TupleNames.Of( variable ) );
            var type = AnonymousTypes.HasNoName( variable.Type ) ? "var" : GetDeclaredType( variable.Type, TupleNames.Of( variable ) );

            Write( $"( {type} {GetParameterName( variable )} = {empty} ) is _ && " );
            isWrapped = true;
        }

        Write( isWrapped ? "( " : "" );
        WriteExpression( test );
        Write( isWrapped ? " )" : "" );
    }

    /// <summary>
    /// Whether the text so far ends with an operator, after which a declaration needs parentheses.
    /// </summary>
    internal bool IsAfterOperator()
    {
        var output = context.ExpressionOutput.GetStringBuilder();
        var end = output.Length;

        while ( end > 0 && output[end - 1] == ' ' )
            end--;

        return end > 0 && "=+-*/%<>&|^!~?:.".Contains( output[end - 1] ) && !(output[end - 1] == '>' && end > 1 && output[end - 2] == '=');
    }

    /// <summary>
    /// Finds out whether the text of a condition declares a variable where it first names it, as "var x = 1" and
    /// "out int x" do.
    /// </summary>
    private sealed class DeclarationFinder( ParameterExpression variable ) : DeepVisitor
    {
        private bool? _declares;

        public static bool Declares( Expression[] parts, ParameterExpression variable )
        {
            var finder = new DeclarationFinder( variable );

            foreach ( var part in parts )
                finder.Visit( part );

            return finder._declares ?? true;
        }

        public override Expression Visit( Expression node )
        {
            if ( _declares != null || node == null )
                return node;

            switch ( node )
            {
                case BinaryExpression { NodeType: ExpressionType.Assign } assign when assign.Left == variable:
                    _declares = !Finder.Mentions( assign.Right, variable );
                    return node;

                case BlockExpression block when XsParser.TupleTarget.FindWritten( block ) is { } taken && taken.Declares( variable ):
                    _declares = true;
                    return node;

                // These are written in braces, or their parts can be written in another order

                case BlockExpression or LambdaExpression or ConditionalExpression or SwitchExpression or TryExpression or LoopExpression:
                case { CanReduce: true, NodeType: ExpressionType.Extension }:
                    _declares = Finder.Mentions( node, variable ) ? false : null;
                    return node;

                default:
                    return base.Visit( node );
            }
        }

        protected override Expression VisitMethodCall( MethodCallExpression node )
        {
            Visit( node.Object );
            VisitArguments( node.Method.GetParameters(), node.Arguments );
            return node;
        }

        protected override Expression VisitNew( NewExpression node )
        {
            VisitArguments( node.Constructor?.GetParameters() ?? [], node.Arguments );
            return node;
        }

        private void VisitArguments( ParameterInfo[] parameters, ReadOnlyCollection<Expression> arguments )
        {
            for ( var i = 0; i < arguments.Count && _declares == null; i++ )
            {
                if ( arguments[i] == variable && i < parameters.Length && parameters[i].IsOut )
                    _declares = true;
                else
                    Visit( arguments[i] );
            }
        }

        protected override Expression VisitParameter( ParameterExpression node )
        {
            if ( node == variable )
                _declares = false;

            return node;
        }
    }

    // The default of a type, without its name when it has none. Null when there is no way to write that.

    internal string GetEmpty( Type type, TupleShape shape )
    {
        if ( !AnonymousTypes.HasNoName( type ) )
            return $"default( {GetTypeString( type, shape )} )";

        if ( TupleValue.IsTuple( type ) )
        {
            var values = TupleValue.TypesOf( type ).Select( ( item, i ) => GetEmpty( item, shape?.Parts[i] ) ).ToArray();

            return Array.IndexOf( values, null ) < 0
                ? $"( {string.Join( ", ", values.Select( ( value, i ) => shape?.Names?[i] is { } name ? $"{name}: {value}" : value ) )} )"
                : null;
        }

        if ( IsPair( type ) )
            return GetPairs( type.GetGenericArguments() ) is { } pairs ? $"{pairs}.FirstOrDefault( item => false )" : null;

        // A function that is used before it is set

        if ( AnonymousTypes.IsFunction( type ) )
        {
            var invoke = type.GetMethod( "Invoke" )!;
            Type[] types = [.. invoke.GetParameters().Select( parameter => parameter.ParameterType ), invoke.ReturnType];

            if ( Array.Exists( types, AnonymousTypes.HasNoName ) )
                return null;

            return GetFunction( invoke );
        }

        return GetSample( type, shape ) is { } sample ? $"(false ? {sample} : null)" : null;
    }

    // ( int p0 ) => default( int )

    private string GetFunction( MethodInfo invoke )
    {
        var types = invoke.GetParameters().Select( parameter => parameter.ParameterType ).ToArray();

        if ( Array.Exists( types, AnonymousTypes.HasNoName ) )
            return null;

        var result = invoke.ReturnType == typeof( void ) ? "{ }" : GetEmpty( invoke.ReturnType, null );

        if ( result == null )
            return null;

        var parameters = invoke.GetParameters().Select( ( item, i ) => XsParser.ModifierOf( item ) is { } word
            ? $"{word} {GetTypeString( item.ParameterType.GetElementType()! )} p{i}"
            : $"{GetTypeString( item.ParameterType )} p{i}" );

        return $"( {string.Join( ", ", parameters )} ) => {result}";
    }

    // An empty List of something without a name

    internal string GetEmptyList( Type type, TupleShape shape ) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof( List<> ) && GetEmpty( type.GetGenericArguments()[0], shape?.Parts[0] ) is { } item
            ? $"[{item}].FindAll( item => false )"
            : null;

    private static bool IsPair( Type type ) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof( KeyValuePair<,> );

    private string GetPairs( Type[] types ) => GetEmpty( types[0], null ) is { } key && GetEmpty( types[1], null ) is { } value
        ? $"new[] {{ 1 }}.ToDictionary( item => {key}, item => {value} )"
        : null;

    private string GetSample( Type type, TupleShape shape )
    {
        if ( AnonymousTypes.IsAnonymous( type ) )
        {
            var values = type.GetProperties().Select( property => (property.Name, Value: GetEmpty( property.PropertyType, null )) ).ToArray();

            return values.Length == 0 ? "new { }"
                : Array.Exists( values, item => item.Value == null ) ? null
                : $"new {{ {string.Join( ", ", values.Select( item => $"{item.Name} = {item.Value}" ) )} }}";
        }

        if ( type.IsArray && type.GetArrayRank() == 1 )
            return GetEmpty( type.GetElementType()!, shape?.Parts[0] ) is { } element ? $"new[] {{ {element} }}" : null;

        if ( typeof( Delegate ).IsAssignableFrom( type ) && type.Name.StartsWith( "Func`", StringComparison.Ordinal ) )
            return GetFunction( type.GetMethod( "Invoke" )! ) is { } function ? $"({function})" : null;

        if ( type.IsGenericType && type.GetGenericArguments() is [var key, var element2] )
        {
            var pair = type.GetGenericTypeDefinition();

            if ( pair == typeof( Dictionary<,> ) )
                return GetPairs( [key, element2] );

            var method = pair == typeof( ILookup<,> ) ? "ToLookup" : pair == typeof( IGrouping<,> ) ? "GroupBy" : null;

            return method != null && GetEmpty( key, null ) is { } keyText && GetEmpty( element2, null ) is { } valueText
                ? $"new[] {{ 1 }}.{method}( item => {keyText}, item => {valueText} ){(method == "GroupBy" ? ".First()" : "")}"
                : null;
        }

        if ( !type.IsGenericType || type.GetGenericArguments() is not [var held] || GetEmpty( held, shape?.Parts[0] ) is not { } item )
            return null;

        var definition = type.GetGenericTypeDefinition();

        return definition == typeof( List<> ) ? $"[{item}]"
            : definition == typeof( HashSet<> ) ? $"new[] {{ {item} }}.ToHashSet()"
            : definition == typeof( IEnumerable<> ) ? $"new[] {{ {item} }}.Select( item => item )"
            : definition == typeof( IOrderedEnumerable<> ) ? $"new[] {{ {item} }}.OrderBy( item => 1 )"
            : definition == typeof( IQueryable<> ) ? $"new[] {{ {item} }}.AsQueryable()"
            : definition == typeof( Task<> ) ? $"Task.FromResult( {item} )"
            : null;
    }

    private sealed class Finder( ParameterExpression variable ) : DeepVisitor
    {
        private bool _found;

        public static bool Mentions( Expression expression, ParameterExpression variable )
        {
            var finder = new Finder( variable );
            finder.Visit( expression );
            return finder._found;
        }

        public override Expression Visit( Expression node ) => _found ? node : base.Visit( node );

        protected override Expression VisitParameter( ParameterExpression node )
        {
            _found |= node == variable;
            return node;
        }

        // A block that declares it again has one of its own
        protected override Expression VisitBlock( BlockExpression node ) =>
            node.Variables.Contains( variable ) ? node : base.VisitBlock( node );
    }

    public void WriteConstructorInfo( ConstructorInfo constructorInfo )
    {
        var declaringType = GetTypeString( constructorInfo.DeclaringType );
        Write( declaringType );
    }

    public void WriteTerminated()
    {
        if ( !context.SkipTerminated )
            Write( ";\n" );

        context.SkipTerminated = false;
    }

    /// <summary>
    /// Writes an expression as a statement, with the ';' it needs.
    /// </summary>
    public void WriteStatement( Expression node ) => WriteStatement( node, isUsed: false );

    // The last statement of a block gives its value

    internal void WriteStatements( IReadOnlyList<Expression> statements, bool isUsed )
    {
        for ( var i = 0; i < statements.Count; i++ )
            WriteStatement( statements[i], isUsed && i == statements.Count - 1 );
    }

    private void WriteStatement( Expression node, bool isUsed )
    {
        var output = context.ExpressionOutput.GetStringBuilder();
        var start = output.Length;

        var bodyEnd = context.BodyEnd;

        context.Statement = Unwrap( node );
        WriteExpression( node, isUsed );

        // "{ 5; } -x" can be one statement or two, so a ';' has to say that it is two

        if ( bodyEnd > 0 && IsSignAfter( output, bodyEnd, start ) )
            output.Insert( bodyEnd, ';' );

        // A '}' ends the statement only when it closes the body of the whole statement
        if ( !IsStatementForm( node, output, start ) )
            context.SkipTerminated = false;

        WriteTerminated();
        context.BodyEnd = FindBodyEnd( output );

        static bool IsSignAfter( StringBuilder output, int bodyEnd, int start )
        {
            for ( var i = bodyEnd; i < output.Length; i++ )
            {
                if ( !char.IsWhiteSpace( output[i] ) )
                    return i >= start && output[i] is '-' or '+';
            }

            return false;
        }

        static int FindBodyEnd( StringBuilder output )
        {
            var end = output.Length;

            while ( end > 0 && char.IsWhiteSpace( output[end - 1] ) )
                end--;

            return end > 0 && output[end - 1] == '}' ? end : 0;
        }

        static Expression Unwrap( Expression node ) => node switch
        {
            BlockExpression { Variables.Count: 0, Expressions: [var only] } => Unwrap( only ),
            LabelExpression { DefaultValue: { } value and not DefaultExpression } => Unwrap( value ),
            _ => node
        };

        static bool IsStatementForm( Expression node, StringBuilder output, int start ) => node switch
        {
            BlockExpression when ObjectCopy.FindWritten( node ) != null || ListValue.FindFilled( node ) != null || XsParser.TupleTarget.FindWritten( node ) != null => false,
            BlockExpression { Variables.Count: 0, Expressions: [var only] } => IsStatementForm( only, output, start ),
            LabelExpression { DefaultValue: { } value and not DefaultExpression } => IsStatementForm( value, output, start ),
            ConditionalExpression => StartsWith( output, start, "if" ), // and not "a ? b : c"
            DefaultExpression => node.Type == typeof( void ),
            _ when node.NodeType == ExpressionType.Extension => !StartsWith( output, start, "await" ),
            _ => node is BlockExpression or GotoExpression or LabelExpression or LoopExpression or SwitchExpression or TryExpression
        };

        static bool StartsWith( StringBuilder output, int start, string word )
        {
            while ( start < output.Length && char.IsWhiteSpace( output[start] ) )
                start++;

            return start + word.Length <= output.Length && output.ToString( start, word.Length ) == word;
        }

    }

    /// <summary>
    /// Writes the body of a statement such as an if, a try or a loop, always in braces.
    /// </summary>
    public void WriteBody( Expression node ) => WriteBody( node, hasValue: true );

    internal void WriteBody( Expression node, bool hasValue )
    {
        Write( "{\n", indent: true );
        Indent();

        if ( node is BlockExpression block && !IsPatternSwitch( block ) )
        {
            WriteDeclarations( block.Variables, block.Expressions );

            WriteStatements( block.Expressions, context.IsUsed && hasValue );
        }
        else if ( node is not DefaultExpression || node.Type != typeof( void ) )
        {
            WriteStatement( node, context.IsUsed && hasValue );
        }

        if ( !hasValue )
            WriteNoValue( node );

        Outdent();
        Write( "}\n", indent: true );
        context.SkipTerminated = true;
    }

    /// <summary>
    /// Ends the statements of something without a value, when the last one would give it one. An "if" or a "switch"
    /// has a value when it is last.
    /// </summary>
    public void WriteNoValue( Expression last )
    {
        if ( GivesValue( last ) )
            Write( "{ }\n" );
    }

    internal static bool GivesValue( Expression node ) => node switch
    {
        BlockExpression block when XsParser.FindAssignment( block ) != null || XsParser.TupleTarget.FindWritten( block ) != null => true,
        BlockExpression block when IsPatternSwitch( block ) => GivesValue( block.Expressions[0] ),
        BlockExpression block => GivesValue( block.Expressions[^1] ),
        ConditionalExpression { IfFalse: DefaultExpression { Type: var type } } choice when type == typeof( void ) => GivesValue( choice.IfTrue ),
        ConditionalExpression choice => GivesValue( choice.IfTrue ) && GivesValue( choice.IfFalse ),
        SwitchExpression choice => choice.Cases.Any( item => GivesValue( item.Body ) ) || choice.DefaultBody != null && GivesValue( choice.DefaultBody ),
        _ => node.Type != typeof( void )
    };

    /// <summary>
    /// Writes the type of an expression, with the names of its tuples: ( int id, string name ).
    /// </summary>
    public void WriteTypeOf( Expression node ) => Write( GetTypeString( node.Type, TupleNames.Of( node ) ) );

    /// <summary>
    /// Writes the type of a variable, as in "int? x". After "is", "as" and "new" such a type has its full name.
    /// </summary>
    public void WriteDeclaredType( Expression node ) => Write( GetDeclaredType( node.Type, TupleNames.Of( node ) ) );

    internal string GetDeclaredType( Type type, TupleShape shape )
    {
        if ( shape != null )
            return GetTypeString( type, shape );

        if ( type.IsArray )
            return GetTypeString( type );

        if ( Nullable.GetUnderlyingType( type ) is { } value )
            return $"{GetDeclaredType( value, null )}?";

        return TupleValue.IsTuple( type )
            ? $"( {string.Join( ", ", TupleValue.TypesOf( type ).Select( item => GetDeclaredType( item, null ) ) )} )"
            : GetTypeString( type );
    }

    internal string GetTypeString( Type type, TupleShape shape )
    {
        if ( shape == null )
            return GetTypeString( type );

        if ( type.IsArray )
        {
            var ranks = string.Empty;

            for ( ; type.IsArray; type = type.GetElementType()! )
            {
                ranks += $"[{new string( ',', type.GetArrayRank() - 1 )}]";
                shape = shape?.Parts[0];
            }

            return GetTypeString( type, shape ) + ranks;
        }

        var arguments = TupleValue.TypesOf( type ).Select( ( argument, i ) => GetTypeString( argument, shape.Parts[i] ) ).ToArray();

        if ( TupleValue.IsTuple( type ) )
            return $"( {string.Join( ", ", arguments.Select( ( argument, i ) => shape.Names?[i] == null ? argument : $"{argument} {shape.Names[i]}" ) )} )";

        return Nullable.GetUnderlyingType( type ) != null ? $"{arguments[0]}?" : $"{type.Name.Split( '`' )[0]}<{string.Join( ", ", arguments )}>";
    }

    public string GetTypeString( Type type )
    {
        // int[][,] is an array of int[,], so the outermost array comes first

        if ( type.IsArray )
        {
            var ranks = string.Empty;

            for ( ; type.IsArray; type = type.GetElementType()! )
                ranks += $"[{new string( ',', type.GetArrayRank() - 1 )}]";

            return GetTypeString( type ) + ranks;
        }

        if ( TryGetCSharpType( type, out var typeName ) )
        {
            return typeName;
        }

        if ( AnonymousTypes.IsAnonymous( type ) )
            throw new NotSupportedException( "XS has no text form here, because the type of an anonymous object has no name." );

        if ( type.IsGenericType )
        {
            var genericTypeDefinition = type.GetGenericTypeDefinition();
            var genericArguments = type.GetGenericArguments();

            // Get the base type name without the backtick
            var baseTypeName = genericTypeDefinition.Name;
            var backtickIndex = baseTypeName.IndexOf( '`' );
            if ( backtickIndex > 0 )
            {
                baseTypeName = baseTypeName[..backtickIndex];
            }

            // Recursively build the string for generic arguments without wrapping in typeof
            var genericArgumentsString = string.Join( ", ", genericArguments.Select( argument => GetDeclaredType( argument, null ) ) );
            return $"{baseTypeName}<{genericArgumentsString}>";
        }

        return type.Name;
    }

    public void WriteType( Type type )
    {
        Write( GetTypeString( type ) );
    }

    public void WriteExpressions<T>( ReadOnlyCollection<T> collection ) where T : Expression
    {
        if ( collection.Count > 0 )
        {
            var count = collection.Count;

            for ( var i = 0; i < count; i++ )
            {
                WriteExpression( collection[i] );
            }
        }
    }

    public void WriteParameter( ParameterExpression node )
    {
        if ( context.Parameters.ContainsKey( node ) )
            Write( GetParameterName( node ) );
        else
            Write( $"var {GetParameterName( node )}", indent: true );
    }

    /// <summary>
    /// The name a variable has in the text, which differs from its own when another variable has that one.
    /// </summary>
    public string GetParameterName( ParameterExpression node )
    {
        if ( !context.Parameters.TryGetValue( node, out var name ) )
        {
            name = NameGenerator.GenerateIdentifier( node.Name, node.Type, context.Parameters.ContainsValue );
            context.Parameters.Add( node, name );
        }

        return name;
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

        // What was ended before this text no longer ends the statement.
        context.SkipTerminated = false;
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

    private static bool TryGetCSharpType( Type type, out string typeName )
    {
        if ( type == typeof( int ) ) typeName = "int";
        else if ( type == typeof( string ) ) typeName = "string";
        else if ( type == typeof( bool ) ) typeName = "bool";
        else if ( type == typeof( object ) ) typeName = "object";
        else if ( type == typeof( void ) ) typeName = "null";
        else if ( type == typeof( double ) ) typeName = "double";
        else if ( type == typeof( float ) ) typeName = "float";
        else if ( type == typeof( long ) ) typeName = "long";
        else if ( type == typeof( short ) ) typeName = "short";
        else if ( type == typeof( byte ) ) typeName = "byte";
        else if ( type == typeof( char ) ) typeName = "char";
        else if ( type == typeof( decimal ) ) typeName = "decimal";
        else if ( type == typeof( sbyte ) ) typeName = "sbyte";
        else if ( type == typeof( ushort ) ) typeName = "ushort";
        else if ( type == typeof( uint ) ) typeName = "uint";
        else if ( type == typeof( ulong ) ) typeName = "ulong";
        else if ( type == typeof( object ) ) typeName = "object";
        else if ( type == typeof( void ) ) typeName = "null";
        else
        {
            typeName = null;
            return false;
        }
        return true;
    }

    public void Dispose() => dispose?.Invoke( this );

}
