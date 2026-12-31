using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;
using Hyperbee.XS.Core.Parsers;
using Parlot;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.ImplicitConversion;

namespace Hyperbee.XS;

// Patterns: x is string s, x is > 3 and < 5, x switch { ... }, case string s when s.Length > 3:

public partial class XsParser
{
    // What a pattern tests, and the value as it is known to be when the test succeeds

    private readonly record struct Match( Expression Test, Expression Value );

    private abstract record Pattern
    {
        /// <summary>
        /// Where it starts, or where its value does.
        /// </summary>
        public int Offset { get; init; }

        public Match Build( ParseContext context, Expression input )
        {
            StackGuard.ThrowIfDeep();
            return Create( context, input );
        }

        protected abstract Match Create( ParseContext context, Expression input );

        public virtual bool Declares => false;
    }

    private sealed record DiscardPattern : Pattern
    {
        protected override Match Create( ParseContext context, Expression input ) => new( True, input );
    }

    private sealed record NullPattern : Pattern
    {
        protected override Match Create( ParseContext context, Expression input )
        {
            if ( input.Type.IsValueType && !IsNullable( input.Type ) )
                throw new SyntaxException( $"A value of type '{input.Type}' can't be null.", context.Scanner.Cursor, Offset );

            return new( Not( IsNotNull( input ) ), input );
        }
    }

    private sealed record NotPattern( Pattern Inner ) : Pattern
    {
        public override bool Declares => Inner.Declares;
        protected override Match Create( ParseContext context, Expression input ) => new( Negated( Inner.Build( context, input ).Test ), input );

        private static Expression Negated( Expression test ) =>
            test is UnaryExpression { NodeType: ExpressionType.Not } not ? not.Operand : Not( test );
    }

    private sealed record AndPattern( Pattern Left, Pattern Right ) : Pattern
    {
        public override bool Declares => Left.Declares || Right.Declares;

        protected override Match Create( ParseContext context, Expression input )
        {
            var (test, value) = Left.Build( context, input );
            var right = Right.Build( context, value );
            return new( Both( test, right.Test ), right.Value );
        }
    }

    private sealed record OrPattern( Pattern Left, Pattern Right ) : Pattern
    {
        protected override Match Create( ParseContext context, Expression input )
        {
            if ( Left.Declares || Right.Declares )
                throw new SyntaxException( "A pattern with 'or' can't declare a variable.", context.Scanner.Cursor );

            return new( Expression.OrElse( Left.Build( context, input ).Test, Right.Build( context, input ).Test ), input );
        }
    }

    private sealed record ConstantPattern( Expression Value, string Text = null ) : Pattern
    {
        protected override Match Create( ParseContext context, Expression input )
        {
            if ( !IsConstant( Value ) )
                throw new SyntaxException( $"A pattern needs a constant, but found {Text ?? Value.ToString()}.", context.Scanner.Cursor, Offset );

            var (test, input2) = Narrow( context, input, Value, Offset, out var constant );

            // Nothing equals NaN, but the pattern matches it
            if ( IsNaNConstant( constant ) )
            {
                var type = Underlying( constant.Type );
                var hasValue = IsNullable( input2.Type ) ? IsNotNull( input2 ) : True;

                return new( Both( test, Both( hasValue, Call( type.GetMethod( nameof( double.IsNaN ) )!, Convert( input2, type ) ) ) ), input2 );
            }

            return new( Both( test, Operate( ExpressionType.Equal, input2, constant ) ), input2 );
        }
    }

    private static bool IsNaNConstant( Expression constant ) =>
        Underlying( constant.Type ) is var type && (type == typeof( double ) || type == typeof( float )) && IsConstant( constant ) && IsNaN( Evaluate( constant ) );

