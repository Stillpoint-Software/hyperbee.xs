using System.Collections.ObjectModel;
using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.Xs.Extensions.Internal;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions;

public class ForParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "for";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (expression, statement) = binder;

        return
            XsParsers.Bounded(
                static ctx =>
                {
                    ctx.EnterScope( FrameType.Block );
                },
                Between(
                    Terms.Char( '(' ),
                    XsParsers.OneOrDefault( expression.Then( XsParsers.RequireType ) ).AndSkip( Terms.Char( ';' ) )
                            .Then( static ( ctx, start ) => (Start: start, Variables: ctx.Scope().TakeVariables()) )
                            .And( XsParsers.OneOrDefault( XsParsers.Condition( expression ) ) ).AndSkip( Terms.Char( ';' ) )
                            .And( XsParsers.OneOrDefault( Separated( Terms.Char( ',' ), expression.Then( XsParsers.RequireType ) ).Then( static steps => steps.Count == 1 ? steps[0] : Expression.Block( steps ) ) ) ),
                    Terms.Char( ')' )
                )
                .And( LoopFrame.Body( statement ) )
                .Then<Expression>( static ( ctx, parts ) =>
                {
                    var (((initialization, variables), test, iteration), (body, breakLabel, continueLabel)) = parts;

                    // All passes share the variables of the first part. Those of the others are new in each pass.

                    ParameterExpression[] ofPass = [.. ctx.Scope().TakeVariables().Except( variables )];

                    initialization ??= Expression.Empty();
                    test ??= Expression.Constant( true );

                    var loop = ofPass.Length == 0
                        ? ExpressionExtensions.For( variables, initialization, test, iteration ?? Expression.Empty(), body, breakLabel, continueLabel )
                        : ExpressionExtensions.For( variables, initialization, Expression.Constant( true ), Expression.Empty(),
                            LoopPass.Create( ofPass, test, body, breakLabel, iteration ?? Expression.Empty(), continueLabel ), breakLabel, Expression.Label( "Next" ) );

                    return ctx.WithExit( loop, test, body, breakLabel );
                } ),
                static ctx =>
                {
                    ctx.ExitScope();
                }
            ).Named( "for" );
    }

    public bool CanWrite( Expression node )
    {
        return node is ForExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not ForExpression forExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.For", true, false );

        var variables = new ReadOnlyCollection<ParameterExpression>( forExpression.Variables.ToList() );

        if ( variables.Count > 0 )
        {
            writer.WriteParamExpressions( variables, firstArgument: true );
            writer.Write( ",\n" );
        }

        writer.WriteExpression( forExpression.Initialization );
        writer.Write( ",\n" );
        writer.WriteExpression( forExpression.Test );
        writer.Write( ",\n" );
        writer.WriteExpression( forExpression.Iteration );
        writer.Write( ",\n" );
        writer.WriteExpression( forExpression.Body );
        writer.WriteLoopLabels( forExpression.BreakLabel, forExpression.ContinueLabel );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not ForExpression forExpression )
            return;

        using var writer = context.GetWriter();

        var (test, body, iteration) = (forExpression.Test, forExpression.Body, forExpression.Iteration);

        if ( LoopPass.TryRead( test, body, forExpression.BreakLabel, out var pass, out var variables ) && LoopPass.TryReadStep( pass.IfTrue, out var statement, out var step ) )
            (test, body, iteration) = (pass.Test, statement, step);
        else
            variables = [];


        // var ( i, j ) = ( 0, 10 ) is several assignments here, in a block that would keep its variables

        var isApart = forExpression.Initialization is BlockExpression initial && !IsTypedDeclaration( initial ) && forExpression.Variables.Any();

        if ( isApart )
        {
            writer.Write( "{\n", indent: true );
            writer.Indent();
            writer.WriteDeclarations( forExpression.Variables.ToArray(), [forExpression.Initialization] );
        }

        writer.Write( "for( ", indent: true );
        WriteInitialization();
        writer.Write( "; " );
        WriteTest();
        writer.Write( "; " );
        WriteIteration();
        writer.Write( ")\n" );
        writer.WriteBody( body );

        if ( isApart )
        {
            writer.Outdent();
            writer.Write( "}\n", indent: true );
            context.SkipTerminated = true;
        }

        return;

        void WriteTest()
        {
            if ( variables.Count > 0 || test is not ConstantExpression { Value: true } )
                writer.WriteCondition( variables, test, iteration );
        }

        // i++, n--

        void WriteIteration()
        {
            if ( IsEmpty( iteration ) )
                return;

            if ( iteration is not BlockExpression { Variables.Count: 0 } block )
            {
                writer.WriteExpression( iteration );
                return;
            }

            for ( var i = 0; i < block.Expressions.Count; i++ )
            {
                if ( i > 0 )
                    writer.Write( ", " );

                writer.WriteExpression( block.Expressions[i] );
            }
        }

        // int i = 0, n = 3

        void WriteInitialization()
        {
            if ( IsEmpty( forExpression.Initialization ) )
                return;

            if ( forExpression.Initialization is not BlockExpression block || !IsTypedDeclaration( block ) )
            {
                writer.WriteExpression( forExpression.Initialization );
                return;
            }

            writer.WriteType( block.Type );

            for ( var i = 0; i < block.Expressions.Count; i++ )
            {
                var assign = (BinaryExpression) block.Expressions[i];

                writer.Write( i == 0 ? " " : ", " );
                writer.Write( writer.GetParameterName( (ParameterExpression) assign.Left ) );
                writer.Write( " = " );
                writer.WriteExpression( assign.Right );
            }
        }

        static bool IsTypedDeclaration( BlockExpression block ) => block.Variables.Count == 0 &&
            block.Expressions.All( item => item is BinaryExpression { NodeType: ExpressionType.Assign, Left: ParameterExpression } && item.Type == block.Type );

        static bool IsEmpty( Expression expression ) => expression is DefaultExpression && expression.Type == typeof( void );
    }
}
