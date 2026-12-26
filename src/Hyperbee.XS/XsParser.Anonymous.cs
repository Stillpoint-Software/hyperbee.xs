using System.Linq.Expressions;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

public partial class XsParser
{
    // new { Id = 1, order.Name, total }

    private sealed class AnonymousObjectParser( Parser<Expression> expression ) : Parser<Expression>
    {
        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            if ( !TryReadChar( context, '{' ) )
            {
                cursor.ResetPosition( start );
                context.ExitParser( this );
                return false;
            }

            var names = new List<string>();
            var values = new List<Expression>();

            while ( !TryReadChar( context, '}' ) )
            {
                context.SkipWhiteSpace();

                var place = cursor.Offset;
                var name = ReadName( cursor );

                context.SkipWhiteSpace();

                var offset = cursor.Offset;
                var parsed = new ParseResult<Expression>();

                if ( !expression.Parse( context, ref parsed ) )
                    throw context.FindMistake( InvalidExpressionMessage );

                var value = XsParsers.RequireValue( context, parsed.Value, offset );

                name ??= InferName( value, cursor.Buffer.AsSpan( offset, cursor.Offset - offset ) ) ??
                    throw new SyntaxException( "This value of an anonymous object needs a name, as in 'Name = value'.", cursor, place );

                if ( names.Contains( name ) )
                    throw new SyntaxException( $"An anonymous object can't have two values with the name '{name}'.", cursor, place );

                names.Add( name );
                values.Add( GetValue( context, value, name, offset ) );

                if ( TryReadChar( context, ',' ) )
                    continue;

                if ( TryReadChar( context, '}' ) )
                    break;

                throw context.FindMistake( "Invalid syntax: expected ',' or '}' in an anonymous object." );
            }

            result.Set( start.Offset, cursor.Offset, Make( context, [.. names], values ) );
            context.ExitParser( this );
            return true;
        }

        private static Expression Make( ParseContext context, string[] names, List<Expression> values )
        {
            var types = values.Select( value => value.Type ).ToArray();
            var type = AnonymousTypes.MakeType( (context as XsContext)?.AssemblyName, names, types );
            var constructor = type.GetConstructors()[0];

            if ( names.Length == 0 )
                return New( constructor );

            var shapes = values.Select( TupleNames.Of ).ToArray();
            var created = New( constructor, values, names.Select( name => type.GetProperty( name )! ) );

            return Array.Exists( shapes, shape => shape != null ) ? TupleNames.Set( created, TupleShape.Create( null, shapes ) ) : created;
        }

        // A value takes its own type, as it does in "var x = value;"

        private static Expression GetValue( ParseContext context, Expression value, string name, int offset )
        {
            if ( value is TargetTypedExpression target )
                throw ScriptError.At( context, offset, target.NoTarget() );

            if ( value is ConstantExpression { Value: null } && value.Type == typeof( object ) )
                throw new SyntaxException( $"Nothing says which type '{name}' has. Cast the null, as in 'null as string'.", context.Scanner.Cursor, offset );

            return value.Type.IsByRefLike
                ? throw new SyntaxException( $"An anonymous object can't hold a '{value.Type}'.", context.Scanner.Cursor, offset )
                : value;
        }

        // Name =, and not a comparison

        private static string ReadName( Cursor cursor )
        {
            var text = cursor.Span;
            var end = 0;

            if ( !SourceText.SkipIdentifier( text, ref end ) )
                return null;

            var at = end;
            SourceText.SkipSpace( text, ref at );

            if ( at >= text.Length || text[at] != '=' || text[at..].StartsWith( "==" ) || text[at..].StartsWith( "=>" ) )
                return null;

            var name = text[..end].ToString();

            while ( cursor.Span.Length > text.Length - at - 1 )
                cursor.Advance();

            return name;
        }
    }
}
