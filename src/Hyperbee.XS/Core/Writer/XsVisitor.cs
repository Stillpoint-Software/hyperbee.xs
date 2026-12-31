using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Hyperbee.XS.Core.Writer;

internal class XsVisitor( XsWriterContext context ) : DeepVisitor
{
    private bool _isChecked;
    private Expression _typedLambda; // one that goes to a place with its type

    // Writes "checked( ... )" around arithmetic that is an error when it doesn't fit, and "unchecked( ... )"
    // around any other arithmetic inside that.

    private bool WriteChecked( Expression node )
    {
        if ( CheckedMath.StateOf( node ) is not { } isChecked || isChecked == _isChecked )
            return false;

        using var writer = context.GetWriter();

        writer.Write( isChecked ? "checked( " : "unchecked( " );
        _isChecked = isChecked;
        Visit( node );
        _isChecked = !isChecked;
        writer.Write( " )" );
        return true;
    }

    protected override Expression VisitBinary( BinaryExpression node )
    {
        if ( WriteChecked( node ) )
            return node;

        using var writer = context.GetWriter();

        if ( node.NodeType == ExpressionType.ArrayIndex )
        {
            WriteOperand( node.Left, XsPrecedence.Primary );
            writer.Write( "[" );
            writer.WriteExpression( node.Right );
            writer.Write( "]" );
            return node;
        }

        // Operators of the same level group to the left, except these, which group to the right.
        var precedence = XsPrecedence.Of( node );
        var rightAssociative = precedence is XsPrecedence.Assignment or XsPrecedence.Coalesce or XsPrecedence.Power;

        var (left, right) = ConcatOperands( node );

        var isTyped = node.NodeType == ExpressionType.Assign && left is ParameterExpression declared && writer.NeedsType( declared, right );

        // x = ( var y = 1 )

        var isApart = node.NodeType == ExpressionType.Assign && left is ParameterExpression first && !context.Parameters.ContainsKey( first ) && writer.IsAfterOperator();

        if ( isApart )
            writer.Write( "( " );

        if ( isTyped )
        {
            var variable = (ParameterExpression) left;

            writer.WriteDeclaredType( variable );
            writer.Write( $" {writer.GetParameterName( variable )}" );
        }
        else
        {
            WriteOperand( left, rightAssociative ? precedence + 1 : precedence );
        }

        switch ( node.NodeType )
        {
            case ExpressionType.Equal:
                writer.Write( " == " );
                break;
            case ExpressionType.NotEqual:
                writer.Write( " != " );
                break;
            case ExpressionType.Assign:
                writer.Write( " = " );
                break;
            case ExpressionType.Add:
            case ExpressionType.AddChecked:
                writer.Write( " + " );
                break;
            case ExpressionType.Subtract:
            case ExpressionType.SubtractChecked:
                writer.Write( " - " );
                break;
            case ExpressionType.Multiply:
            case ExpressionType.MultiplyChecked:
                writer.Write( " * " );
                break;
            case ExpressionType.Divide:
                writer.Write( " / " );
                break;
            case ExpressionType.Modulo:
                writer.Write( " % " );
                break;
            case ExpressionType.Power:
                writer.Write( " ** " );
                break;
            case ExpressionType.LessThan:
                writer.Write( " < " );
                break;
            case ExpressionType.LessThanOrEqual:
                writer.Write( " <= " );
                break;
            case ExpressionType.GreaterThan:
                writer.Write( " > " );
                break;
            case ExpressionType.GreaterThanOrEqual:
                writer.Write( " >= " );
                break;
            case ExpressionType.Coalesce:
                writer.Write( " ?? " );
                break;
            case ExpressionType.AndAlso:
                writer.Write( " && " );
                break;
            case ExpressionType.OrElse:
                writer.Write( " || " );
                break;
            case ExpressionType.And:
                writer.Write( " & " );
                break;
            case ExpressionType.Or:
                writer.Write( " | " );
                break;
            case ExpressionType.RightShift:
                writer.Write( node.Method?.Name == "op_UnsignedRightShift" ? " >>> " : " >> " );
                break;
            case ExpressionType.LeftShift:
                writer.Write( " << " );
                break;
            case ExpressionType.ExclusiveOr:
                writer.Write( " ^ " );
                break;
            case ExpressionType.AddAssign:
            case ExpressionType.AddAssignChecked:
                writer.Write( " += " );
                break;
            case ExpressionType.SubtractAssign:
            case ExpressionType.SubtractAssignChecked:
                writer.Write( " -= " );
                break;
            case ExpressionType.MultiplyAssign:
            case ExpressionType.MultiplyAssignChecked:
                writer.Write( " *= " );
                break;
            case ExpressionType.DivideAssign:
                writer.Write( " /= " );
                break;
            case ExpressionType.ModuloAssign:
                writer.Write( " %= " );
                break;
            case ExpressionType.PowerAssign:
                writer.Write( " **= " );
                break;
            case ExpressionType.AndAssign:
                writer.Write( " &= " );
                break;
            case ExpressionType.OrAssign:
                writer.Write( " |= " );
                break;
            case ExpressionType.RightShiftAssign:
                writer.Write( " >>= " );
                break;
            case ExpressionType.LeftShiftAssign:
                writer.Write( " <<= " );
                break;
            case ExpressionType.ExclusiveOrAssign:
                writer.Write( " ^= " );
                break;
        }

        if ( node.NodeType == ExpressionType.Assign )
            _typedLambda = left.Type == right.Type ? right : null;

        if ( node.NodeType == ExpressionType.Assign && !isTyped && IsNullWithoutName( right ) )
            writer.Write( "null" );
        else
            WriteOperand( right, rightAssociative ? precedence : precedence + 1 );

        if ( isApart )
            writer.Write( " )" );

        return node;
    }

