using System.Linq.Expressions;
using Hyperbee.XS.Core.Parsers;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Core;

/// <summary>
/// A function of a script: a variable that holds a lambda, and can't be changed.
/// </summary>
internal sealed record LocalFunction( string Name, ParameterExpression Variable, (string Name, Type Type, TupleShape Shape, string Modifier)[] Parameters, Type ReturnType, TupleShape ReturnShape, int Offset )
{
    /// <summary>
    /// The default of each parameter, or null for one that every call has to give.
    /// </summary>
    public Expression[] Defaults { get; init; } = [];

    /// <summary>
    /// Adds the defaults of the parameters that a call leaves out. The ones that have none stay out.
    /// </summary>
    public IReadOnlyList<Expression> Complete( IReadOnlyList<Expression> args )
    {
        if ( args.Count > Defaults.Length || !Array.Exists( Defaults, value => value != null ) )
            return args;

        var all = Defaults.Select( ( value, i ) => i < args.Count && args[i] is not MissingArgumentExpression ? args[i] : value ).ToArray();
        return Array.IndexOf( all, null ) < 0 ? all : args;
    }

    /// <summary>
    /// Where the script writes the name of the function.
    /// </summary>
    public int NameOffset { get; init; }

    /// <summary>
    /// Where the script writes the name of each parameter.
    /// </summary>
    public int[] ParameterOffsets { get; init; } = [];

    /// <summary>
    /// Where the script first uses the function outside the functions of its block, or null.
    /// </summary>
    public int? FirstUse { get; set; }
}

// The declaration of a function. A block runs its declarations first, so that the statements above
// them can call the functions.

internal sealed class FunctionDeclaration( LocalFunction function, LambdaExpression lambda ) : Expression
{
    public override ExpressionType NodeType => ExpressionType.Extension;
    public override Type Type => typeof( void );
    public override bool CanReduce => true;
    public override Expression Reduce() => Block( typeof( void ), Assign( function.Variable, lambda ) );

    protected override Expression VisitChildren( ExpressionVisitor visitor ) => this;

    /// <summary>
    /// Takes the declarations out of the statements of a block.
    /// </summary>
    public static IReadOnlyList<Expression> TakeFrom( IReadOnlyList<Expression> statements, out IReadOnlyList<FunctionDeclaration> functions )
    {
        functions = statements.OfType<FunctionDeclaration>().ToArray();
        return functions.Count == 0 ? statements : [.. statements.Where( statement => statement is not FunctionDeclaration )];
    }

    /// <summary>
    /// Puts the declarations at the start, or after the last "using var" whose variable they use.
    /// Refuses a function that is used above a variable that it needs.
    /// </summary>
    public static IReadOnlyList<Expression> Place( ParseContext context, IReadOnlyList<Expression> statements, IReadOnlyList<FunctionDeclaration> functions )
    {
        if ( functions.Count == 0 )
            return statements;

        var first = statements.TakeWhile( statement => statement is DirectiveExpression ).Count();
        var uses = functions.Select( function => VariableFinder.Find( function.Value ) ).ToArray();
        var places = uses.Select( FindPlace ).ToArray();

        // A function that calls another one needs what that one uses

        for ( var isDone = false; !isDone; )
        {
            isDone = true;

            for ( var i = 0; i < places.Length; i++ )
            {
                for ( var j = 0; j < places.Length; j++ )
                {
                    if ( places[j] <= places[i] || !uses[i].Contains( functions[j].Function.Variable ) )
                        continue;

                    places[i] = places[j];
                    isDone = false;
                }
            }
        }

        for ( var i = 0; i < places.Length; i++ )
        {
            if ( statements.Take( places[i] ).Any( statement => VariableFinder.Find( statement ).Contains( functions[i].Function.Variable ) ) )
                throw UsedAbove( functions[i].Function, "a 'using' whose variable it needs" );
        }

        ThrowIfUsedEarly( context, statements, functions, uses );

        var result = new List<Expression>();

        for ( var at = 0; at <= statements.Count; at++ )
        {
            result.AddRange( functions.Where( ( _, i ) => places[i] == at ).Select( function => Assign( function.Function.Variable, WithoutLater( function.Value, at ) ) ) );

            if ( at < statements.Count )
                result.Add( statements[at] );
        }

        // A function is not the value of its block

        if ( statements.Count == 0 || places.Contains( statements.Count ) )
            result.Add( Empty() );

        return result;

        int FindPlace( HashSet<ParameterExpression> used )
        {
            for ( var i = statements.Count - 1; i >= first; i-- )
            {
                if ( statements[i] is RestOfBlockExpression statement && statement.Variables.Any( used.Contains ) )
                    return i + 1;
            }

            return first;
        }

        // The debugger shows every variable that is declared above a statement. A function does not reach
        // the ones of a "using" that comes after its place.

        Expression WithoutLater( LambdaExpression value, int at )
        {
            if ( context is not XsContext { Debugger: not null } )
                return value;

            var later = statements.Skip( at ).OfType<RestOfBlockExpression>().SelectMany( statement => statement.Variables ).ToArray();
            return later.Length == 0 ? value : new CaptureTrimmer( later ).Visit( value );
        }

        SyntaxException UsedAbove( LocalFunction function, string what )
        {
            var message = $"The function '{function.Name}' is used above {what}.";

            return function.FirstUse is { } offset
                ? new SyntaxException( message, context.Scanner.Cursor, offset )
                : new SyntaxException( message, context.Scanner.Cursor );
        }

        // var r = F(); var start = 41; int F() => start;

        void ThrowIfUsedEarly( ParseContext context, IReadOnlyList<Expression> statements, IReadOnlyList<FunctionDeclaration> functions, HashSet<ParameterExpression>[] uses )
        {
            var declared = context.Scope().GetDeclared();
            var needs = functions.Select( ( function, i ) => (function.Function.Variable, Needs: new HashSet<ParameterExpression>( uses[i] )) ).ToDictionary( item => item.Variable, item => item.Needs );

            // A function that calls another one needs what that one uses

            for ( var isDone = false; !isDone; )
            {
                isDone = true;

                foreach ( var own in needs.Values )
                {
                    var count = own.Count;

                    foreach ( var called in own.Where( needs.ContainsKey ).ToArray() )
                        own.UnionWith( needs[called] );

                    isDone &= own.Count == count;
                }
            }

            foreach ( var own in needs.Values )
                own.RemoveWhere( variable => needs.ContainsKey( variable ) || !declared.Contains( variable ) );

            var finder = new EarlyUseFinder( needs );

            foreach ( var statement in statements )
            {
                finder.Visit( statement );

                if ( finder.Function == null )
                    continue;

                var function = functions.First( item => item.Function.Variable == finder.Function ).Function;
                throw UsedAbove( function, $"the variable '{finder.Missing.Name}' that it needs" );
            }
        }
    }