    private sealed record RelationalPattern( ExpressionType Operator, Expression Value, string Text ) : Pattern
    {
        protected override Match Create( ParseContext context, Expression input )
        {
            if ( !IsConstant( Value ) || IsNull( Value ) || Value.Type == typeof( string ) )
                throw new SyntaxException( $"A pattern compares with a constant number, but found {Text}.", context.Scanner.Cursor, Offset );

            var (test, narrowed) = Narrow( context, input, Value, Offset, out var constant );
            return new( Both( test, Operate( Operator, narrowed, constant ) ), narrowed );
        }
    }

    private sealed record VarPattern( string Name, int End ) : Pattern
    {
        public override bool Declares => Name != "_";

        protected override Match Create( ParseContext context, Expression input ) =>
            new( Name == "_" ? True : Declare( context, Name, End, input ), input );
    }

    // One value of ( 1, y: var y ). The name says which value it is meant to be, and is only checked.

    private readonly record struct PatternPart( string Name, Pattern Pattern, int Offset );

    // string s, { Length: > 3 } s, string { Length: > 3 } s, ( 1, var y ), Point( 1, _ ) { Length: > 3 } p

    private sealed record TypePattern( Type Type, TupleShape Shape, IReadOnlyList<(string[] Path, int[] Offsets, Pattern Pattern)> Members, string Name ) : Pattern
    {
        public IReadOnlyList<PatternPart> Parts { get; init; }

        /// <summary>
        /// Where the name ends in the script.
        /// </summary>
        public int NameEnd { get; init; }

        /// <summary>
        /// The types that a Deconstruct method gives, once the pattern is built. A tuple has none.
        /// </summary>
        public Type[] GivenTypes { get; private set; }

        /// <summary>
        /// Whether this is only the name of a type, as in "x is int".
        /// </summary>
        public bool IsPlain => Name == null && Members == null && Parts == null;

        public override bool Declares => Name is not (null or "_") ||
            Members?.Any( member => member.Pattern.Declares ) == true ||
            Parts?.Any( part => part.Pattern.Declares ) == true;

        /// <summary>
        /// The type that a value has when it matches.
        /// </summary>
        public Type TypeOf( Type input ) => Type ?? Underlying( input );

        /// <summary>
        /// Whether the values are read from an object, which can hold any tuple. It stays an object.
        /// </summary>
        public bool ReadsAnyTuple( Type input ) => Parts != null && TypeOf( input ) == typeof( object );

        protected override Match Create( ParseContext context, Expression input )
        {
            var type = TypeOf( input.Type );

            if ( input.Type.IsByRefLike ? input.Type != type : !IsPlain && !CanBe( input.Type, type ) )
                throw new SyntaxException( $"A value of type '{input.Type}' can't be a '{type}'.", context.Scanner.Cursor, Offset );

            // A plain "x is int" is also the test for a type that x can never have

            var test = ReadsAnyTuple( input.Type ) ? TypeIs( input, typeof( ITuple ) ) : Type == null
                ? !input.Type.IsValueType || IsNullable( input.Type ) ? IsNotNull( input ) : True
                : input.Type.IsByRefLike ? True : TypeIs( input, type );

            var value = input.Type == type || !CanBe( input.Type, type ) ? TupleNames.Named( input, Shape ) : TupleNames.Set( Convert( input, type ), Shape );

            if ( Parts != null )
                test = Both( test, BuildParts( context, ReadsAnyTuple( input.Type ) ? Convert( input, typeof( ITuple ) ) : value ) );

            foreach ( var (path, offsets, pattern) in Members ?? [] )
                test = Both( test, BuildMember( context, value, path, offsets, pattern ) );

            if ( Name is not (null or "_") )
                test = Both( test, Declare( context, Name, NameEnd, value ) );

            return new( test, value );
        }

