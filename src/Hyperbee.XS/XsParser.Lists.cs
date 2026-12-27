using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

// Lists: [1, 2, .. more], and patterns for their items, as in x is [1, .., var last].

public partial class XsParser
{
    private sealed class ListParser( Parser<Expression> expression ) : Parser<Expression>, ISeekable
    {
        public bool CanSeek => true;
        public char[] ExpectedChars { get; } = ['['];
        public bool SkipWhitespace => true;

        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;
            var isList = TryReadChar( context, '[' );

            if ( isList )
                result.Set( start.Offset, cursor.Offset, ListValue.Literal( ReadItems( context ) ) );

            context.ExitParser( this );
            return isList;
        }

        private List<ListItem> ReadItems( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var items = new List<ListItem>();

            while ( !TryReadChar( context, ']' ) )
            {
                var isSpread = TryReadDots( context );
                context.SkipWhiteSpace();

                var offset = cursor.Offset;
                var value = new ParseResult<Expression>();

                if ( !expression.Parse( context, ref value ) )
                    throw context.FindMistake( InvalidExpressionMessage );

                var item = XsParsers.RequireValue( context, value.Value, offset );

                if ( isSpread && item is not TargetTypedExpression && ListValue.ItemTypeOf( item.Type ) == null )
                    throw new SyntaxException( $"'..' takes the items of a collection, but this is a '{item.Type}'.", cursor, offset );

                items.Add( new( item, isSpread ) );

                if ( TryReadChar( context, ',' ) )
                    continue;

                if ( TryReadChar( context, ']' ) )
                    break;

                throw context.FindMistake( "Invalid syntax: expected ',' or ']' in a list." );
            }

            return items;
        }
    }

    private static bool TryReadDots( ParseContext context )
    {
        context.SkipWhiteSpace();
        return context.Scanner.ReadText( ".." );
    }

    // [1, .., var last]. The items after the ".." count from the end.

    private sealed record ListPattern( IReadOnlyList<Pattern> First, IReadOnlyList<Pattern> Last, string Name, int Offset ) : Pattern
    {
        public int Count => First.Count + (Last?.Count ?? 0);
        public bool TakesAnyLength => Last != null && Count == 0;

        /// <summary>
        /// The type of the items, and the name of the length, once the pattern is built.
        /// </summary>
        public Type ItemType { get; private set; }
        public string LengthName { get; private set; }

        public override bool Declares => Name is not (null or "_") || First.Concat( Last ?? [] ).Any( item => item.Declares );

        protected override Match Create( ParseContext context, Expression input )
        {
            var isNullable = IsNullable( input.Type );
            var value = isNullable ? TupleNames.Named( Property( input, "Value" ), null ) : input;

            var test = isNullable || !input.Type.IsValueType ? IsNotNull( input ) : True;

            test = Both( test, Hold( value, held => BuildItems( context, held ) ) );

            if ( Name is not (null or "_") )
                test = Both( test, Declare( context, Name, value ) );

            return new( test, value );
        }

        private Expression BuildItems( ParseContext context, Expression list )
        {
            var length = FindLength( context, list );

            if ( length == null || GetItem( Constant( 0 ) ) is not { } first )
                throw new SyntaxException( $"A list pattern needs a value with a 'Length' or a 'Count' and items by number, but this is a '{list.Type}'.", context.Scanner.Cursor, Offset );

            ItemType = first.Type;

            if ( TakesAnyLength )
                return True;

            return Hold( length, held =>
            {
                var test = Last == null ? Equal( held, Constant( Count ) ) : (Expression) GreaterThanOrEqual( held, Constant( Count ) );

                for ( var i = 0; i < First.Count; i++ )
                    test = Both( test, BuildItem( First[i], Constant( i ) ) );

                for ( var i = 0; i < Last?.Count; i++ )
                    test = Both( test, BuildItem( Last[i], Subtract( held, Constant( Last.Count - i ) ) ) );

                return test;
            } );

            Expression BuildItem( Pattern pattern, Expression index ) =>
                Hold( GetItem( index ), held => pattern.Build( context, held ).Test );

            Expression GetItem( Expression index )
            {
                var (_, resolver) = context;

                try
                {
                    return resolver.RewriteIndexerExpression( list, [index] );
                }
                catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
                {
                    return null;
                }
            }
        }

        private Expression FindLength( ParseContext context, Expression list )
        {
            var (_, resolver) = context;

            foreach ( var name in new[] { "Length", "Count" } )
            {
                try
                {
                    if ( resolver.RewriteMemberExpression( list, name, null, null ) is { } length && length.Type == typeof( int ) )
                    {
                        LengthName = name;
                        return length;
                    }
                }
                catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
                {
                    // It has the other one, or none
                }
            }

            return null;
        }
    }
}
