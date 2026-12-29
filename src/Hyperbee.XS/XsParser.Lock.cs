using System.Linq.Expressions;
using System.Reflection;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.Parsers.XsParsers;
using static Parlot.Fluent.Parsers;

namespace Hyperbee.XS;

// lock ( gate ) { ... }

public partial class XsParser
{
    private static readonly MethodInfo EnterMonitor = typeof( Monitor ).GetMethod( nameof( Monitor.Enter ), [typeof( object ), typeof( bool ).MakeByRefType()] )!;
    private static readonly MethodInfo ExitMonitor = typeof( Monitor ).GetMethod( nameof( Monitor.Exit ), [typeof( object )] )!;

    private static KeywordParserPair<Expression> LockParser( Parser<Expression> expression, Parser<Expression> statement )
    {
        var body = Bounded(
            static ctx =>
            {
                ctx.EnterScope( FrameType.Block );
                ctx.Scope().Frame.IsLock = true;
                ctx.Scope().Frame.EnterRegion( JumpRegionKind.Try );
            },
            statement.ElseInvalidStatement(),
            static ctx =>
            {
                ctx.Scope().Frame.LeaveRegion();
                ctx.ExitScope();
            }
        );

        return new( "lock",
            Between( Terms.Char( '(' ), Located( expression ), Terms.Char( ')' ).ElseError( "Expected ')' after the object to lock." ) )
                .Then( static ( ctx, gate ) => gate.Value.Type.IsValueType
                    ? throw new SyntaxException( $"'lock' needs an object, but found a '{RequireValue( ctx, gate.Value, gate.Offset ).Type}'.", ctx.Scanner.Cursor, gate.Offset )
                    : RequireType( gate.Value ) )
                .And( body )
                .Then( static ( ctx, parts ) => ctx.WithEndOf( TupleNames.Set( Lock( parts.Item1, parts.Item2 ), TupleNames.Of( parts.Item2 ) ), parts.Item2 ) )
                .Named( "lock" )
        );
    }

    private static Expression Lock( Expression gate, Expression body )
    {
        var held = Variable( gate.Type, "gate" );

        // A System.Threading.Lock, which .NET has since version 9, is not for Monitor

        if ( gate.Type.FullName == "System.Threading.Lock" )
            return Block( [held], Assign( held, gate ), Call( held, "Enter", null ), TryFinally( body, Call( held, "Exit", null ) ) );

        var isTaken = Variable( typeof( bool ), "isTaken" );

        return Block( [held, isTaken],
            Assign( held, gate ),
            Assign( isTaken, Constant( false ) ),
            TryFinally(
                Block( Call( EnterMonitor, held, isTaken ), body ),
                IfThen( isTaken, Call( ExitMonitor, held ) ) ) );
    }
}
