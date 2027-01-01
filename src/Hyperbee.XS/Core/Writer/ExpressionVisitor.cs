using System.Collections.ObjectModel;
using System.Linq.Expressions;

namespace Hyperbee.XS.Core.Writer;

internal class ExpressionVisitor( ExpressionWriterContext context ) : DeepVisitor
{
    protected override Expression VisitBinary( BinaryExpression node )
    {
        var isEquality = node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual;
        var isComparison = isEquality || node.NodeType
            is ExpressionType.LessThan or ExpressionType.LessThanOrEqual
            or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual;

        // Equal looks for an operator of the type, which one that compares references did not use.
        var isReference = isEquality && node.Method == null && !node.Left.Type.IsValueType && !node.Right.Type.IsValueType;

        using var writer = context.EnterExpression( isReference ? $"Reference{node.NodeType}" : $"{node.NodeType}" );

        writer.WriteExpression( node.Left );
        writer.Write( ",\n" );

        writer.WriteExpression( node.Right );

        if ( isComparison && (node.Method != null || node.IsLiftedToNull) )
        {
            writer.Write( ",\n" );
            writer.Write( node.IsLiftedToNull ? "true" : "false", indent: true );
        }

        if ( node.Method != null )
        {
            writer.Write( ",\n" );
            writer.WriteMethodInfo( node.Method );
        }
        else if ( isComparison && node.IsLiftedToNull )
        {
            writer.Write( ",\n" );
            writer.Write( "null", indent: true );
        }

        if ( node.Conversion != null )
        {
            writer.Write( ",\n" );
            writer.WriteExpression( node.Conversion );
        }

        return node;
    }

    protected override Expression VisitBlock( BlockExpression node )
    {
        using var writer = context.EnterExpression( "Block" );

        var separator = string.Empty;

        // A block has the type of its last expression unless it says otherwise.
        if ( node.Expressions.Count == 0 || node.Type != node.Expressions[^1].Type )
        {
            writer.WriteType( node.Type );
            separator = ",\n";
        }

        if ( node.Variables.Count > 0 )
        {
            writer.Write( separator );
            writer.WriteParamExpressions( node.Variables, true );
            separator = ",\n";
        }

        foreach ( var expression in node.Expressions )
        {
            writer.Write( separator );
            writer.WriteExpression( expression );
            separator = ",\n";
        }

        return node;
    }

    protected override Expression VisitConditional( ConditionalExpression node )
    {
        using var writer = context.EnterExpression( "Condition" );

        writer.WriteExpression( node.Test );
        writer.Write( ",\n" );

        writer.WriteExpression( node.IfTrue );
        writer.Write( ",\n" );

        writer.WriteExpression( node.IfFalse );
        writer.Write( ",\n" );

        writer.WriteType( node.Type );

        return node;
    }

    protected override Expression VisitConstant( ConstantExpression node )
    {
        using var writer = context.EnterExpression( "Constant", newLine: false );

        writer.Write( node.Value is Type constant
            ? writer.GetTypeExpression( constant )
            : CSharpLiteral.ToText( node.Value, writer.GetTypeString ) );

        // The type of a Type is not public.
        var type = node.Value is Type ? typeof( Type ) : node.Type;

        if ( node.Value == null || type != node.Value.GetType() )
            writer.Write( $", {writer.GetTypeExpression( type )}" );

        return node;
    }

    protected override Expression VisitDebugInfo( DebugInfoExpression node )
    {
        using var writer = context.EnterExpression( node.IsClear ? "ClearDebugInfo" : "DebugInfo", newLine: false );

        writer.Write( $"{context.Prefix}SymbolDocument( {CSharpLiteral.Quote( node.Document.FileName )} )" );

        if ( !node.IsClear )
            writer.Write( $", {node.StartLine}, {node.StartColumn}, {node.EndLine}, {node.EndColumn}" );

        return node;
    }

    protected override Expression VisitDefault( DefaultExpression node )
    {
        if ( node.Type != typeof( void ) )
        {
            using var writer = context.EnterExpression( "Default" );
            writer.WriteType( node.Type );
        }
        else
        {
            using var writer = context.EnterExpression( "Empty", newLine: false );
        }

        return node;
    }

    protected override ElementInit VisitElementInit( ElementInit node )
    {
        using var writer = context.EnterExpression( "ElementInit" );

        writer.WriteMethodInfo( node.AddMethod );
        writer.WriteExpressions( node.Arguments );

        return node;
    }

    protected override Expression VisitExtension( Expression node )
    {
        if ( context.ExtensionWriters is not null )
        {
            foreach ( var writer in context.ExtensionWriters )
            {
                if ( !writer.CanWrite( node ) )
                    continue;

                writer.WriteExpression( node, context );
                return node;
            }
        }

        Visit( node is CompiledScript script ? script.Body : node.Reduce() );

        return node;
    }