    // Beside something of its type, null needs no type, which has no name

    private static bool IsNullWithoutName( Expression node ) =>
        node is DefaultExpression or ConstantExpression { Value: null } && !node.Type.IsValueType && AnonymousTypes.HasNoName( node.Type );

    // Joining text boxes a value that is not text. XS does that itself when it reads "a" + 1, so
    // the cast is left out, as long as the other side is still text.
    private static (Expression Left, Expression Right) ConcatOperands( BinaryExpression node )
    {
        if ( node.Method?.DeclaringType != typeof( string ) || node.Method.Name != nameof( string.Concat ) )
            return (node.Left, node.Right);

        if ( node.Left.Type == typeof( string ) )
            return (node.Left, Unbox( node.Right ));

        return node.Right.Type == typeof( string ) ? (Unbox( node.Left ), node.Right) : (node.Left, node.Right);

        static Expression Unbox( Expression value ) =>
            value is UnaryExpression { NodeType: ExpressionType.Convert } convert && convert.Type == typeof( object ) && convert.Operand.Type.IsValueType
                ? convert.Operand
                : value;
    }

    // Writes an expression inside a larger one, in parentheses when it binds less tightly than
    // its place needs.
    internal void WriteOperand( Expression node, int precedence )
    {
        using var writer = context.GetWriter();

        if ( XsPrecedence.Of( node ) >= precedence )
        {
            writer.WriteExpression( node );
            return;
        }

        writer.Write( "(" );
        writer.WriteExpression( node );
        writer.Write( ")" );
    }

    protected override Expression VisitBlock( BlockExpression node )
    {
        using var writer = context.GetWriter();

        // A break needs a switch to leave, and the one that a pattern switch came from is gone

        if ( XsWriter.IsPatternSwitch( node ) )
        {
            writer.Write( "switch ( 0 ) {\ndefault:\n" );
            writer.WriteBody( node.Expressions[0] );
            writer.Write( "}\n" );
            context.SkipTerminated = true;
            return node;
        }

        if ( XsParser.FindAssignment( node ) is { } assignment )
        {
            writer.WriteExpression( assignment );
            return node;
        }

        if ( XsParser.TupleTarget.FindWritten( node ) is { } taken )
        {
            // x = ( var ( a, b ) = t )

            var isApart = node.Variables.Any( taken.Declares ) && writer.IsAfterOperator();

            writer.Write( isApart ? "( " : "" );
            WritePlaces( taken.Places );
            writer.Write( " = " );
            WriteOperand( taken.Right, XsPrecedence.Assignment );
            writer.Write( isApart ? " )" : "" );
            return node;
        }

        if ( ObjectCopy.FindWritten( node ) is { } copy )
        {
            WriteOperand( copy.Source, XsPrecedence.Unary );
            writer.Write( " with { " );

            for ( var i = 0; i < copy.Names.Length; i++ )
            {
                writer.Write( $"{(i > 0 ? ", " : "")}{copy.Names[i]} = " );
                writer.WriteExpression( copy.Values[i] );
            }

            writer.Write( copy.Names.Length > 0 ? " }" : "}" );
            return node;
        }

        // [1, .. a], and [1, .. a].ToArray() for an array

        if ( ListValue.FindFilled( node ) is { } filled )
        {
            writer.Write( "[" );

            for ( var i = 0; i < filled.Count; i++ )
            {
                writer.Write( i > 0 ? ", " : "" );
                writer.Write( filled[i].IsSpread ? ".. " : "" );
                writer.WriteExpression( filled[i].Value );
            }

            writer.Write( node.Type.IsArray ? "].ToArray()" : "]" );
            return node;
        }

        var count = node.Expressions.Count;
        if ( count == 1 && node.Variables.Count == 0 && !context.ForceBlock )
        {
            writer.WriteExpression( node.Expressions[0], context.IsUsed );
            return node;
        }

        context.ForceBlock = false;

        writer.Write( "{\n", indent: true );
        writer.Indent();
        writer.WriteDeclarations( node.Variables, node.Expressions );

        writer.WriteStatements( node.Expressions, context.IsUsed );

        writer.Outdent();
        writer.Write( "}\n", indent: true );
        context.SkipTerminated = true;

        return node;
    }

    // var ( a, b ) when every place is a new variable, and ( a, int b, var c ) for any others

