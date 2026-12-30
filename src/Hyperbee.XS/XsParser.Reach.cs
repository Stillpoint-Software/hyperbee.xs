using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;
using Parlot.Fluent;
using static System.Linq.Expressions.Expression;
using static Hyperbee.XS.Core.ImplicitConversion;

namespace Hyperbee.XS;

// Finds a case that can never run, because no value matches it, or because the ones before it take
// every value that does. A case and what the earlier ones leave are tests on the value and on its
// members. The case can run when one value passes them all. When that is not known, it can.

public partial class XsParser
{
    private const int MaxReachWork = 200_000;

    private readonly record struct Reach( Pattern Pattern, bool HasGuard, int Offset );

    // The value of the switch, or a member of it

    private sealed class Place( Type type, bool isLength = false )
    {
        private readonly Dictionary<object, Place> _members = [];

        public Type Type => type;
        public Type ValueType { get; } = Underlying( type );
        public bool CanBeNull { get; } = !type.IsValueType || IsNullable( type );
        public bool IsLength => isLength; // never less than 0

        public Place Member( Expression member, string name )
        {
            object key = member is MemberExpression { Member: var info } ? (info.DeclaringType, info.Name) : name;

            if ( !_members.TryGetValue( key, out var place ) )
                _members[key] = place = new Place( member.Type, name == "Length" && (ValueType == typeof( string ) || ValueType.IsArray) );

            return place;
        }

        // An item of a list. Those with a number below 0 count from the end, and can be one of the others.

        public Place Item( int index, Type type )
        {
            if ( !_members.TryGetValue( index, out var place ) )
                _members[index] = place = new Place( type );

            return place;
        }

        // The items between the first and the last ones of a list, which can be one of the others too

        public Place Rest( int first, int last, Type type )
        {
            var key = (first, last);

            if ( !_members.TryGetValue( key, out var place ) )
                _members[key] = place = new Place( type );

            return place;
        }

        // What a type gives when it is taken apart into a number of values

        public Place Part( Type from, int count, int index, Type given )
        {
            var key = (from, count, index);

            if ( !_members.TryGetValue( key, out var place ) )
                _members[key] = place = new Place( given );

            return place;
        }
    }

    private enum TestKind
    {
        Null,
        Type,
        Value,
        Range,
        Unknown
    }

    // The length that a list pattern asks for. Only the checks here use it.

    private sealed record LengthPattern( int Count, bool IsExact ) : Pattern
    {
        protected override Match Create( ParseContext context, Expression input ) => throw new NotSupportedException();
    }

    private abstract record Claim;

    private sealed record AllOf( params Claim[] Claims ) : Claim;

    private sealed record AnyOf( params Claim[] Claims ) : Claim;

    private sealed record Test( Place Place, TestKind Kind, object Value, bool IsTrue, ExpressionType Operator = default ) : Claim
    {
        public Test Opposite => this with { IsTrue = !IsTrue };

        // What a value other than null says

        public bool Holds( object value ) => Kind == TestKind.Unknown || IsTrue == Kind switch
        {
            TestKind.Type => ((Type) Value).IsInstanceOfType( value ),
            TestKind.Value => Value.Equals( value ),
            TestKind.Range => Value.GetType() == value.GetType() && IsInRange( value ),
            _ => false
        };

        private bool IsInRange( object value )
        {
            if ( IsNaN( value ) || IsNaN( Value ) )
                return false;

            var order = ((IComparable) value).CompareTo( Value );

            return Operator switch
            {
                ExpressionType.GreaterThan => order > 0,
                ExpressionType.GreaterThanOrEqual => order >= 0,
                ExpressionType.LessThan => order < 0,
                _ => order <= 0
            };
        }
    }

    private static bool IsNaN( object value ) => value is double.NaN or float.NaN;

    // Returns whether the cases take every value, so that a default never runs

    private static bool ThrowIfNeverRuns( ParseContext context, Type input, Reach[] cases )
    {
        var (_, resolver) = context;
        var reader = new ClaimReader( resolver );
        var value = new Place( input );
        var left = new List<Claim>();
        var work = new StrongBox<int>();

        foreach ( var (pattern, hasGuard, offset) in cases )
        {
            var matches = reader.Read( pattern, value, input, true );

            if ( !CanHold( [.. left, matches], work ) )
            {
                throw new SyntaxException( CanHold( [matches], work )
                    ? "This case never runs, because the ones before it take the same values."
                    : $"This case never runs, because no value of type '{input}' matches it.", context.Scanner.Cursor, offset );
            }

            if ( !hasGuard )
                left.Add( reader.Read( pattern, value, input, false ) );
        }

        return !CanHold( left, work );
    }

