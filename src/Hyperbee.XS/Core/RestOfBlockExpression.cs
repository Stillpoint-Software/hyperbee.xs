using System.Linq.Expressions;
using Parlot.Fluent;

namespace Hyperbee.XS.Core;

/// <summary>
/// A statement that takes in the ones after it, up to the end of its block, as "using var" does.
/// </summary>
public abstract class RestOfBlockExpression : Expression
{
    public override ExpressionType NodeType => ExpressionType.Extension;
    public override Type Type => typeof( void );
    public override bool CanReduce => true;

    // Outside a block nothing comes after it
    public override Expression Reduce() => Enclose( Empty() );

    protected override Expression VisitChildren( ExpressionVisitor visitor ) => this;

    /// <summary>
    /// The variables that <see cref="Enclose"/> declares, which nothing before the statement has.
    /// </summary>
    public virtual IReadOnlyCollection<ParameterExpression> Variables => [];

    /// <summary>
    /// Runs something before the statement.
    /// </summary>
    internal RestOfBlockExpression After( Expression first ) => new Sequel( first, this );

    /// <summary>
    /// Puts the rest of the block inside this statement.
    /// </summary>
    public abstract Expression Enclose( Expression rest );

    /// <summary>
    /// Encloses the statements that come after each such statement.
    /// </summary>
    public static IReadOnlyList<Expression> Compose( IReadOnlyList<Expression> statements ) => ComposeCore( null, statements );

    internal static IReadOnlyList<Expression> ComposeCore( ParseContext context, IReadOnlyList<Expression> statements )
    {
        for ( var i = 0; i < statements.Count; i++ )
        {
            if ( statements[i] is not RestOfBlockExpression statement )
                continue;

            var rest = ComposeCore( context, [.. statements.Skip( i + 1 )] );
            var enclosed = statement.Enclose( rest.Count switch { 0 => Empty(), 1 => rest[0], _ => Block( rest ) } );

            if ( rest.Count > 0 )
                enclosed.WithTupleNames( rest[^1] );

            if ( rest.Count > 0 && context?.AlwaysLeaves( rest[^1] ) == true )
                context.WithExit( enclosed );

            return [.. statements.Take( i ), enclosed];
        }

        return statements;
    }

    /// <summary>
    /// Does the same for the statements of a block that was just read, and gives warnings about them.
    /// </summary>
    /// <param name="context">The context of the parser that read them.</param>
    /// <param name="statements">All the statements of the block.</param>
    /// <param name="hasResult">Whether the last statement is the result of the block.</param>
    public static IReadOnlyList<Expression> Compose( ParseContext context, IReadOnlyList<Expression> statements, bool hasResult = true )
    {
        statements = FunctionDeclaration.TakeFrom( statements, out var functions );
        XsParser.WarnAboutStatements( context, statements, skipped: 0, hasResult );
        return ComposeCore( context, FunctionDeclaration.Place( statements, functions ) );
    }

    private sealed class Sequel( Expression first, RestOfBlockExpression statement ) : RestOfBlockExpression
    {
        public override IReadOnlyCollection<ParameterExpression> Variables => statement.Variables;
        public override Expression Enclose( Expression rest ) => Block( first, statement.Enclose( rest ) );
    }
}