    private void WritePlaces( XsParser.TuplePlace[] places )
    {
        using var writer = context.GetWriter();

        var isNew = AreNew( places );

        writer.Write( isNew ? "var " : "" );
        Write( places );

        bool AreNew( XsParser.TuplePlace[] items ) => Array.TrueForAll( items, item => item.Nested != null
            ? AreNew( item.Nested )
            : item.Target == null && item.DeclaredType == null && (item.Variable == null || !context.Parameters.ContainsKey( item.Variable )) );

        void Write( XsParser.TuplePlace[] items )
        {
            for ( var i = 0; i < items.Length; i++ )
            {
                writer.Write( i == 0 ? "( " : ", " );

                if ( items[i].Nested is { } nested )
                    Write( nested );
                else if ( items[i].Target is { } target )
                    writer.WriteExpression( target );
                else
                    WriteVariable( items[i] );
            }

            writer.Write( " )" );
        }

        void WriteVariable( XsParser.TuplePlace place )
        {
            if ( !isNew && (place.Variable == null || !context.Parameters.ContainsKey( place.Variable )) )
                writer.Write( place.DeclaredType == null ? "var " : $"{writer.GetDeclaredType( place.DeclaredType, place.Shape )} " );

            writer.Write( place.Variable == null ? "_" : writer.GetParameterName( place.Variable ) );
        }
    }

    /// <summary>
    /// Whether an "if" can be written as "a ? b : c".
    /// </summary>
    internal static bool IsChoice( ConditionalExpression node )
    {
        return node.Type != typeof( void ) && IsValue( node.IfTrue ) && IsValue( node.IfFalse ) && !(HasNoType( node.IfTrue ) && HasNoType( node.IfFalse ));

        bool IsValue( Expression value ) => value.Type == node.Type && value is not LambdaExpression && XsPrecedence.Of( value ) > XsPrecedence.Lowest;

        static bool HasNoType( Expression value ) => value is ConstantExpression { Value: null } || IsNullWithoutName( value );
    }

    protected override Expression VisitConditional( ConditionalExpression node )
    {
        using var writer = context.GetWriter();

        if ( node != context.Statement && IsChoice( node ) )
        {
            WriteOperand( node.Test, XsPrecedence.Coalesce );
            writer.Write( " ? " );
            WriteSide( node.IfTrue );
            writer.Write( " : " );

            if ( node.IfFalse is ConditionalExpression )
                writer.WriteExpression( node.IfFalse );
            else
                WriteSide( node.IfFalse );

            return node;
        }

        void WriteSide( Expression value )
        {
            if ( IsNullWithoutName( value ) )
                writer.Write( "null" );
            else
                WriteOperand( value, XsPrecedence.Coalesce );
        }

        writer.Write( "if(" );//, indent: true );
        writer.WriteExpression( node.Test );
        writer.Write( ")\n" );

        writer.WriteBody( node.IfTrue );

        if ( node.IfFalse != null && node.IfFalse.NodeType != ExpressionType.Default )
        {
            writer.Write( "else\n", indent: true );
            writer.WriteBody( node.IfFalse );
        }

        return node;
    }

    protected override Expression VisitConstant( ConstantExpression node )
    {
        using var writer = context.GetWriter();

        if ( node.Value is Type { IsGenericType: true } or Type { IsArray: true } )
            writer.Write( writer.GetTypeString( (Type) node.Value, TupleNames.Of( node ) ) );
        else
            writer.Write( XsLiteral.ToText( node.Value ) );

        return node;
    }

    protected override Expression VisitDefault( DefaultExpression node )
    {
        using var writer = context.GetWriter();

        if ( AnonymousTypes.HasNoName( node.Type ) && writer.GetEmpty( node.Type, TupleNames.Of( node ) ) is { } empty )
        {
            writer.Write( empty );
        }
        else if ( node.Type != typeof( void ) )
        {
            writer.Write( "default(" );
            writer.WriteDeclaredType( node );
            writer.Write( ")" );
        }
        else
        {
            // Not "null", which has a value

            writer.Write( "{ }\n" );
            context.SkipTerminated = true;
        }

        return node;
    }