    private sealed class ClaimReader( TypeResolver resolver )
    {
        private readonly Dictionary<(Expression, Type), object> _constants = [];

        // What a pattern says about a place, or what it says when it does not match

        public Claim Read( Pattern pattern, Place place, Type type, bool isTrue )
        {
            switch ( pattern )
            {
                case OrPattern or:
                    return Join( !isTrue, Read( or.Left, place, type, isTrue ), Read( or.Right, place, type, isTrue ) );

                case AndPattern and:
                    return Join( isTrue, Read( and.Left, place, type, isTrue ), Read( and.Right, place, Narrowed( and.Left, type ), isTrue ) );

                case NotPattern not:
                    return Read( not.Inner, place, type, !isTrue );

                case NullPattern:
                    return new Test( place, TestKind.Null, null, isTrue );

                case ConstantPattern constant:
                    return IsNullValue( constant.Value )
                        ? new Test( place, TestKind.Null, null, isTrue )
                        : Compare( TestKind.Value, constant.Value, default );

                case RelationalPattern range:
                    return Compare( TestKind.Range, range.Value, range.Operator );

                case TypePattern test:
                    var tests = new List<Claim> { new Test( place, TestKind.Null, null, !isTrue ) };

                    var narrowed = Narrowed( test, type );

                    if ( test.Type != null )
                        tests.Add( new Test( place, TestKind.Type, Underlying( test.Type ), isTrue ) );

                    if ( test.ReadsAnyTuple( type ) )
                        tests.Add( new Test( place, TestKind.Type, typeof( ITuple ), isTrue ) );

                    if ( test.Parts != null )
                        tests.AddRange( ReadParts( place, test.ReadsAnyTuple( type ) ? typeof( ITuple ) : narrowed, test, isTrue ) );

                    foreach ( var (path, _, inner) in test.Members ?? [] )
                        tests.Add( ReadMember( place, narrowed, path, inner, isTrue ) );

                    return Join( isTrue, [.. tests] );

                case ListPattern list:
                    var items = new List<Claim> { new Test( place, TestKind.Null, null, !isTrue ) };

                    if ( !list.TakesAnyLength )
                        items.Add( ReadMember( place, Underlying( type ), [list.LengthName], new LengthPattern( list.Count, list.Last == null ), isTrue ) );

                    for ( var i = 0; i < list.First.Count; i++ )
                        items.Add( Read( list.First[i], place.Item( i, list.ItemType ), list.ItemType, isTrue ) );

                    for ( var i = 0; i < list.Last?.Count; i++ )
                        items.Add( Read( list.Last[i], place.Item( i - list.Last.Count, list.ItemType ), list.ItemType, isTrue ) );

                    if ( list.Rest != null )
                        items.Add( Read( list.Rest, place.Rest( list.First.Count, list.Last.Count, list.RestType ), list.RestType, isTrue ) );

                    return Join( isTrue, [.. items] );

                case LengthPattern length:
                    return length.IsExact
                        ? new Test( place, TestKind.Value, length.Count, isTrue )
                        : new Test( place, TestKind.Range, length.Count, isTrue, ExpressionType.GreaterThanOrEqual );

                default: // _ and var x
                    return Join( isTrue );
            }

            Claim Compare( TestKind kind, Expression constant, ExpressionType comparison ) => Known( constant, type ) is { } known && MayOverlap( known.GetType(), Underlying( type ) )
                ? new Test( place, kind, known, isTrue, comparison )
                : new Test( place, TestKind.Unknown, constant, isTrue, comparison );
        }

        IEnumerable<Claim> ReadParts( Place place, Type type, TypePattern pattern, bool isTrue )
        {
            var parts = pattern.Parts;

            if ( type == typeof( ITuple ) )
                yield return new Test( place.Member( Property( Parameter( type ), nameof( ITuple.Length ) ), null ), TestKind.Value, parts.Count, isTrue );

            for ( var i = 0; i < parts.Count; i++ )
            {
                if ( type != typeof( ITuple ) && pattern.GivenTypes == null )
                {
                    yield return ReadMember( place, type, [$"Item{i + 1}"], parts[i].Pattern, isTrue );
                    continue;
                }

                var given = pattern.GivenTypes?[i] ?? typeof( object );
                yield return Read( parts[i].Pattern, place.Part( type, parts.Count, i, given ), given, isTrue );
            }
        }

        Claim ReadMember( Place place, Type type, ReadOnlySpan<string> path, Pattern pattern, bool isTrue )
        {
            var input = Parameter( type );
            var expression = TupleValue.FindField( input, path[0] ) ?? resolver.RewriteMemberExpression( input, path[0], null, null );
            var member = place.Member( expression, path[0] );

            return path.Length == 1
                ? Read( pattern, member, expression.Type, isTrue )
                : Join( isTrue, new Test( member, TestKind.Null, null, !isTrue ), ReadMember( member, Underlying( expression.Type ), path[1..], pattern, isTrue ) );
        }