        private Expression BuildParts( ParseContext context, Expression value )
        {
            if ( value.Type == typeof( ITuple ) )
            {
                return Hold( value, held => BuildEach(
                    context,
                    [.. Parts.Select( ( _, i ) => Property( held, "Item", Constant( i ) ) )],
                    static ( _, _ ) => false,
                    Equal( Property( held, nameof( ITuple.Length ) ), Constant( Parts.Count ) ) ) );
            }

            if ( TupleValue.IsTuple( value.Type ) || TupleValue.IsReferenceTuple( value.Type ) )
            {
                var names = TupleNames.Of( value );

                return Hold( value, held => BuildEach( context, TupleValue.Fields( held ), ( name, i ) => (TupleNames.FindField( names, name ) ?? name) == $"Item{i + 1}", True ) );
            }

            return Hold( value, held =>
            {
                Expression call;
                ParameterExpression[] given;

                try
                {
                    call = CallDeconstruct( context, held, Parts.Count, out given );
                }
                catch ( SyntaxException exception )
                {
                    throw ScriptError.At( context, Offset, exception );
                }

                GivenTypes = [.. given.Select( variable => variable.Type )];

                var parameters = (call as MethodCallExpression)?.Method.GetParameters();
                var test = BuildEach( context, given, ( name, i ) => parameters?[parameters.Length - Parts.Count + i].Name == name, True );

                return test == True ? True : Block( typeof( bool ), given, call, test );
            } );
        }

        private Expression BuildEach( ParseContext context, IReadOnlyList<Expression> values, Func<string, int, bool> isName, Expression test )
        {
            if ( values.Count != Parts.Count )
                throw new SyntaxException( $"The pattern has {Parts.Count} values, but the tuple has {values.Count}.", context.Scanner.Cursor, Offset );

            for ( var i = 0; i < values.Count; i++ )
            {
                var (name, pattern, offset) = Parts[i];

                if ( name != null && !isName( name, i ) )
                    throw new SyntaxException( $"The value in place {i + 1} is not called '{name}'.", context.Scanner.Cursor, offset );

                test = Both( test, Hold( values[i], held => pattern.Build( context, held ).Test ) );
            }

            return test;
        }

        // { A.B: 5 } is { A: { B: 5 } }
        private static Expression BuildMember( ParseContext context, Expression value, Span<string> path, ReadOnlySpan<int> offsets, Pattern pattern )
        {
            var (_, resolver) = context;
            // The names of a tuple are not known any more when the patterns are compared
            path[0] = TupleNames.FindField( TupleNames.Of( value ), path[0] ) ?? path[0];

            Expression member;

            try
            {
                member = TupleValue.FindField( value, path[0] ) ?? resolver.RewriteMemberExpression( value, path[0], null, null );
            }
            catch ( Exception exception ) when ( ScriptError.IsMistake( exception ) )
            {
                throw ScriptError.At( context, offsets[0], exception );
            }

            if ( path.Length == 1 )
                return Hold( member, held => pattern.Build( context, held ).Test );

            var held = TupleNames.Variable( member );
            var inner = IsNullable( held.Type ) ? Property( held, "Value" ) : (Expression) held;
            var test = BuildMember( context, inner, path[1..], offsets[1..], pattern );

            if ( !held.Type.IsValueType || IsNullable( held.Type ) )
                test = Both( IsNotNull( held ), test );

            return Block( typeof( bool ), [held], Assign( held, member ), test );
        }
    }

    private static readonly Expression True = Constant( true );

    private static Expression Both( Expression left, Expression right ) =>
        left == True ? right : right == True ? left : Expression.AndAlso( left, right );

    private static Expression IsNotNull( Expression value ) => IsNullable( value.Type )
        ? Property( value, "HasValue" )
        : ReferenceNotEqual( value, Constant( null, value.Type ) );

    private static Expression Declare( ParseContext context, string name, int end, Expression value )
    {
        context.ThrowIfDeclared( name );

        var variable = TupleNames.Variable( value, name );
        context.Scope().AddFromExpression( name, variable );
        context.AddDeclaration( name, variable, end );
        return Block( Assign( variable, value ), True );
    }

    // Works a value out once, for tests that read it more than once
    private static Expression Hold( Expression value, Func<Expression, Expression> test )
    {
        if ( value is ParameterExpression )
            return test( value );

        var held = TupleNames.Variable( value );
        var result = test( held );

        return result == True ? result : Block( result.Type, [held], Assign( held, value ), result );
    }

