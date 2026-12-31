using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions;

public class UsingParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "using";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (expression, statement) = binder;

        var resource =
            OneOf(
                Terms.Text( "var" ).SkipAnd( Terms.Identifier() ).Then( static name => (Declared: (ParameterExpression) null, Name: name.ToString()) ),
                XsParsers.DeclaredVariable( "=" ).Then( static variable => (Declared: variable, variable.Name) )
            )
            .Then( static ( ctx, named ) =>
            {
                ctx.ThrowIfDeclared( named.Name );
                return (Named: named, End: ctx.Scanner.Cursor.Offset);
            } )
            .AndSkip( Terms.Text( "=" ) )
            .And( XsParsers.Located( expression ) )
            .Then( static ( ctx, parts ) =>
            {
                var (((declared, variableName), end), (disposable, offset)) = parts;

                XsParsers.RequireType( disposable );

                var variable = declared ?? Variable( disposable.Type, variableName ).WithTupleNames( disposable );

                if ( disposable is ConstantExpression { Value: null } )
                    disposable = Constant( null, variable.Type );

                if ( !typeof( IDisposable ).IsAssignableFrom( disposable.Type ) )
                    throw new SyntaxException( $"'using' needs something to dispose, but a '{disposable.Type}' is not an IDisposable.", ctx.Scanner.Cursor, offset );

                // A new value would leave the first one open
                ParseScope.SetReadOnly( variable );
                ctx.Scope().AddDeclared( variableName, variable );
                ctx.AddDeclaration( variableName, variable, end );

                return (Variable: variable, Disposable: disposable);
            } );

        // using var x = ...; holds x until the block ends

        var declaration = resource
            .Then<Expression>( static ( ctx, parts ) =>
            {
                ctx.Scope().Frame.EnterRegion( JumpRegionKind.Try );
                return new UsingDeclaration( parts.Variable, parts.Disposable );
            } )
            .RequireTermination( require: true );

        var block =
            XsParsers.Bounded(
                static ctx =>
                {
                    ctx.EnterScope( FrameType.Block );
                    ctx.Scope().Frame.EnterRegion( JumpRegionKind.Try );
                },
                Between( Terms.Char( '(' ), resource, Terms.Char( ')' ) )
                    .And( statement )
                    .Then<Expression>( static ( ctx, parts ) =>
                    {
                        var ((disposeVariable, disposable), body) = parts;

                        var result = ExpressionExtensions.Using( disposeVariable, disposable, body ).WithTupleNames( body );
                        return ctx.WithEndOf( result, body );
                    } ),
                static ctx => ctx.ExitScope()
            );

        return OneOf( block, declaration ).Named( "using" );
    }

    private sealed class UsingDeclaration( ParameterExpression variable, Expression disposable ) : RestOfBlockExpression
    {
        public override IReadOnlyCollection<ParameterExpression> Variables => [variable];
        public override Expression Enclose( Expression rest ) => ExpressionExtensions.Using( variable, disposable, rest );
    }

    public bool CanWrite( Expression node )
    {
        return node is UsingExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not UsingExpression usingExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.Using", true, false );

        writer.WriteParameter( usingExpression.DisposeVariable );
        writer.Write( ",\n" );
        writer.WriteExpression( usingExpression.Disposable );
        writer.Write( ",\n" );
        writer.WriteExpression( usingExpression.Body );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not UsingExpression usingExpression )
            return;

        using var writer = context.GetWriter();

        writer.Write( "using (" );

        if ( writer.NeedsType( usingExpression.DisposeVariable, usingExpression.Disposable ) )
        {
            writer.WriteTypeOf( usingExpression.DisposeVariable );
            writer.Write( $" {writer.GetParameterName( usingExpression.DisposeVariable )}" );
        }
        else
        {
            writer.WriteParameter( usingExpression.DisposeVariable );
        }

        writer.Write( " = " );
        writer.WriteExpression( usingExpression.Disposable );
        writer.Write( ")\n" );
        writer.WriteBody( usingExpression.Body );
    }
}