    protected override ElementInit VisitElementInit( ElementInit node )
    {
        using var writer = context.GetWriter();

        var count = node.Arguments.Count;

        if ( count > 1 )
            writer.Write( "{ " );

        for ( var i = 0; i < count; i++ )
        {
            var argument = node.Arguments[i];

            writer.WriteExpression( argument );

            if ( i < count - 1 )
                writer.Write( ", " );

        }

        if ( count > 1 )
            writer.Write( " }" );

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
        var writer = context.GetWriter();

        // var x = { return 5; };

        if ( context.IsUsed && context.Statement != node )
        {
            writer.WriteBody( node );
            return node;
        }

        switch ( node.Kind )
        {
            case GotoExpressionKind.Break:
                writer.Write( "break;\n", indent: true );
                context.SkipTerminated = true;
                break;

            case GotoExpressionKind.Continue:
                writer.Write( "continue;\n", indent: true );
                context.SkipTerminated = true;
                break;

            case GotoExpressionKind.Goto:
                writer.Write( $"goto {node.Target.Name};\n", indent: true );
                context.SkipTerminated = true;
                break;

            case GotoExpressionKind.Return:
                writer.Write( "return", indent: true );
                if ( node.Value != null )
                {
                    writer.Write( " " );
                    writer.WriteExpression( node.Value );
                }
                writer.Write( ";\n" );

                // var x = if ( a ) return 5; is an int. Beside "return 2.5;" the text has "return 5D;", so it says "int" after it.

                if ( context.IsUsed && node.Value != null && node.Type != typeof( void ) && node.Type != node.Value.Type )
                {
                    writer.Write( "", indent: true );
                    writer.WriteExpression( Expression.Default( node.Type ) );
                    writer.Write( ";\n" );
                }

                context.SkipTerminated = true;
                break;

            default:
                writer.Write( node.Kind.ToString() );  // TODO: Handle other cases
                break;
        }

        return node;
    }

    protected override Expression VisitIndex( IndexExpression node )
    {
        using var writer = context.GetWriter();

        var span = SpanItems.SpanOf( node );

        WriteOperand( span ?? node.Object, XsPrecedence.Primary );
        writer.Write( "[" );

        var count = node.Arguments.Count;

        for ( var i = span == null ? 0 : 1; i < count; i++ )
        {
            var argument = node.Arguments[i];

            writer.WriteExpression( argument );
            if ( i < count - 1 )
                writer.Write( "," );
        }

        writer.Write( "]" );

        return node;

    }

    protected override Expression VisitInvocation( InvocationExpression node )
    {
        using var writer = context.GetWriter();

        WriteOperand( node.Expression, XsPrecedence.Primary );

        writer.Write( "(" );

        var count = node.Arguments.Count;
        var parameters = node.Expression.Type.GetMethod( "Invoke" )!.GetParameters();

        for ( var i = 0; i < count; i++ )
        {
            var argument = node.Arguments[i];
            _typedLambda = argument.Type == parameters[i].ParameterType ? argument : null;

            if ( XsParser.IsTarget( argument ) && XsParser.ModifierOf( parameters[i] ) is { } word and not "in" )
                writer.Write( $"{word} " );

            writer.WriteExpression( argument );
            if ( i < count - 1 )
                writer.Write( "," );
        }

        writer.Write( ")" );


        return node;
    }

    // Whether a lambda has its type without anything that says it

    private static bool HasOwnType( LambdaExpression node ) =>
        AnonymousTypes.HasNoName( node.Type ) ||
        Expression.GetDelegateType( [.. node.Parameters.Select( parameter => parameter.IsByRef ? parameter.Type.MakeByRefType() : parameter.Type ), node.ReturnType] ) == node.Type;

    protected override Expression VisitLambda<T>( Expression<T> node )
    {
        using var writer = context.GetWriter();

        // new Predicate<int>( x => x > 1 ), unless the place it goes to says that it isn't a Func

        if ( node != _typedLambda && !HasOwnType( node ) )
        {
            _typedLambda = node;

            writer.Write( "new " );
            writer.WriteType( node.Type );
            writer.Write( "(" );
            writer.WriteExpression( node );
            writer.Write( ")" );
            return node;
        }

        writer.Write( "(" );
        var count = node.Parameters.Count;

        // The type of an anonymous object has no name, so what takes the lambda has to say it: x => x.Id

        var hasTypes = !node.Parameters.Any( parameter => AnonymousTypes.HasNoName( parameter.Type ) );

        for ( var i = 0; i < count; i++ )
        {
            var parameter = node.Parameters[i];

            if ( hasTypes )
            {
                if ( parameter.IsByRef )
                    writer.Write( $"{XsParser.ModifierOf( parameter ) ?? "ref"} " );

                writer.WriteDeclaredType( parameter );
                writer.Write( " " );
            }

            writer.Write( writer.GetParameterName( parameter ) );
            if ( i < count - 1 )
            {
                writer.Write( ", " );
            }
        }

        writer.Write( ") => " );

        // ( ref int x ) => x++ gives the value, and no type says that it doesn't

        if ( node.ReturnType == typeof( void ) && AnonymousTypes.IsFunction( node.Type ) && XsWriter.GivesValue( node.Body ) )
            writer.WriteBody( node.Body, hasValue: false );
        else
            writer.WriteExpression( node.Body, isUsed: false );

        return node;
    }

    protected override Expression VisitListInit( ListInitExpression node )
    {
        using var writer = context.GetWriter();

        // [new { Id = 1 }]

        if ( AnonymousTypes.HasNoName( node.Type ) && node.Type.GetGenericTypeDefinition() == typeof( List<> ) && node.Initializers.All( item => item.Arguments.Count == 1 ) )
        {
            writer.Write( "[" );
            WriteItems( [.. node.Initializers.Select( item => item.Arguments[0] )] );
            writer.Write( "]" );
            return node;
        }

        writer.WriteExpression( node.NewExpression );

        writer.Write( "{\n", indent: true );
        writer.Indent();

        VisitInitializers( node.Initializers );

        writer.Outdent();
        writer.Write( "}\n", indent: true );
        context.SkipTerminated = true;

        return node;
    }

