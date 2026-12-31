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
                            .Then( static ( ctx, element ) => (Element: element, End: ctx.Scanner.Cursor.Offset) )
                            .AndSkip( Terms.Text( "in" ) )
                            .And( XsParsers.Located( XsParsers.Value( expression ) ) ),
                    Terms.Char( ')' )
                ).Then( static ( ctx, parts ) =>
                {
                    var (((declared, elementName, tuple), end), (collection, offset)) = parts;

                    XsParsers.RequireType( collection );

                    Type collectionItem;

                    try
                    {
                        collectionItem = GetItemType( collection.Type );
                    }
                    catch ( InvalidOperationException exception )
                    {
                        throw new SyntaxException( exception.Message, ctx.Scanner.Cursor, offset, exception );
                    }

                    var elementVariable = declared ?? Variable( collectionItem, elementName ).WithTupleNames( collection );

                    // foreach ( var ( a, b ) in items ) takes each item apart, before the body

                    if ( tuple != null )
                    {
                        var takeApart = tuple.TakeApart( elementVariable, out var variables );
                        return (elementVariable, collection, takeApart, variables);
                    }

                    ctx.Scope().Variables
                        .Add( elementName, elementVariable );

                    ctx.AddDeclaration( elementName, elementVariable, end );

                    // foreach ( long x in ints ) converts each item

                    var itemType = GetItemType( collection.Type );

                    if ( elementVariable.Type != itemType && (itemType.IsValueType || SpanItems.TypeOf( collection.Type ) != null) )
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

                    if ( SpanItems.TypeOf( collection.Type ) != null )
                        return SpanForEachExpression.ForEach( collection, element, body, breakLabel, continueLabel );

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

        if ( SpanItems.TypeOf( collectionType ) is { } spanItem )
            return spanItem;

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
        return node is ForEachExpression or SpanForEachExpression;
    }

    public void WriteExpression( Expression node, ExpressionWriterContext context )
    {
        if ( PartsOf( node ) is not var (collection, element, body, breakLabel, continueLabel) )
            return;

        var method = node is ForEachExpression ? "Hyperbee.Expressions.ExpressionExtensions.ForEach" : "Hyperbee.Xs.Extensions.SpanForEachExpression.ForEach";

        using var writer = context.EnterExpression( method, true, false );

        writer.WriteExpression( collection );
        writer.Write( ",\n" );
        writer.WriteExpression( element );
        writer.Write( ",\n" );
        writer.WriteExpression( body );
        writer.WriteLoopLabels( breakLabel, continueLabel );
    }

    public void WriteExpression( Expression node, XsWriterContext context )
    {
        if ( PartsOf( node ) is not var (collection, element, body, _, _) )
            return;

        using var writer = context.GetWriter();

        writer.Write( "foreach( ", indent: true );

        // "var" would give the element the type and the names of an item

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
        writer.WriteExpression( collection );
        writer.Write( " )\n" );
        writer.WriteBody( body );
    }

    private static (Expression Collection, ParameterExpression Element, Expression Body, LabelTarget BreakLabel, LabelTarget ContinueLabel)? PartsOf( Expression node ) => node switch
    {
        ForEachExpression loop => (loop.Collection, loop.Element, loop.Body, loop.BreakLabel, loop.ContinueLabel),
        SpanForEachExpression loop => (loop.Span, loop.Element, loop.Body, loop.BreakLabel, loop.ContinueLabel),
        _ => null
    };
}