        static Claim Join( bool isAll, params Claim[] claims ) => isAll ? new AllOf( claims ) : new AnyOf( claims );

        // The type that the pattern after an "and" sees

        Type Narrowed( Pattern pattern, Type type ) => pattern switch
        {
            AndPattern and => Narrowed( and.Right, Narrowed( and.Left, type ) ),
            ListPattern => Underlying( type ),
            TypePattern test => CanBe( type, test.TypeOf( type ) ) ? test.TypeOf( type ) : type,
            ConstantPattern { Value: var constant } => NarrowedTo( constant, type ),
            RelationalPattern { Value: var limit } => NarrowedTo( limit, type ),
            _ => type
        };

        static Type NarrowedTo( Expression constant, Type type ) =>
            type == typeof( object ) || type.IsInterface || type == typeof( ValueType ) || type == typeof( Enum ) || !TryConvert( constant, type, out _ ) ? constant.Type : type;

        static bool IsNullValue( Expression constant ) =>
            constant is ConstantExpression { Value: null } || constant is DefaultExpression && (!constant.Type.IsValueType || IsNullable( constant.Type ));

        // The value of a constant as the switch sees it, or null when it is not known

        object Known( Expression constant, Type type )
        {
            if ( constant is ConstantExpression { Value: Type named } )
                return named;

            if ( !_constants.TryGetValue( (constant, type), out var known ) )
                _constants[(constant, type)] = known = IsConstant( constant ) ? Evaluate( ConvertOrKeep( constant, Underlying( type ) ) ) : null;

            return known;
        }
    }

    // Whether some value passes every test. It tries each way that a choice can go, up to a limit.

    private static bool CanHold( IEnumerable<Claim> claims, StrongBox<int> work )
    {
        return Search( claims, [] );

        bool Search( IEnumerable<Claim> next, IEnumerable<Test> known )
        {
            var tests = new HashSet<Test>( known );
            var choices = new List<AnyOf>();
            var open = new Stack<Claim>( next );

            do
            {
                while ( open.TryPop( out var claim ) )
                {
                    if ( claim is AllOf all )
                        Array.ForEach( all.Claims, open.Push );
                    else if ( claim is AnyOf any )
                        choices.Add( any );
                    else if ( tests.Contains( ((Test) claim).Opposite ) )
                        return false;
                    else
                        tests.Add( (Test) claim );
                }

                work.Value += tests.Count + choices.Count;

                // A choice that is already made, or that has one way left, is none

                choices.RemoveAll( choice => Array.Exists( choice.Claims, claim => claim is Test test && tests.Contains( test ) ) );

                for ( var i = choices.Count - 1; i >= 0; i-- )
                {
                    var ways = Array.FindAll( choices[i].Claims, claim => claim is not Test test || !tests.Contains( test.Opposite ) );

                    if ( ways.Length == 0 )
                        return false;

                    choices[i] = new AnyOf( ways );

                    if ( ways.Length > 1 )
                        continue;

                    open.Push( ways[0] );
                    choices.RemoveAt( i );
                }
            } while ( open.Count > 0 );

            if ( !tests.GroupBy( test => test.Place ).All( place => HasValue( place.Key, [.. place] ) ) )
                return false;

            // Many cases with many members have more ways than there is time for

            return choices.Count == 0 || work.Value > MaxReachWork || Array.Exists( choices[0].Claims, way => Search( choices.Skip( 1 ).Append( way ), tests ) );
        }
    }

    // Whether a place can have a value that passes these tests

    private static bool HasValue( Place place, Test[] tests )
    {
        if ( place.CanBeNull && Array.TrueForAll( tests, test => test.Kind == TestKind.Unknown || test.IsTrue == (test.Kind == TestKind.Null) ) )
            return true;

        if ( Array.Exists( tests, test => test.Kind == TestKind.Null && test.IsTrue ) )
            return false;

        var types = new List<Type> { place.ValueType };

        foreach ( var test in tests )
        {
            if ( test.IsTrue && test.Kind is TestKind.Type )
                types.Add( (Type) test.Value );
            else if ( test.IsTrue && (test.Kind is TestKind.Value or TestKind.Range) )
                types.Add( test.Value.GetType() );
        }

        for ( var i = 1; i < types.Count; i++ )
        {
            for ( var j = 0; j < i; j++ )
            {
                if ( !MayOverlap( types[i], types[j] ) )
                    return false;
            }
        }

        if ( Array.Exists( tests, test => test.Kind == TestKind.Type && !test.IsTrue && types.Exists( ((Type) test.Value).IsAssignableFrom ) ) )
            return false;

        if ( Array.Find( tests, test => test.Kind == TestKind.Value && test.IsTrue ) is { } only )
            return Array.TrueForAll( tests, test => test.Holds( only.Value ) );

        return types.Find( type => type.IsValueType ) is not { } type || HasNumber( place, type, tests );
    }