    protected override Expression VisitGoto( GotoExpression node )
    {
        using var writer = context.EnterExpression( $"{node.Kind}" );

        writer.WriteLabelTarget( node.Target );

        if ( node.Value != null )
        {
            writer.Write( ",\n" );
            writer.WriteExpression( node.Value );
        }

        if ( node.Type != typeof( void ) )
        {
            writer.Write( ",\n" );
            writer.WriteType( node.Type );
        }

        return node;
    }

    protected override Expression VisitIndex( IndexExpression node )
    {
        if ( node.Indexer != null )
        {
            using var writer = context.EnterExpression( "MakeIndex" );

            writer.WriteOptional( node.Object );
            writer.Write( ",\n" );

            var parameters = node.Indexer.GetIndexParameters().Select( parameter => writer.GetTypeExpression( parameter.ParameterType ) );

            writer.Write( $"{writer.GetTypeExpression( node.Indexer.DeclaringType )}.GetProperty(\"{node.Indexer.Name}\", new Type[] {{ {string.Join( ", ", parameters )} }})", indent: true );

            if ( node.Arguments.Count > 0 )
            {
                writer.WriteParamExpressions( node.Arguments );
            }
            else
            {
                writer.Write( ",\n" );
                writer.Write( "null", indent: true );
            }
        }
        else
        {
            using var writer = context.EnterExpression( "ArrayAccess" );

            writer.WriteExpression( node.Object );

            writer.WriteExpressions( node.Arguments );
        }

        return node;
    }

    protected override Expression VisitInvocation( InvocationExpression node )
    {
        using var writer = context.EnterExpression( "Invoke" );

        writer.WriteExpression( node.Expression );

        writer.WriteExpressions( node.Arguments );

        return node;
    }

    protected override Expression VisitLambda<T>( Expression<T> node )
    {
        using var writer = context.EnterExpression( "Lambda" );

        var isNamed = node.Name != null || node.TailCall;

        if ( isNamed || !IsInferred( node ) )
        {
            writer.WriteType( node.Type );
            writer.Write( ",\n" );
        }

        writer.WriteExpression( node.Body );

        if ( isNamed )
        {
            writer.Write( ",\n" );
            writer.WriteString( node.Name );
            writer.Write( ",\n" );
            writer.Write( node.TailCall ? "true" : "false", indent: true );

            if ( node.Parameters.Count == 0 )
            {
                writer.Write( ",\n" );
                writer.Write( "new ParameterExpression[0]", indent: true );
            }
        }

        writer.WriteParamExpressions( node.Parameters );

        return node;
    }

    // Whether Lambda finds the same delegate type from the body and the parameters alone.
    private static bool IsInferred( LambdaExpression node )
    {
        if ( node.Type.Assembly.IsDynamic )
            return true; // it was made for this signature, and C# cannot name it

        var types = node.Parameters
            .Select( parameter => parameter.IsByRef ? parameter.Type.MakeByRefType() : parameter.Type )
            .Append( node.Body.Type );

        return Expression.GetDelegateType( [.. types] ) == node.Type;
    }

    protected override Expression VisitListInit( ListInitExpression node )
    {
        using var writer = context.EnterExpression( "ListInit" );

        writer.WriteExpression( node.NewExpression );
        writer.Write( ",\n" );

        VisitInitializers( node.Initializers );

        return node;
    }

    protected override Expression VisitMember( MemberExpression node )
    {
        using var writer = context.EnterExpression( "MakeMemberAccess" );

        writer.WriteOptional( node.Expression );
        writer.Write( ",\n" );

        writer.WriteMemberInfo( node.Member );

        return node;
    }

    protected override Expression VisitMemberInit( MemberInitExpression node )
    {
        using var writer = context.EnterExpression( "MemberInit" );

        writer.WriteExpression( node.NewExpression );
        VisitBindings( node.Bindings );

        return node;
    }

    protected override MemberAssignment VisitMemberAssignment( MemberAssignment node )
    {
        using var writer = context.EnterExpression( "Bind" );

        writer.WriteMemberInfo( node.Member );
        writer.Write( ",\n" );
        writer.WriteExpression( node.Expression );

        return node;
    }

    protected override MemberMemberBinding VisitMemberMemberBinding( MemberMemberBinding node )
    {
        using var writer = context.EnterExpression( "MemberBind" );

        writer.WriteMemberInfo( node.Member );
        VisitBindings( node.Bindings );

        return node;
    }

    protected override MemberListBinding VisitMemberListBinding( MemberListBinding node )
    {
        using var writer = context.EnterExpression( "ListBind" );

        writer.WriteMemberInfo( node.Member );
        writer.Write( ",\n" );
        VisitInitializers( node.Initializers );

        return node;
    }

