using System.Linq.Expressions;
using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

internal class TypeConstantParser : Parser<Expression>, ISeekable
{
    // Parse does nothing but run TypeRuntime, so it starts where that does.
    public bool CanSeek => true;
    public char[] ExpectedChars => SeekHints.Of( _type ).ExpectedChars;
    public bool SkipWhitespace => true;

    private readonly Parser<NamedType> _type;

    public TypeConstantParser( bool backtrack, TypeSuffix suffix )
    {
        _type = XsParsers.NamedType( suffix, backtrack );
        Name = "TypeConstant";
    }

    public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
    {
        context.EnterParser( this );

        var typeResult = new ParseResult<NamedType>();

        if ( _type.Parse( context, ref typeResult ) )
        {
            var (resolvedType, shape) = typeResult.Value;
            result.Set( typeResult.Start, typeResult.End, TupleNames.Set( Expression.Constant( resolvedType ), shape ) );
            context.ExitParser( this );
            return true;
        }

        context.ExitParser( this );
        return false;
    }
}

public static partial class XsParsers
{
    public static Parser<Expression> TypeConstant( bool backtrack = true )
    {
        return new TypeConstantParser( backtrack, TypeSuffix.Operand );
    }

    internal static Parser<Expression> TupleTypeConstant()
    {
        return Parlot.Fluent.Parsers.If( static ctx => ctx.StartsWith( "(" ), TypeConstant( backtrack: false ) );
    }

    // x ? 7 as decimal: 5, and "case 7 as decimal:". Elsewhere a name before a ":" is a label.

    internal static Parser<Expression> TypeConstantBeforeColon()
    {
        return new TypeConstantParser( backtrack: false, TypeSuffix.Pattern ).AndSkip( new BeforeColonParser() );
    }

    private sealed class BeforeColonParser : Parser<char>
    {
        public override bool Parse( ParseContext context, ref ParseResult<char> result )
        {
            var cursor = context.Scanner.Cursor;

            if ( cursor.Current != ':' || cursor.PeekNext() == ':' )
                return false;

            result.Set( cursor.Offset, cursor.Offset, ':' );
            return true;
        }
    }

    internal static Parser<Expression> DeclaredTypeConstant()
    {
        return new TypeConstantParser( backtrack: false, TypeSuffix.Declared );
    }
}