    public string Name => function.Name;
    private LocalFunction Function => function;
    private LambdaExpression Value => lambda;

    // Reads code in the order in which it runs, up to the first use of a function without its variables

    private sealed class EarlyUseFinder( Dictionary<ParameterExpression, HashSet<ParameterExpression>> needs ) : CodeVisitor
    {
        private readonly HashSet<ParameterExpression> _known = [];

        public ParameterExpression Function { get; private set; }
        public ParameterExpression Missing { get; private set; }

        protected override Expression VisitParameter( ParameterExpression node )
        {
            if ( Function != null )
                return node;

            if ( !needs.TryGetValue( node, out var variables ) )
                _known.Add( node );
            else if ( variables.FirstOrDefault( variable => !_known.Contains( variable ) ) is { } missing )
                (Function, Missing) = (node, missing);

            return node;
        }

        protected override Expression VisitBinary( BinaryExpression node )
        {
            if ( node is not { NodeType: ExpressionType.Assign, Left: ParameterExpression } )
                return base.VisitBinary( node );

            Visit( node.Right );

            if ( _waiting != null )
                _waiting.Add( node.Left );
            else
                Visit( node.Left );

            return node;
        }

        // In var ( a, b ) = ( 1, F() ), F can't use a yet

        private List<Expression> _waiting;

        protected override Expression VisitBlock( BlockExpression node )
        {
            if ( !XsParser.TupleTarget.IsDeclaration( node ) )
                return base.VisitBlock( node );

            var outer = _waiting;
            _waiting = [];

            foreach ( var step in node.Expressions.SkipLast( 1 ) )
                Visit( step );

            var assigned = _waiting;
            _waiting = outer;

            foreach ( var variable in assigned )
                Visit( variable );

            Visit( node.Result );
            return node;
        }
    }

    // Takes variables out of what a stop shows to the debugger

    private sealed class CaptureTrimmer( ParameterExpression[] variables ) : DeepVisitor
    {
        protected override Expression VisitListInit( ListInitExpression node )
        {
            var kept = node.Initializers.Where( item => !item.Arguments.Any( IsVariable ) ).ToArray();

            return kept.Length == node.Initializers.Count ? base.VisitListInit( node )
                : kept.Length == 0 ? node.NewExpression
                : ListInit( node.NewExpression, kept );
        }

        private bool IsVariable( Expression value ) => value is UnaryExpression { Operand: ParameterExpression variable } && variables.Contains( variable );
    }

    // Leaves out the stops for the debugger, which name every variable and function

    private abstract class CodeVisitor : DeepVisitor
    {
        protected override Expression VisitConditional( ConditionalExpression node )
        {
            if ( !XsParsersHelper.IsStop( node, out var condition ) )
                return base.VisitConditional( node );

            // The statement is here when it is a debug( condition )

            Visit( condition );
            Visit( node.IfFalse );
            return node;
        }

        protected override Expression VisitExtension( Expression node )
        {
            if ( node is not (RestOfBlockExpression or FunctionDeclaration) )
                return base.VisitExtension( node );

            Visit( node.Reduce() );
            return node;
        }
    }

    private sealed class VariableFinder : CodeVisitor
    {
        private readonly HashSet<ParameterExpression> _found = [];

        public static HashSet<ParameterExpression> Find( Expression expression )
        {
            var finder = new VariableFinder();
            finder.Visit( expression );
            return finder._found;
        }

        protected override Expression VisitParameter( ParameterExpression node )
        {
            _found.Add( node );
            return node;
        }
    }
}