    // Gives a value and a constant the same type. An object is tested for the type first.

    private static Match Narrow( ParseContext context, Expression input, Expression value, int offset, out Expression constant )
    {
        if ( TryConvert( value, input.Type, out constant ) && input.Type != typeof( object ) && !input.Type.IsInterface && input.Type != typeof( ValueType ) && input.Type != typeof( Enum ) )
            return new( True, input );

        if ( !CanBe( input.Type, value.Type ) || input.Type.IsValueType )
            throw new SyntaxException( $"A value of type '{input.Type}' can't be compared with a '{value.Type}'.", context.Scanner.Cursor, offset );

        constant = value;
        return new( TypeIs( input, value.Type ), Convert( input, value.Type ) );
    }

    private static bool CanBe( Type from, Type to )
    {
        from = Underlying( from );
        to = Underlying( to );

        return to.IsAssignableFrom( from ) || from.IsAssignableFrom( to ) ||
            !from.IsValueType && !to.IsValueType && (from.IsInterface && !to.IsSealed || to.IsInterface && !from.IsSealed);
    }

    private static bool IsConstant( Expression value )
    {
        // A long sum nests as deeply as it has terms, all on the left

        while ( value is BinaryExpression binary )
        {
            if ( !IsConstant( binary.Right ) )
                return false;

            value = binary.Left;
        }

        return IsConstantOperand( value );
    }

    private static bool IsConstantOperand( Expression value ) => value switch
    {
        ConstantExpression constant => constant.Value is not Type,
        DefaultExpression => value.Type != typeof( void ),
        ParameterExpression => Constants.TryGetValue( value, out _ ),
        MemberExpression { Member: FieldInfo field } => field.IsLiteral || field.IsInitOnly && field.IsStatic && field.FieldType == typeof( decimal ),
        UnaryExpression unary => unary.Operand != null && IsConstant( unary.Operand ),
        _ => false
    };

    // Reads patterns by hand, because what a word means depends on the words around it

    private sealed class PatternReader( Parser<Expression> variable, Parser<Expression> operand )
    {
        private static readonly Parser<NamedType> TypeName = XsParsers.NamedType( TypeSuffix.Pattern );

        public Pattern Read( ParseContext context )
        {
            var left = ReadAnd( context );

            while ( TryReadWord( context, "or" ) )
                left = new OrPattern( left, ReadAnd( context ) );

            return left;
        }

        private Pattern ReadAnd( ParseContext context )
        {
            var left = ReadNot( context );

            while ( TryReadWord( context, "and" ) )
                left = new AndPattern( left, ReadNot( context ) );

            return left;
        }

        private Pattern ReadNot( ParseContext context )
        {
            StackGuard.ThrowIfDeep();

            return TryReadWord( context, "not" ) ? new NotPattern( ReadNot( context ) ) : ReadPrimary( context );
        }