    private void VisitBindings( ReadOnlyCollection<MemberBinding> bindings )
    {
        var writer = context.GetWriter();

        writer.Write( ",\n" );
        writer.Write( "new MemberBinding[] {\n", indent: true );
        writer.Indent();

        for ( var i = 0; i < bindings.Count; i++ )
        {
            VisitMemberBinding( bindings[i] );
            writer.Write( i < bindings.Count - 1 ? ",\n" : "\n" );
        }

        writer.Outdent();
        writer.Write( "}", indent: true );
    }

    protected override Expression VisitMethodCall( MethodCallExpression node )
    {
        using var writer = context.EnterExpression( "Call" );

        if ( node.Object != null )
        {
            writer.WriteExpression( node.Object );
            writer.Write( ",\n" );
        }
        else
        {
            writer.Write( "null,\n", indent: true );
        }

        writer.WriteMethodInfo( node.Method );

        writer.WriteExpressions( node.Arguments );

        return node;
    }

    protected override Expression VisitNew( NewExpression node )
    {
        using var writer = context.EnterExpression( "New" );

        // A struct need not have a constructor.
        if ( node.Constructor == null )
        {
            writer.WriteType( node.Type );
            return node;
        }

        writer.WriteConstructorInfo( node.Constructor );
        writer.WriteExpressions( node.Arguments );

        return node;
    }

    protected override Expression VisitNewArray( NewArrayExpression node )
    {
        using var writer = context.EnterExpression( $"{node.NodeType}" );

        writer.WriteType( node.Type.GetElementType() );
        writer.WriteExpressions( node.Expressions );

        return node;
    }

    protected override Expression VisitParameter( ParameterExpression node )
    {
        var writer = context.GetWriter();
        writer.WriteParameter( node );
        return node;
    }

    protected override Expression VisitLabel( LabelExpression node )
    {
        using var writer = context.EnterExpression( "Label" );

        writer.WriteLabelTarget( node.Target );

        if ( node.DefaultValue != null )
        {
            writer.Write( ",\n" );
            writer.WriteExpression( node.DefaultValue );
        }

        return node;
    }

    protected override LabelTarget VisitLabelTarget( LabelTarget node )
    {
        context.GetWriter()
            .WriteLabel( node );

        return node;
    }

    protected override Expression VisitLoop( LoopExpression node )
    {
        using var writer = context.EnterExpression( "Loop" );

        writer.WriteExpression( node.Body );

        if ( node.BreakLabel != null || node.ContinueLabel != null )
        {
            writer.Write( ",\n" );
            writer.WriteLabelTarget( node.BreakLabel );
        }

        if ( node.ContinueLabel != null )
        {
            writer.Write( ",\n" );
            writer.WriteLabelTarget( node.ContinueLabel );
        }

        return node;
    }

    protected override Expression VisitRuntimeVariables( RuntimeVariablesExpression node )
    {
        using var writer = context.EnterExpression( "RuntimeVariables" );
        writer.WriteParamExpressions( node.Variables, true );
        return node;
    }

    protected override Expression VisitSwitch( SwitchExpression node )
    {
        using var writer = context.EnterExpression( "Switch" );

        // Without a type, a switch has that of its first case, and every other must match it.
        var isPlain = node.Comparison == null &&
            node.Cases.All( switchCase => switchCase.Body.Type == node.Type ) &&
            (node.DefaultBody == null || node.DefaultBody.Type == node.Type);

        if ( !isPlain )
        {
            writer.WriteType( node.Type );
            writer.Write( ",\n" );
        }

        writer.WriteExpression( node.SwitchValue );

        if ( node.DefaultBody != null || !isPlain )
        {
            writer.Write( ",\n" );
            writer.WriteOptional( node.DefaultBody );
        }

        if ( !isPlain )
        {
            writer.Write( ",\n" );

            if ( node.Comparison != null )
                writer.WriteMethodInfo( node.Comparison );
            else
                writer.Write( "null", indent: true );
        }

        VisitSwitchCases( node.Cases );

        return node;
    }

    protected override SwitchCase VisitSwitchCase( SwitchCase node )
    {
        using var writer = context.EnterExpression( "SwitchCase" );

        writer.WriteExpression( node.Body );
        writer.WriteExpressions( node.TestValues );

        return node;
    }