    protected override Expression VisitMember( MemberExpression node )
    {
        using var writer = context.GetWriter();

        if ( node.Expression != null )
            WriteOperand( TupleValue.FindPlace( node ).Tuple ?? node.Expression, XsPrecedence.Primary );
        else
            writer.WriteType( node.Member.DeclaringType );

        writer.Write( "." );

        // t.Item1 is t.id when the script calls it that

        if ( NameOf( node ) is { } name )
            writer.Write( name );
        else
            writer.WriteMemberInfo( node.Member );

        return node;
    }

    private static string NameOf( MemberExpression node )
    {
        var (tuple, place) = TupleValue.FindPlace( node );
        return tuple == null ? null : TupleNames.Of( tuple )?.Names?[place - 1] ?? $"Item{place}";
    }

    protected override Expression VisitMemberInit( MemberInitExpression node )
    {
        using var writer = context.GetWriter();

        writer.WriteExpression( node.NewExpression );
        writer.Write( " " );
        WriteBindings( node.Bindings );

        return node;

        void WriteBindings( IReadOnlyList<MemberBinding> bindings )
        {
            writer.Write( "{ " );

            for ( var i = 0; i < bindings.Count; i++ )
            {
                if ( i > 0 )
                    writer.Write( ", " );

                writer.Write( $"{bindings[i].Member.Name} = " );

                switch ( bindings[i] )
                {
                    case MemberAssignment assignment:
                        writer.WriteExpression( assignment.Expression );
                        break;

                    case MemberMemberBinding nested:
                        WriteBindings( nested.Bindings );
                        break;

                    case MemberListBinding list:
                        WriteItems( list.Initializers );
                        break;
                }
            }

            writer.Write( " }" );
        }

        // One item that is a statement would make the braces a block

        void WriteItems( IReadOnlyList<ElementInit> items )
        {
            var isStatement = items is [{ Arguments: [BlockExpression or ConditionalExpression or TryExpression or SwitchExpression or LoopExpression or { NodeType: ExpressionType.Extension }] }];

            writer.Write( isStatement ? "{ (" : "{ " );

            for ( var i = 0; i < items.Count; i++ )
            {
                if ( i > 0 )
                    writer.Write( ", " );

                VisitElementInit( items[i] );
            }

            writer.Write( isStatement ? ") }" : " }" );
        }
    }

    protected override Expression VisitMethodCall( MethodCallExpression node )
    {
        using var writer = context.GetWriter();

        // A conversion that takes its value with "in". The name alone doesn't say which one it is.

        if ( node.Object == null && node.Method.Name is "op_Explicit" or "op_Implicit" )
        {
            writer.Write( "((" );
            writer.WriteType( node.Type );
            writer.Write( ") (" );
            writer.WriteExpression( node.Arguments[0] );
            writer.Write( "))" );
            return node;
        }

        var startArgument = 0;
        if ( node.Method.IsDefined( typeof( ExtensionAttribute ), inherit: false ) && !IsHidden( node ) )
        {
            WriteOperand( node.Arguments[0], XsPrecedence.Primary );
            startArgument = 1;
        }
        else if ( node.Object != null )
        {
            WriteOperand( node.Object, XsPrecedence.Primary );
        }
        else
        {
            writer.WriteType( node.Method.DeclaringType );
        }

        writer.Write( "." );
        writer.WriteMethodInfo( node.Method, TupleNames.GetTypeArguments( node ) );

        writer.Write( "(" );

        var parameters = node.Method.GetParameters();
        var count = node.Arguments.Count;

        while ( count > startArgument && IsLeftOut( node.Arguments[count - 1], parameters[count - 1] ) )
            count--;

        for ( var i = startArgument; i < count; i++ )
        {
            var argument = node.Arguments[i];
            _typedLambda = argument.Type == parameters[i].ParameterType ? argument : null;

            WriteKeyword( parameters[i], argument );

            if ( argument is ConstantExpression constValue && constValue.Value == null )
            {
                writer.Write( "default(" );
                writer.WriteType( constValue.Type );
                writer.Write( ")" );
            }
            else
            {
                writer.WriteExpression( argument );
            }

            if ( i < count - 1 )
                writer.Write( "," );
        }

        writer.Write( ")" );

        return node;

        // The default of an object parameter is one object for every call, and "5 as object" is a new one each time

        static bool IsLeftOut( Expression argument, ParameterInfo parameter ) =>
            parameter.IsOptional && argument is ConstantExpression { Value: ValueType value } && value.GetType() != argument.Type &&
            Nullable.GetUnderlyingType( argument.Type ) == null && Equals( value, parameter.DefaultValue );

        // Enumerable.Reverse( list ), because list.Reverse() is the method of the list itself

        static bool IsHidden( MethodCallExpression call )
        {
            var count = call.Method.GetParameters().Length - 1;

            return call.Arguments[0].Type
                .GetMethods( BindingFlags.Public | BindingFlags.Instance )
                .Any( method => method.Name == call.Method.Name && method.GetParameters().Length == count );
        }
    }