    private static bool HasNumber( Place place, Type type, Test[] tests )
    {
        var code = Type.GetTypeCode( type );

        if ( code is < TypeCode.Boolean or > TypeCode.Decimal )
            return true;

        // Every whole number is a decimal, and so are an enum, a char and a bool

        var isWhole = code < TypeCode.Single;
        var isFloating = code is TypeCode.Single or TypeCode.Double;

        if ( isFloating && Array.TrueForAll( tests, test => test.Holds( code == TypeCode.Double ? double.NaN : float.NaN ) ) )
            return true;

        IComparable low = isFloating ? double.NegativeInfinity : isWhole ? Limit( "MinValue", 0 ) : decimal.MinValue;
        IComparable high = isFloating ? double.PositiveInfinity : isWhole ? Limit( "MaxValue", 1 ) : decimal.MaxValue;
        var (hasLow, hasHigh) = (true, true);

        if ( place.IsLength && isWhole )
            low = 0m;

        foreach ( var test in tests.Where( test => test.Kind == TestKind.Range && test.Value.GetType() == type ) )
        {
            if ( IsNaN( test.Value ) )
            {
                if ( test.IsTrue )
                    return false;

                continue;
            }

            var limit = Number( test.Value );
            var isLow = (test.Operator is ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual) == test.IsTrue;
            var isIncluded = (test.Operator is ExpressionType.GreaterThanOrEqual or ExpressionType.LessThanOrEqual) == test.IsTrue;

            if ( isWhole && !isIncluded )
                (limit, isIncluded) = ((decimal) limit + (isLow ? 1 : -1), true);

            if ( isLow && (limit.CompareTo( low ), isIncluded) is ( > 0, _ ) or (0, false ) )
                (low, hasLow) = (limit, isIncluded);
            else if ( !isLow && (limit.CompareTo( high ), isIncluded) is ( < 0, _ ) or (0, false ) )
                (high, hasHigh) = (limit, isIncluded);
        }

        if ( low.CompareTo( high ) > 0 )
            return false;

        var others = tests
            .Where( test => test.Kind == TestKind.Value && !test.IsTrue && test.Value.GetType() == type && !IsNaN( test.Value ) )
            .Select( test => Number( test.Value ) )
            .Where( number => number.CompareTo( low ) >= 0 && number.CompareTo( high ) <= 0 )
            .Distinct()
            .Count();

        if ( isWhole )
            return (decimal) high - (decimal) low + 1 > others;

        // Between two different numbers there is another one

        return low.CompareTo( high ) < 0 || hasLow && hasHigh && others == 0;

        IComparable Number( object value ) => isFloating ? System.Convert.ToDouble( value ) : value is char character ? (decimal) character : System.Convert.ToDecimal( value );

        IComparable Limit( string name, int ofBool ) => type == typeof( bool )
            ? (decimal) ofBool
            : Number( (type.IsEnum ? Enum.GetUnderlyingType( type ) : type).GetField( name )!.GetValue( null ) );
    }

    // Whether one value can have both types. A string[] is also an object[] and an IList<object>, and a
    // delegate can be of two types that do not convert to each other.

    private static bool MayOverlap( Type first, Type second ) => CanBe( first, second ) ||
        first.IsArray && (second.IsArray || second.IsInterface) || second.IsArray && first.IsInterface ||
        typeof( Delegate ).IsAssignableFrom( first ) && typeof( Delegate ).IsAssignableFrom( second );

    /// <summary>
    /// The result of a calculation with constants, or null when it has something else.
    /// </summary>
    internal static object ResultOfConstant( Expression value ) => IsConstant( value ) ? Evaluate( value ) : null;

    private static object Evaluate( Expression constant )
    {
        if ( constant is ConstantExpression { Value: var value } )
            return value;

        // A const variable has the value that it was declared with

        if ( new ConstantValues().Visit( constant ) is var known && !IsConstant( known ) )
            return null;

        return Lambda<Func<object>>( Convert( known, typeof( object ) ) ).Compile( preferInterpretation: true )();
    }

    private sealed class ConstantValues : DeepVisitor
    {
        protected override Expression VisitParameter( ParameterExpression node ) =>
            Constants.TryGetValue( node, out var value ) ? Visit( (Expression) value ) : node;
    }
}