        private Pattern ReadPrimary( ParseContext context )
        {
            context.SkipWhiteSpace();

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            if ( TryReadChar( context, '(' ) )
            {
                // "( 1 + 2 ) * 3" and "(int) x" are constants, not patterns in parentheses

                if ( !IsCast( context, start ) )
                {
                    var name = ReadPartName( context, out var offset );
                    var inner = Read( context );

                    if ( name != null || TryPeekChar( context, ',' ) )
                        return ReadRest( context, default, ReadParts( context, new( name, inner, offset ) ), start.Offset );

                    if ( !TryReadChar( context, ')' ) )
                        throw new SyntaxException( "Invalid pattern: expected ')'.", cursor );

                    context.SkipWhiteSpace();

                    if ( cursor.Eof || cursor.Current is not ('+' or '-' or '*' or '/' or '%') )
                        return inner;
                }

                cursor.ResetPosition( start );
                return ReadConstant( context );
            }

            if ( !cursor.Eof && cursor.Current is '<' or '>' )
                return ReadRelational( context );

            if ( !cursor.Eof && cursor.Current == '{' )
                return new TypePattern( null, null, ReadMembers( context ), ReadName( context ) ) { Offset = start.Offset, NameEnd = cursor.Offset };

            if ( !cursor.Eof && cursor.Current == '[' )
                return ReadList( context );

            if ( TryReadWord( context, "null" ) )
                return new NullPattern { Offset = start.Offset };

            var known = new ParseResult<Expression>();

            if ( variable.Parse( context, ref known ) )
            {
                cursor.ResetPosition( start );
                return ReadConstant( context );
            }

            if ( TryReadWord( context, "_" ) )
                return new DiscardPattern();

            if ( TryReadWord( context, "var" ) )
                return TryPeekChar( context, '(' ) ? ReadNames( context ) : new VarPattern( ReadName( context ) ?? throw new SyntaxException( "Invalid pattern: expected a name after 'var'.", cursor ), cursor.Offset );

            // "int.MaxValue" starts like a type

            var type = new ParseResult<NamedType>();

            if ( TypeName.Parse( context, ref type ) && (cursor.Eof || cursor.Current != '.') )
                return ReadRest( context, type.Value, TryReadChar( context, '(' ) ? ReadParts( context ) : null, start.Offset );

            cursor.ResetPosition( start );
            return ReadConstant( context );
        }

        // > 5. It is apart, because patterns in parentheses go through the method above, and what it holds makes them take more of the stack

        private RelationalPattern ReadRelational( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var isLess = cursor.Current == '<';
            cursor.Advance();

            var orEqual = context.Scanner.ReadChar( '=' );
            var limit = ReadConstant( context );

            return new RelationalPattern( (isLess, orEqual) switch
            {
                (true, true ) => ExpressionType.LessThanOrEqual,
                (true, false ) => ExpressionType.LessThan,
                (false, true ) => ExpressionType.GreaterThanOrEqual,
                (false, false ) => ExpressionType.GreaterThan
            }, limit.Value, limit.Text )
            { Offset = limit.Offset };
        }

        // What can follow a type or the values in parentheses: { Length: > 3 } name

        private TypePattern ReadRest( ParseContext context, NamedType type, List<PatternPart> parts, int offset )
        {
            var members = TryPeekChar( context, '{' ) ? ReadMembers( context ) : null;
            return new TypePattern( type.Type, type.Shape, members, ReadName( context ) ) { Parts = parts, Offset = offset, NameEnd = context.Scanner.Cursor.Offset };
        }

        // ( 1, y: var y ), from after the '(' or after its first value

        private List<PatternPart> ReadParts( ParseContext context, PatternPart? first = null )
        {
            var parts = new List<PatternPart>();

            if ( first != null )
                parts.Add( first.Value );
            else if ( TryReadChar( context, ')' ) )
                return parts;
            else
                parts.Add( ReadPart( context ) );

            while ( !TryReadChar( context, ')' ) )
            {
                if ( !TryReadChar( context, ',' ) )
                    throw new SyntaxException( "Invalid pattern: expected ',' or ')'.", context.Scanner.Cursor );

                parts.Add( ReadPart( context ) );
            }

            return parts;
        }

        private PatternPart ReadPart( ParseContext context )
        {
            var name = ReadPartName( context, out var offset );
            return new( name, Read( context ), offset );
        }

        private ListPattern ReadList( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var offset = cursor.Offset;
            var first = new List<Pattern>();
            List<Pattern> last = null;
            Pattern rest = null;

            TryReadChar( context, '[' );

            while ( !TryReadChar( context, ']' ) )
            {
                if ( TryReadDots( context ) )
                {
                    if ( last != null )
                        throw new SyntaxException( "A list pattern can have one '..'.", cursor, cursor.Offset - 2 );

                    context.SkipWhiteSpace();

                    if ( !TryPeekChar( context, ',' ) && !TryPeekChar( context, ']' ) )
                        rest = Read( context );

                    last = [];
                }
                else
                {
                    (last ?? first).Add( Read( context ) );
                }

                if ( TryReadChar( context, ',' ) )
                    continue;

                if ( TryReadChar( context, ']' ) )
                    break;

                throw new SyntaxException( "Invalid pattern: expected ',' or ']'.", cursor );
            }

            return new ListPattern( first, last, ReadName( context ) )
            {
                Offset = offset,
                NameEnd = cursor.Offset,
                Rest = rest is DiscardPattern or VarPattern { Name: "_" } ? null : rest
            };
        }