    protected override Expression VisitNew( NewExpression node )
    {
        using var writer = context.GetWriter();

        // ( 1, "a" ), unless a value is written without the type it has here

        if ( TupleValue.ValuesOf( node ) is { } values && !values.Any( value => value is LambdaExpression or ConstantExpression { Value: null } ) )
        {
            var names = TupleNames.Of( node )?.Names;

            for ( var i = 0; i < values.Count; i++ )
            {
                writer.Write( i == 0 ? "( " : ", " );

                // ( total, order.Id ) has these names already

                var own = values[i] switch
                {
                    ParameterExpression variable => writer.GetParameterName( variable ),
                    MemberExpression { Expression: ParameterExpression } member => NameOf( member ) ?? member.Member.Name,
                    _ => null
                };

                if ( names?[i] is { } name && name != own )
                    writer.Write( $"{name}: " );

                writer.WriteExpression( values[i] );
            }

            writer.Write( " )" );
            return node;
        }

        if ( AnonymousTypes.NamesOf( node.Type ) is { } anonymous )
        {
            writer.Write( "new { " );
            WriteItems( node.Arguments, anonymous );
            writer.Write( " }" );
            return node;
        }

        // new List<...>() of something without a name

        if ( AnonymousTypes.HasNoName( node.Type ) && node.Arguments.Count == 0 && writer.GetEmptyList( node.Type, TupleNames.Of( node ) ) is { } empty )
        {
            writer.Write( empty );
            return node;
        }

        writer.Write( "new " );

        // A struct need not have a constructor.
        writer.WriteTypeOf( node );

        writer.Write( "(" );

        var count = node.Arguments.Count;

        for ( var i = 0; i < count; i++ )
        {
            var argument = node.Arguments[i];
            _typedLambda = argument.Type == node.Constructor!.GetParameters()[i].ParameterType ? argument : null;

            WriteKeyword( node.Constructor!.GetParameters()[i], argument );
            writer.WriteExpression( argument );
            if ( i < count - 1 )
                writer.Write( "," );
        }

        writer.Write( ")" );

        return node;
    }

    // out x, ref x
    private void WriteKeyword( ParameterInfo parameter, Expression argument )
    {
        if ( !parameter.ParameterType.IsByRef || parameter.IsIn )
            return;

        var writer = context.GetWriter();
        writer.Write( parameter.IsOut ? "out " : "ref " );

        // out int x, because the type can choose between methods

        if ( parameter.IsOut && argument is ParameterExpression variable && !context.Parameters.ContainsKey( variable ) && !AnonymousTypes.HasNoName( variable.Type ) )
        {
            writer.WriteDeclaredType( variable );
            writer.Write( " " );
            writer.GetParameterName( variable ); // known from here, so the caller writes only its name
        }
    }

    protected override Expression VisitNewArray( NewArrayExpression node )
    {
        using var writer = context.GetWriter();

        if ( AnonymousTypes.HasNoName( node.Type ) && node.NodeType == ExpressionType.NewArrayInit && node.Expressions.Count == 0 &&
             writer.GetEmptyList( typeof( List<> ).MakeGenericType( node.Type.GetElementType()! ), TupleNames.Of( node ) ) is { } empty )
        {
            writer.Write( $"{empty}.ToArray()" );
            return node;
        }

        writer.Write( "new " );

        // new[] { new { Id = 1 } }

        if ( AnonymousTypes.HasNoName( node.Type ) && node.NodeType == ExpressionType.NewArrayInit && node.Expressions.Count > 0 )
        {
            writer.Write( "[] { " );
            WriteItems( node.Expressions );
            writer.Write( " }" );
            return node;
        }

        // The size of the outermost array comes first: new int[2][]

        var elementType = node.Type.GetElementType()!;
        var innerType = elementType;

        var shape = TupleNames.Of( node )?.Parts[0];

        while ( innerType.IsArray )
        {
            innerType = innerType.GetElementType()!;
            shape = shape?.Parts[0];
        }

        var ranks = writer.GetTypeString( elementType )[writer.GetTypeString( innerType ).Length..];

        writer.Write( writer.GetTypeString( innerType, shape ) );

        if ( node.NodeType == ExpressionType.NewArrayBounds )
        {
            writer.Write( "[" );

            for ( var i = 0; i < node.Expressions.Count; i++ )
            {
                if ( i > 0 )
                    writer.Write( ", " );

                writer.WriteExpression( node.Expressions[i] );
            }

            writer.Write( $"]{ranks}" );
            return node;
        }

        writer.Write( $"[]{ranks} {{\n", indent: true );
        writer.Indent();

        var count = node.Expressions.Count;
        for ( var i = 0; i < count; i++ )
        {
            writer.WriteExpression( node.Expressions[i] );

            if ( i < count - 1 )
                writer.Write( ", " );
        }

        writer.Outdent();
        writer.Write( "}\n", indent: true );
        context.SkipTerminated = true;

        return node;
    }