    protected override Expression VisitTry( TryExpression node )
    {
        // Only MakeTry takes a type or a fault, and the bodies may differ when there is a type.
        var isPlain = node.Fault == null &&
            node.Body.Type == node.Type &&
            node.Handlers.All( handler => handler.Body.Type == node.Type );

        using var writer = context.EnterExpression( isPlain ? "TryCatchFinally" : "MakeTry" );

        if ( !isPlain )
        {
            writer.WriteType( node.Type );
            writer.Write( ",\n" );
        }

        writer.WriteExpression( node.Body );
        writer.Write( ",\n" );
        writer.WriteOptional( node.Finally );

        if ( !isPlain )
        {
            writer.Write( ",\n" );
            writer.WriteOptional( node.Fault );

            if ( node.Handlers.Count == 0 )
            {
                writer.Write( ",\n" );
                writer.Write( "null", indent: true );
            }
        }

        VisitCatchBlocks( node.Handlers );

        return node;
    }

    protected override Expression VisitTypeBinary( TypeBinaryExpression node )
    {
        using var writer = context.EnterExpression( $"{node.NodeType}" );
        writer.WriteExpression( node.Expression );
        writer.Write( ",\n" );
        writer.WriteType( node.TypeOperand );
        return node;
    }

    protected override CatchBlock VisitCatchBlock( CatchBlock node )
    {
        using var writer = context.EnterExpression( "MakeCatchBlock" );

        writer.WriteType( node.Test );
        writer.Write( ",\n" );

        if ( node.Variable != null )
        {
            writer.WriteExpression( node.Variable );
            writer.Write( ",\n" );
        }
        else
        {
            writer.Write( "null,\n", indent: true );
        }

        writer.WriteExpression( node.Body );
        writer.Write( ",\n" );

        if ( node.Filter != null )
        {
            writer.WriteExpression( node.Filter );
        }
        else
        {
            writer.Write( "null", indent: true );
        }

        return node;
    }

    protected override Expression VisitUnary( UnaryExpression node )
    {
        if ( node.NodeType == ExpressionType.Throw )
            return VisitThrow( node );

        using var writer = context.EnterExpression( $"{node.NodeType}" );

        writer.WriteExpression( node.Operand );

        var isConversion = node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked;

        if ( isConversion || node.NodeType is ExpressionType.TypeAs or ExpressionType.Unbox )
        {
            writer.Write( ",\n" );
            writer.WriteType( node.Type );
        }

        if ( node.Method != null && !(isConversion && IsFound( node )) )
        {
            writer.Write( ",\n" );
            writer.WriteMethodInfo( node.Method );
        }

        return node;
    }

    private Expression VisitThrow( UnaryExpression node )
    {
        using var writer = context.EnterExpression( node.Operand == null ? "Rethrow" : "Throw" );

        if ( node.Operand != null )
            writer.WriteExpression( node.Operand );

        if ( node.Type != typeof( void ) )
        {
            if ( node.Operand != null )
                writer.Write( ",\n" );

            writer.WriteType( node.Type );
        }

        return node;
    }

    // Whether the conversion finds its method from the two types alone.
    private static bool IsFound( UnaryExpression node )
    {
        try
        {
            return Expression.MakeUnary( node.NodeType, node.Operand, node.Type ).Method == node.Method;
        }
        catch ( InvalidOperationException )
        {
            return false;
        }
    }

    private void VisitInitializers( ReadOnlyCollection<ElementInit> initializers )
    {
        var writer = context.GetWriter();

        writer.Write( "new[] {\n", indent: true );
        writer.Indent();

        var count = initializers.Count;

        for ( var i = 0; i < count; i++ )
        {
            VisitElementInit( initializers[i] );

            if ( i < count - 1 )
            {
                writer.Write( "," );
            }
            writer.Write( "\n" );
        }

        writer.Outdent();
        writer.Write( "}", indent: true );
    }

    private void VisitSwitchCases( ReadOnlyCollection<SwitchCase> cases )
    {
        if ( cases.Count <= 0 )
        {
            return;
        }

        var writer = context.GetWriter();

        writer.Write( ",\n" );
        writer.Write( "new[] {\n", indent: true );
        writer.Indent();

        var count = cases.Count;

        for ( var i = 0; i < count; i++ )
        {
            VisitSwitchCase( cases[i] );

            if ( i < count - 1 )
            {
                writer.Write( "," );
            }
            writer.Write( "\n" );
        }

        writer.Outdent();
        writer.Write( "}", indent: true );
    }

    private void VisitCatchBlocks( ReadOnlyCollection<CatchBlock> handlers )
    {
        if ( handlers == null || handlers.Count <= 0 )
        {
            return;
        }

        var writer = context.GetWriter();

        writer.Write( ",\n" );
        writer.Write( "new[] {\n", indent: true );
        writer.Indent();

        var count = handlers.Count;

        for ( var i = 0; i < count; i++ )
        {
            VisitCatchBlock( handlers[i] );
            if ( i < count - 1 )
            {
                writer.Write( "," );
            }
            writer.Write( "\n" );
        }

        writer.Outdent();
        writer.Write( "}", indent: true );
    }

}