        private static string ReadPartName( ParseContext context, out int offset )
        {
            context.SkipWhiteSpace();

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;
            offset = start.Offset;

            if ( TryPeekWord( context, out var name ) && TryReadWord( context, name ) && TryReadChar( context, ':' ) && cursor.Current != ':' )
                return name;

            cursor.ResetPosition( start );
            return null;
        }

        // The ( a, ( b, _ ) ) of var ( a, ( b, _ ) )

        private static TypePattern ReadNames( ParseContext context )
        {
            context.SkipWhiteSpace();

            var cursor = context.Scanner.Cursor;
            var start = cursor.Offset;
            var parts = new List<PatternPart>();

            TryReadChar( context, '(' );

            do
            {
                context.SkipWhiteSpace();
                var offset = cursor.Offset;

                parts.Add( new( null, TryPeekChar( context, '(' )
                    ? ReadNames( context )
                    : new VarPattern( ReadName( context ) ?? throw new SyntaxException( "Invalid pattern: expected a name.", cursor ), cursor.Offset ), offset ) );
            } while ( TryReadChar( context, ',' ) );

            if ( !TryReadChar( context, ')' ) )
                throw new SyntaxException( "Invalid pattern: expected ',' or ')'.", cursor );

            return new TypePattern( null, null, null, null ) { Parts = parts, Offset = start };
        }

        private static bool IsCast( ParseContext context, TextPosition start )
        {
            var cursor = context.Scanner.Cursor;
            var inner = cursor.Position;
            var type = new ParseResult<NamedType>();

            var isCast = TypeName.Parse( context, ref type ) && TryReadChar( context, ')' ) && StartsOperand( context ) && !StartsWithWord( context );

            cursor.ResetPosition( isCast ? start : inner );
            return isCast;
        }

        // "(int) and > 5"
        private static bool StartsWithWord( ParseContext context ) =>
            TryPeekWord( context, out var word ) && word is "and" or "or" or "when";

        private ConstantPattern ReadConstant( ParseContext context )
        {
            context.SkipWhiteSpace();

            var value = new ParseResult<Expression>();
            var cursor = context.Scanner.Cursor;
            var start = cursor.Offset;

            // A message shows it as the script has it: "t.id", and not "t.Item1"

            return operand.Parse( context, ref value )
                ? new ConstantPattern( value.Value, cursor.Buffer[start..cursor.Offset].Trim() ) { Offset = start }
                : throw context.FindMistake( "Invalid pattern." );
        }

        private List<(string[], int[], Pattern)> ReadMembers( ParseContext context )
        {
            var cursor = context.Scanner.Cursor;
            var members = new List<(string[], int[], Pattern)>();

            TryReadChar( context, '{' );

            while ( !TryReadChar( context, '}' ) )
            {
                var path = new List<string>();
                var offsets = new List<int>();

                do
                {
                    context.SkipWhiteSpace();
                    offsets.Add( cursor.Offset );

                    if ( !IdentifierReader.TryRead( cursor, out var name ) )
                        throw new SyntaxException( "Invalid pattern: expected the name of a member.", cursor );

                    path.Add( name.ToString() );
                } while ( TryReadChar( context, '.' ) );

                if ( !TryReadChar( context, ':' ) )
                    throw new SyntaxException( "Invalid pattern: expected ':' after the name of a member.", cursor );

                members.Add( ([.. path], [.. offsets], Read( context )) );

                if ( TryReadChar( context, ',' ) )
                    continue;

                if ( TryReadChar( context, '}' ) )
                    break;

                throw new SyntaxException( "Invalid pattern: expected '}'.", cursor );
            }

            return members;
        }

