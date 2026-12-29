using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS;

// Parameters that a function or a lambda of a script gives back: ( ref int x ) => x++

public partial class XsParser
{
    // The function that a parameter belongs to, and the word before it. .NET only knows that it is one of them.

    private sealed record Modifier( string Word, Frame Function );

    private static readonly ConditionalWeakTable<ParameterExpression, Modifier> Modifiers = new();

    // The word, unless it is the type: ( ref x ) => 1

    private static string ReadModifier( ParseContext context )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        if ( IdentifierReader.TryRead( cursor, out var word ) )
        {
            var modifier = word.SequenceEqual( "ref" ) ? "ref" : word.SequenceEqual( "out" ) ? "out" : word.SequenceEqual( "in" ) ? "in" : null;
            var text = cursor.Span;
            var at = 0;

            // A type and a name follow

            if ( modifier != null && SourceText.SkipSpace( text, ref at ) && SourceText.SkipType( text, ref at ) && SourceText.SkipIdentifier( text, ref at ) )
                return modifier;
        }

        cursor.ResetPosition( start );
        return null;
    }

    private static ParameterExpression CreateParameter( ParseScope scope, Type type, string name, string modifier )
    {
        if ( modifier == null )
            return Parameter( type, name );

        var parameter = Parameter( type.MakeByRefType(), name );
        Modifiers.Add( parameter, new( modifier, scope.Frame ) );
        return parameter;
    }

    internal static string ModifierOf( ParameterExpression parameter ) => Modifiers.TryGetValue( parameter, out var modifier ) ? modifier.Word : null;

    internal static string ModifierOf( ParameterInfo parameter ) =>
        !parameter.ParameterType.IsByRef ? null : parameter.IsOut ? "out" : parameter.IsIn ? "in" : "ref";

    // .NET can't keep such a parameter for later, and what it refers to can be gone by then

    internal static void ThrowIfKept( ParseContext context, ParameterExpression variable, int offset )
    {
        if ( variable.Type.IsByRefLike )
        {
            ThrowIfSpanIsKept( context, variable, offset );
            return;
        }

        if ( !variable.IsByRef || !Modifiers.TryGetValue( variable, out var modifier ) )
            return;

        var frame = context.Scope().Frame;

        while ( frame != modifier.Function && frame is { FrameType: not FrameType.Method, IsEnumerable: false } )
            frame = frame.Parent;

        if ( frame == modifier.Function )
            return;

        throw new SyntaxException(
            $"'{variable.Name}' is {(modifier.Word == "ref" ? "a" : "an")} '{modifier.Word}' parameter, so a lambda, a function or a block inside its function can't use it. Copy it to a variable first.",
            context.Scanner.Cursor, offset );
    }

    // The same for a span, which can only be on the stack

    private static void ThrowIfSpanIsKept( ParseContext context, ParameterExpression variable, int offset )
    {
        var scope = context.Scope();
        var frame = scope.Frame;

        // Each frame has its own names. The first one that has the variable declared it.

        foreach ( var node in scope.Variables.Nodes() )
        {
            if ( frame == null || node.Dictionary.TryGetValue( variable.Name!, out var found ) && found == variable )
                return;

            if ( frame.FrameType == FrameType.Method || frame.IsEnumerable )
                break;

            frame = frame.Parent;
        }

        throw new SyntaxException(
            $"'{variable.Name}' is a '{variable.Type}', so a lambda, a function or an 'async' or 'enumerable' block can't use it. Copy its items to a variable first, as in 'ToArray()'.",
            context.Scanner.Cursor, offset );
    }

    // An "out" parameter has a value from the start, as any variable of a script has

    private static IEnumerable<Expression> ClearOutParameters( ParameterExpression[] parameters ) =>
        parameters.Where( parameter => ModifierOf( parameter ) == "out" ).Select( parameter => Assign( parameter, Default( parameter.Type ) ) );

    // The type of a function with these parameters. .NET has one for up to 16 parameters without such a word.

    private static Type FunctionType( ParseContext context, IReadOnlyList<(Type Type, string Modifier)> parameters, Type returnType )
    {
        if ( parameters.Count <= 16 && parameters.All( parameter => parameter.Modifier == null ) )
            return GetDelegateType( [.. parameters.Select( parameter => parameter.Type ), returnType] );

        return AnonymousTypes.MakeFunction(
            (context as XsContext)?.AssemblyName,
            [.. parameters.Select( parameter => parameter.Modifier ?? string.Empty )],
            [.. parameters.Select( parameter => parameter.Type )],
            returnType );
    }

    private static LambdaExpression CreateLambda( ParseContext context, Expression body, ParameterExpression[] parameters ) =>
        Lambda( FunctionType( context, [.. parameters.Select( parameter => (parameter.Type, ModifierOf( parameter )) )], body.Type ), body, parameters );

    // Checks the words before the arguments, and converts a value that is given to an "in" parameter

    private static IReadOnlyList<Expression> CheckModifiers( Expression function, MethodInfo invoke, IReadOnlyList<Expression> args )
    {
        var parameters = invoke.GetParameters();

        if ( args.Count != parameters.Length )
            return args;

        var result = args.ToArray();

        for ( var i = 0; i < result.Length; i++ )
        {
            var expected = ModifierOf( parameters[i] );
            var given = (args[i] as ByRefArgumentExpression)?.Keyword;

            if ( given == expected )
                continue;

            if ( given == null && expected == "in" )
            {
                if ( ImplicitConversion.TryConvertExactly( args[i], parameters[i].ParameterType.GetElementType()!, out var converted ) )
                    result[i] = converted;

                continue;
            }

            var name = function is ParameterExpression variable && Functions.TryGetValue( variable, out var own ) ? own.Parameters[i].Name : parameters[i].Name;
            throw new SyntaxException( expected == null ? $"The parameter '{name}' doesn't take '{given}'." : $"The parameter '{name}' needs '{expected}'." );
        }

        return result;
    }
}