    private void WriteItems( IReadOnlyList<Expression> items, string[] names = null )
    {
        using var writer = context.GetWriter();

        for ( var i = 0; i < items.Count; i++ )
        {
            if ( i > 0 )
                writer.Write( ", " );

            if ( names != null )
                writer.Write( $"{names[i]} = " );

            if ( items[i] is ConstantExpression { Value: null } empty && names != null )
                writer.Write( $"null as {writer.GetTypeString( empty.Type )}" );
            else
                writer.WriteExpression( items[i] );
        }
    }

    protected override Expression VisitParameter( ParameterExpression node )
    {
        var writer = context.GetWriter();
        writer.WriteParameter( node );
        return node;
    }

    protected override Expression VisitLabel( LabelExpression node )
    {
        using var writer = context.GetWriter();

        if ( node.Target.Name == XsParser.SwitchBreakName )
        {
            // the end of the switch before it
        }
        else if ( node.Target.Name != "ReturnLabel" )
            writer.Write( $"{node.Target.Name}:\n" );

        // A return label holds the final statement of its script, lambda or async block.
        else if ( node.DefaultValue is not (null or DefaultExpression) )
        {
            writer.WriteExpression( node.DefaultValue, isUsed: false );
            return node;
        }

        context.SkipTerminated = true;
        return node;
    }

    protected override LabelTarget VisitLabelTarget( LabelTarget node )
    {
        using var writer = context.GetWriter();

        writer.Write( $"{node.Name}:\n" );
        context.SkipTerminated = true;

        return node;
    }

    protected override Expression VisitLoop( LoopExpression node )
    {
        using var writer = context.GetWriter();

        // What do { ... } while ( ... ) parses to

        if ( XsParser.IsDoWhile( node, out var body, out var test ) )
        {
            writer.Write( "do\n", indent: true );
            writer.WriteBody( body );
            writer.Write( "while ( " );
            writer.WriteCondition( XsParser.VariablesOfTest( node ), test );
            writer.Write( " )" );

            return node;
        }

        writer.Write( "loop\n", indent: true );

        writer.WriteBody( node.Body );

        return node;
    }

    protected override Expression VisitSwitch( SwitchExpression node )
    {
        using var writer = context.GetWriter();

        writer.Write( "switch (" );

        writer.WriteExpression( node.SwitchValue );

        writer.Write( ") {\n" );

        if ( node.Cases.Count > 0 )
        {
            VisitSwitchCases( node.Cases );
        }

        if ( node.DefaultBody != null )
        {
            writer.Write( "default:\n" );
            writer.WriteBody( node.DefaultBody );
        }

        writer.Write( "}\n" );
        context.SkipTerminated = true;

        return node;
    }

    protected override SwitchCase VisitSwitchCase( SwitchCase node )
    {
        using var writer = context.GetWriter();

        foreach ( var value in node.TestValues )
        {
            writer.Write( "case " );
            writer.WriteExpression( value );
            writer.Write( ":\n" );
        }

        writer.WriteBody( node.Body );

        return node;
    }

    protected override Expression VisitTry( TryExpression node )
    {
        using var writer = context.GetWriter();

        writer.Write( "try\n", indent: true );

        writer.WriteBody( node.Body );

        VisitCatchBlocks( node.Handlers );

        if ( node.Finally != null )
        {
            writer.Write( "finally\n", indent: true );
            writer.WriteBody( node.Finally );
        }

        return node;
    }

    protected override Expression VisitTypeBinary( TypeBinaryExpression node )
    {
        using var writer = context.GetWriter();
        WriteOperand( node.Expression, XsPrecedence.Relational + 1 );
        writer.Write( " is " );
        writer.Write( node.TypeOperand == typeof( void ) ? "void" : writer.GetTypeString( node.TypeOperand ) );
        return node;
    }
    protected override CatchBlock VisitCatchBlock( CatchBlock node )
    {
        using var writer = context.GetWriter();

        writer.Write( "catch", indent: true );

        var (exception, body, filter) = CapturedExceptions.Read( node );

        // "catch" alone takes every exception

        if ( exception != null || node.Test != typeof( Exception ) )
        {
            writer.Write( " (" );
            writer.WriteType( node.Test );

            if ( exception != null )
                writer.Write( $" {writer.GetParameterName( exception )}" );

            writer.Write( ")" );
        }

        if ( filter != null )
        {
            writer.Write( " when (" );
            writer.WriteExpression( filter );
            writer.Write( ")" );
        }

        writer.Write( "\n" );

        writer.WriteBody( body );

        return node;
    }

