using System.Collections;
using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.Xs.Extensions.Internal;
using Hyperbee.XS;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Hyperbee.XS.Core.Writer;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.Xs.Extensions;

public class ForEachParseExtension : IParseExtension, IExpressionWriter, IXsWriter
{
    public ExtensionType Type => ExtensionType.Expression;
    public string Key => "foreach";

    public Parser<Expression> CreateParser( ExtensionBinder binder )
    {
        var (expression, statement) = binder;

        return
            XsParsers.Bounded(
                static ctx =>
                {
                    ctx.EnterScope( FrameType.Block );
                    ctx.Scope().Frame.EnterRegion( JumpRegionKind.Try );
                },
                Between(
                    Terms.Char( '(' ),
                        OneOf(
                                XsParsers.DeclaredVariable( "in" ).Then( static variable => (Declared: variable, variable.Name, Parts: (TupleParts) null) ),
                                XsParsers.TupleParts().Then( static parts => (Declared: (ParameterExpression) null, Name: (string) null, Parts: parts) ),
                                Terms.Text( "var" ).SkipAnd( Terms.Identifier() ).Then( static name => (Declared: (ParameterExpression) null, Name: name.ToString(), Parts: (TupleParts) null) )
                            )
                            .AndSkip( Terms.Text( "in" ) )
                            .And( XsParsers.Value( expression ) ),
                    Terms.Char( ')' )
                ).Then( static ( ctx, parts ) =>
                {
                    var ((declared, elementName, tuple), collection) = parts;

                    XsParsers.RequireType( collection );

                    var elementVariable = declared ?? Variable( GetItemType( collection.Type ), elementName ).WithTupleNames( collection );

                    // foreach ( var ( a, b ) in items ) takes each item apart, before the body

                    if ( tuple != null )
                    {
                        var takeApart = tuple.TakeApart( elementVariable, out var variables );
                        return (elementVariable, collection, takeApart, variables);
                    }

                    ctx.Scope().Variables
                        .Add( elementName, elementVariable );

                    // foreach ( long x in ints ) converts each item

                    var itemType = GetItemType( collection.Type );

                    if ( elementVariable.Type != itemType && itemType.IsValueType )
                    {
                        var item = Variable( itemType, "item" );
                        return (item, collection, Assign( elementVariable, XsParsers.Cast( item, elementVariable.Type ) ), [elementVariable]);
                    }

                    return (elementVariable, collection, takeApart: (Expression) null, variables: (IReadOnlyList<ParameterExpression>) null);
                } )
                .And( LoopFrame.Body( statement ) )
                .Then<Expression>( static parts =>
                {
                    var ((element, collection, takeApart, variables), (body, breakLabel, continueLabel)) = parts;

                    if ( takeApart != null )
                        body = Block( typeof( void ), variables, takeApart, body );

                    return ExpressionExtensions.ForEach( collection, element, body, breakLabel, continueLabel );
                } ),
                static ctx =>
                {
                    ctx.ExitScope();
                }
            ).Named( "foreach" );
    }

    // The type of the loop variable. ForEachExpression reads any IEnumerable and converts
    // each item to this type.
    private static Type GetItemType( Type collectionType )
    {
        if ( collectionType.IsArray )
            return collectionType.GetElementType();

        if ( !typeof( IEnumerable ).IsAssignableFrom( collectionType ) )
            throw new InvalidOperationException( $"Invalid use of 'foreach': {collectionType} is not a collection." );

        var itemTypes = collectionType.GetInterfaces()
            .Append( collectionType ) // GetInterfaces leaves out the type itself
            .Where( type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof( IEnumerable<> ) )
            .Select( type => type.GetGenericArguments()[0] )
            .ToArray();

        // Without one clear answer, the items are objects.
        return itemTypes.Length == 1 ? itemTypes[0] : typeof( object );
    }

    public bool CanWrite( Expression node )
    {
        return node is ForEachExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( node is not ForEachExpression forEachExpression )
            return;

        using var writer = context.EnterExpression( "Hyperbee.Expressions.ExpressionExtensions.ForEach", true, false );

        writer.WriteExpression( forEachExpression.Collection );
        writer.Write( ",\n" );
        writer.WriteExpression( forEachExpression.Element );
        writer.Write( ",\n" );
        writer.WriteExpression( forEachExpression.Body );
        writer.WriteLoopLabels( forEachExpression.BreakLabel, forEachExpression.ContinueLabel );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( node is not ForEachExpression forEachExpression )
            return;

        using var writer = context.GetWriter();

        writer.Write( "foreach( ", indent: true );

        // "var" would give the element the type and the names of an item

        var (element, collection) = (forEachExpression.Element, forEachExpression.Collection);

        if ( element.Type != GetItemType( collection.Type ) || !element.HasTupleNamesOf( collection ) )
        {
            writer.WriteTypeOf( element );
            writer.Write( $" {writer.GetParameterName( element )}" );
        }
        else
        {
            writer.WriteExpression( element );
        }

        writer.Write( " in " );
        writer.WriteExpression( forEachExpression.Collection );
        writer.Write( " )\n" );
        writer.WriteBody( forEachExpression.Body );
    }
}