        private static string ReadName( ParseContext context )
        {
            if ( !TryPeekWord( context, out var word ) || word is "and" or "or" or "when" or "is" or "as" or "switch" )
                return null;

            TryReadWord( context, word );
            return word;
        }
    }

    private static bool TryReadChar( ParseContext context, char expected )
    {
        var start = context.Scanner.Cursor.Position;

        context.SkipWhiteSpace();

        if ( context.Scanner.ReadChar( expected ) )
            return true;

        context.Scanner.Cursor.ResetPosition( start );
        return false;
    }

    private static bool TryPeekChar( ParseContext context, char expected )
    {
        var start = context.Scanner.Cursor.Position;
        var isNext = TryReadChar( context, expected );

        context.Scanner.Cursor.ResetPosition( start );
        return isNext;
    }

    private static bool TryPeekWord( ParseContext context, out string word )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        word = IdentifierReader.TryRead( cursor, out var identifier ) ? identifier.ToString() : null;

        cursor.ResetPosition( start );
        return word != null;
    }

    private static bool TryReadWord( ParseContext context, string expected )
    {
        var cursor = context.Scanner.Cursor;
        var start = cursor.Position;

        context.SkipWhiteSpace();

        if ( IdentifierReader.TryRead( cursor, out var word ) && word.SequenceEqual( expected ) )
            return true;

        cursor.ResetPosition( start );
        return false;
    }

    // value is pattern

    private sealed class IsPatternParser( Expression left, PatternReader patterns ) : Parser<Expression>
    {
        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var start = context.Scanner.Cursor.Offset;
            var isMatch = !context.IsAfterBody() && TryReadWord( context, "is" );
            var offset = context.Scanner.Cursor.Offset - 2;

            if ( isMatch )
            {
                ThrowIfNoValue( left, "is", context );

                var pattern = patterns.Read( context );
                var end = context.Scanner.Cursor.Offset;

                var test = pattern is TypePattern { IsPlain: true } type && !left.Type.IsByRefLike
                    ? TypeIs( left, type.Type )
                    : Hold( left, held => pattern.Build( context, held ).Test );

                WarnAboutPattern( context, left.Type, pattern, offset );

                // F() is _ calls F

                if ( test == True && left is not (ParameterExpression or ConstantExpression or DefaultExpression) )
                    test = Block( left, True );

                result.Set( start, end, test );
            }

            context.ExitParser( this );
            return isMatch;
        }
    }

    // value switch { pattern when guard => result, ... }

    private sealed class SwitchExpressionParser( Expression left, PatternReader patterns, Parser<Expression> expression ) : Parser<Expression>
    {
        private readonly Parser<Expression> _choice = Choice( expression );

        private sealed record Arm( Expression Test, IReadOnlyList<ParameterExpression> Variables, Expression Value, Reach Reach );

        public override bool Parse( ParseContext context, ref ParseResult<Expression> result )
        {
            context.EnterParser( this );

            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            if ( context.IsAfterBody() || !TryReadWord( context, "switch" ) || !TryReadChar( context, '{' ) )
            {
                cursor.ResetPosition( start );
                context.ExitParser( this );
                return false;
            }

            ThrowIfNoValue( left, "switch", context );

            var held = left as ParameterExpression ?? TupleNames.Variable( left );
            var arms = new List<Arm>();

            while ( !TryReadChar( context, '}' ) )
            {
                arms.Add( ReadArm( context, held ) );

                if ( TryReadChar( context, ',' ) )
                    continue;

                if ( TryReadChar( context, '}' ) )
                    break;

                throw new SyntaxException( "Invalid switch: expected ',' or '}' after an arm.", cursor );
            }

            if ( arms.Count == 0 )
                throw new SyntaxException( "A switch needs at least one arm.", cursor );

            ThrowIfNeverRuns( context, left.Type, [.. arms.Select( arm => arm.Reach )] );

            var values = arms.Select( arm => arm.Value ).ToArray();
            var type = FindCommonType( values );

            var value = type == null
                ? new UntypedChoiceExpression( "The arms of the switch have no common type.", values, Build )
                : Build( type );

            if ( type != null && !values.Contains( value ) )
                TargetTypedExpression.WithChoice( value, Build );

            result.Set( start.Offset, cursor.Offset, value );
            context.ExitParser( this );
            return true;

            Expression Build( Type target )
            {
                if ( ConvertAll( values, target ) is not { } converted )
                    return null;

                Expression body = arms[^1].Test == True ? null : Throw( New( NoMatch ), target );

                for ( var i = arms.Count - 1; i >= 0; i-- )
                {
                    var (test, variables, _, _) = arms[i];

                    body = test == True ? converted[i] : Condition( test, converted[i], body!, target );

                    if ( variables.Count > 0 )
                        body = Block( target, variables, body );
                }

                return held == left ? body : Block( target, [held], Assign( held, left ), body );
            }
        }

        private Arm ReadArm( ParseContext context, ParameterExpression held )
        {
            var cursor = context.Scanner.Cursor;
            var xsContext = (XsContext) context;
            var outerArrow = xsContext.ArmArrow;

            context.SkipWhiteSpace();

            if ( TryPeekWord( context, out var word ) && word is "case" or "default" && !context.Scope().Variables.TryGetValue( word, out _ ) && !IsDefaultValue( context, word ) )
                throw new SyntaxException( "An arm of a switch that gives a value is 'pattern => value', and '_ => value' takes the rest.", cursor );

            xsContext.ArmArrow = cursor.Offset + SourceText.SkipExpression( cursor.Span, 0, toArrow: true );

            context.EnterScope( FrameType.Block );

            var offset = cursor.Offset;
            var pattern = patterns.Read( context );
            var test = pattern.Build( context, held ).Test;
            var hasGuard = TryReadWord( context, "when" );

            if ( hasGuard )
                test = Both( test, ReadGuard( context, expression ) );

            context.SkipWhiteSpace();

            if ( cursor.Offset != xsContext.ArmArrow || !cursor.Match( "=>" ) )
                throw new SyntaxException( "Invalid switch: expected '=>' after a pattern.", cursor );

            cursor.Advance( 2 );
            xsContext.ArmArrow = outerArrow;

            var value = new ParseResult<Expression>();

            if ( !_choice.Parse( context, ref value ) )
                throw new SyntaxException( "Invalid switch: expected a value after '=>'.", cursor );

            var variables = context.Scope().TakeVariables();
            context.ExitScope();

            return new Arm( test, variables, value.Value, new Reach( pattern, hasGuard, offset ) );
        }

        // default( int ) => ...

        private static bool IsDefaultValue( ParseContext context, string word )
        {
            var cursor = context.Scanner.Cursor;
            var start = cursor.Position;

            var isValue = word == "default" && TryReadWord( context, word ) && TryReadChar( context, '(' );

            cursor.ResetPosition( start );
            return isValue;
        }

        // What C# throws, where the library has it
        private static readonly ConstructorInfo NoMatch =
            (Type.GetType( "System.Runtime.CompilerServices.SwitchExpressionException, System.Runtime.Extensions" ) ?? typeof( InvalidOperationException ))
            .GetConstructor( Type.EmptyTypes )!;
    }

    private static Expression ReadGuard( ParseContext context, Parser<Expression> expression )
    {
        var guard = new ParseResult<Expression>();

        if ( !expression.Parse( context, ref guard ) || !TryConvert( guard.Value, typeof( bool ), out var condition ) )
            throw new SyntaxException( "'when' needs a condition.", context.Scanner.Cursor );

        return condition;
    }

    private static void ThrowIfNoValue( Expression value, string before, ParseContext context )
    {
        TargetTypedExpression.ThrowIfNoTarget( value );

        if ( value.Type == typeof( void ) )
            throw new SyntaxException( $"The expression before '{before}' has no value.", context.Scanner.Cursor );
    }
}