    protected override Expression VisitUnary( UnaryExpression node )
    {
        if ( WriteChecked( node ) )
            return node;

        using var writer = context.GetWriter();

        switch ( node.NodeType )
        {
            // XS has "++" only for a variable: { var x = value; ++x; x; }

            case ExpressionType.Increment or ExpressionType.Decrement:
                var held = Expression.Variable( node.Type );

                writer.WriteExpression( Expression.Block( [held],
                    Expression.Assign( held, node.Operand ),
                    node.NodeType == ExpressionType.Increment ? Expression.PreIncrementAssign( held, node.Method ) : Expression.PreDecrementAssign( held, node.Method ),
                    held ) );
                break;

            case ExpressionType.PreIncrementAssign:
                writer.Write( "++" );
                writer.WriteExpression( node.Operand );
                break;

            case ExpressionType.PreDecrementAssign:
                writer.Write( "--" );
                writer.WriteExpression( node.Operand );
                break;

            case ExpressionType.PostIncrementAssign:
                writer.WriteExpression( node.Operand );
                writer.Write( "++" );
                break;

            case ExpressionType.PostDecrementAssign:
                writer.WriteExpression( node.Operand );
                writer.Write( "--" );
                break;

            case ExpressionType.Not:
                // On a number, Not flips the bits
                writer.Write( node.Method == null && (Nullable.GetUnderlyingType( node.Type ) ?? node.Type) != typeof( bool ) ? "~" : "!" );
                WriteOperand( node.Operand, XsPrecedence.Cast );
                break;

            case ExpressionType.Negate:
            case ExpressionType.NegateChecked:
                writer.Write( "-" );
                WriteOperand( node.Operand, XsPrecedence.Cast );
                break;

            case ExpressionType.UnaryPlus:
                writer.Write( "+" );
                WriteOperand( node.Operand, XsPrecedence.Cast );
                break;

            case ExpressionType.OnesComplement:
                writer.Write( "~" );
                WriteOperand( node.Operand, XsPrecedence.Cast );
                break;

            case ExpressionType.IsFalse:
                writer.Write( "!?" );
                WriteOperand( node.Operand, XsPrecedence.Cast );
                break;

            case ExpressionType.IsTrue:
                writer.Write( "?" );
                WriteOperand( node.Operand, XsPrecedence.Cast );
                break;

            case ExpressionType.ArrayLength:
                WriteOperand( node.Operand, XsPrecedence.Primary );
                writer.Write( ".Length" );
                break;

            // The type says that the lambda is read and not run

            case ExpressionType.Quote:
                if ( !AnonymousTypes.HasNoName( node.Type ) )
                {
                    writer.Write( "(" );
                    writer.WriteType( node.Type );
                    writer.Write( ") " );
                }

                WriteOperand( node.Operand, XsPrecedence.Cast );
                break;

            case ExpressionType.Convert:
            case ExpressionType.ConvertChecked:
                // "as" takes no type in parentheses
                if ( TupleNames.Of( node ) is { } shape && TupleValue.IsTuple( Nullable.GetUnderlyingType( node.Type ) ?? node.Type ) )
                {
                    writer.Write( $"({writer.GetTypeString( node.Type, shape )}) (" );
                    writer.WriteExpression( node.Operand );
                    writer.Write( ")" );
                    break;
                }

                WriteOperand( node.Operand, XsPrecedence.Cast );
                writer.Write( " as " );
                writer.WriteTypeOf( node );
                break;

            case ExpressionType.TypeAs:
                WriteOperand( node.Operand, XsPrecedence.Cast );
                writer.Write( " as? " );
                writer.Write( Nullable.GetUnderlyingType( node.Type ) is { } valueType
                    ? writer.GetTypeString( valueType, TupleNames.Of( node )?.Parts[0] )
                    : writer.GetTypeString( node.Type, TupleNames.Of( node ) ) );
                break;

            case ExpressionType.Throw:
                writer.Write( "throw", indent: true );

                if ( node.Operand != null )
                {
                    writer.Write( " " );
                    writer.WriteExpression( node.Operand );
                }

                break;
        }

        return node;
    }

    private void VisitInitializers( ReadOnlyCollection<ElementInit> initializers )
    {
        var writer = context.GetWriter();
        writer.Indent();

        var count = initializers.Count;

        for ( var i = 0; i < count; i++ )
        {
            VisitElementInit( initializers[i] );
            if ( i < count - 1 )
            {
                writer.Write( ", " );
            }
        }

        writer.Outdent();
    }

    private void VisitSwitchCases( ReadOnlyCollection<SwitchCase> cases )
    {
        if ( cases.Count <= 0 )
        {
            return;
        }

        var writer = context.GetWriter();
        writer.Indent();

        var count = cases.Count;

        for ( var i = 0; i < count; i++ )
        {
            VisitSwitchCase( cases[i] );
        }

        writer.Outdent();
    }

    private void VisitCatchBlocks( ReadOnlyCollection<CatchBlock> handlers )
    {
        if ( handlers == null || handlers.Count <= 0 )
        {
            return;
        }

        var writer = context.GetWriter();
        writer.Indent();

        var count = handlers.Count;

        for ( var i = 0; i < count; i++ )
        {
            VisitCatchBlock( handlers[i] );
        }

        writer.Outdent();
    }

}
