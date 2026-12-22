using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core.Writer;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

/// <summary>
/// Compiles the C# that ToExpressionString writes, runs the tree it builds, and expects the
/// result of the original. The rebuilt tree must also write the same C#.
/// </summary>
[TestClass]
public class ExpressionStringRoundTripTests
{
    private static readonly ScriptOptions Options = ScriptOptions.Default.WithReferences(
        AppDomain.CurrentDomain.GetAssemblies()
            .Where( assembly => !assembly.IsDynamic && assembly.Location.Length > 0 )
            .Append( typeof( Enumerable ).Assembly ) );

    private static readonly ParameterExpression X = Variable( typeof( int ), "x" );
    private static readonly ParameterExpression Y = Variable( typeof( int ), "y" );

    private static XsParser Xs { get; } = new( TestInitializer.XsConfig );

    // Constants

    private static readonly object[] Values =
    [
        true, false,
        0, -1, int.MaxValue, int.MinValue,
        5L, -5L, long.MaxValue, long.MinValue,
        5U, uint.MaxValue, 5UL, ulong.MaxValue,
        (byte) 5, byte.MaxValue, (sbyte) -5, sbyte.MinValue,
        (short) -5, short.MinValue, (ushort) 5, ushort.MaxValue,
        (nint) (-5), (nuint) 5,
        1F, 1.5F, -1.5F, float.MaxValue, float.Epsilon, float.NaN, float.PositiveInfinity, float.NegativeInfinity,
        1D, 0.1D, -0.0D, 1e300, double.MaxValue, double.Epsilon, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
        5M, 12.50M, -0.001M, decimal.MaxValue, decimal.MinValue,
        'a', '\'', '"', '\\', '\n', '\0', '\u2028', '\ud83d',
        "", " ", "plain", "\"", "a \"b\" c", "\"start", "end\"", "\"\"\"", "back\\slash", "end\\", "a\nb", "a\r\nb", "\t", "\0",
        "{x}", "'", "\u2028", "\u200b", "caf\u00e9", "\ud83d\ude00", "\ud83d",
        DayOfWeek.Friday, FileAccess.Read, FileAccess.ReadWrite, BindingFlags.Public | BindingFlags.Static, (DayOfWeek) 99, (DayOfWeek) (-1),
        Keywords.@class, Big.Top, Outer.Kind.Second, Outer<int>.Kind.Second,
        typeof( int ), typeof( void ), typeof( int[] ), typeof( List<int>[] ), typeof( int[][,] ), typeof( Dictionary<string, List<int?>> ),
        typeof( Outer.Inner ), typeof( Outer<int>.Inner ), typeof( Outer<int>.Inner<string> ), typeof( List<> ), typeof( Dictionary<,> ),
        new DateTime( 2026, 12, 22 ), new DateTime( 2026, 12, 22, 10, 30, 5, DateTimeKind.Utc ), new DateTime( 5, DateTimeKind.Local ),
        new DateTimeOffset( 2026, 12, 22, 10, 30, 5, TimeSpan.FromHours( -8 ) ), new TimeSpan( 1, 2, 3 ), new TimeSpan( -5 ), TimeSpan.MinValue,
        new DateOnly( 2026, 12, 22 ), new TimeOnly( 10, 30, 5 ), new TimeOnly( 5 ),
        new Guid( "0f8fad5b-d9cb-469f-a165-70867728950e" )
    ];

    public static IEnumerable<object[]> ValueIndexes => Enumerable.Range( 0, Values.Length ).Select( index => new object[] { index } );

    [TestMethod]
    [DynamicData( nameof( ValueIndexes ) )]
    public async Task Constant_ShouldKeepItsValueAndType( int index )
    {
        var value = Values[index];
        var result = (ConstantExpression) await Rebuild( Constant( value ) );

        Assert.AreEqual( value, result.Value );
        Assert.AreEqual( value.GetType(), result.Value!.GetType() );

        if ( value is double number )
            Assert.AreEqual( double.IsNegative( number ), double.IsNegative( (double) result.Value ) );

        if ( value is decimal money )
            CollectionAssert.AreEqual( decimal.GetBits( money ), decimal.GetBits( (decimal) result.Value ) );

        if ( value is DateTime date )
            Assert.AreEqual( date.Kind, ((DateTime) result.Value).Kind );
    }

    [TestMethod]
    [DataRow( 5, typeof( object ) )]
    [DataRow( 5, typeof( int? ) )]
    [DataRow( "a", typeof( object ) )]
    [DataRow( "a", typeof( IEnumerable<char> ) )]
    [DataRow( null, typeof( object ) )]
    [DataRow( null, typeof( string ) )]
    [DataRow( null, typeof( int? ) )]
    [DataRow( null, typeof( List<int>[] ) )]
    public async Task Constant_ShouldKeepADeclaredType( object value, Type type )
    {
        var result = (ConstantExpression) await Rebuild( Constant( value, type ) );

        Assert.AreEqual( value, result.Value );
        Assert.AreEqual( type, result.Type );
    }

    // Trees

    private static readonly Dictionary<string, Expression> Trees = CreateTrees();

    private static Dictionary<string, Expression> CreateTrees()
    {
        var list = Variable( typeof( List<int> ), "list" );
        var sample = Variable( typeof( Sample ), "sample" );
        var array = Variable( typeof( int[] ), "array" );
        var text = Variable( typeof( string ), "text" );
        var error = Variable( typeof( InvalidOperationException ), "error" );
        var end = Label( "end" );
        var again = Label( "again" );
        var number = Label( typeof( int ), "number" );
        var box = Variable( typeof( Wrapped ), "box" );
        var reference = Parameter( typeof( int ).MakeByRefType(), "reference" );

        Expression Fail( Type type ) => Throw( New( typeof( InvalidOperationException ) ), type );
        Expression Set( ParameterExpression variable, object value ) => Assign( variable, Constant( value, variable.Type ) );
        MethodInfo Own( string name ) => typeof( Sample ).GetMethod( name, BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance );

        return new()
        {
            // Blocks
            ["block with a type"] = Block( typeof( object ), Constant( "a" ) ),
            ["block that discards"] = Block( [X], Block( typeof( void ), Set( X, 5 ) ), X ),
            ["block with variables and a type"] = Block( typeof( object ), [text], Set( text, "a" ), text ),
            ["variables of the same name"] = Block( [X], Set( X, 1 ), Block( [Variable( typeof( int ), "x" )], Constant( 2 ) ), X ),
            ["shadowed variable"] = Shadowed(),
            ["variable with no name"] = Unnamed( typeof( int ), 5 ),
            ["array variable with no name"] = Unnamed( typeof( int[] ), null ),
            ["generic variable with no name"] = Unnamed( typeof( List<int> ), null ),
            ["variable named as a keyword"] = Named( "class" ),
            ["variable named as the result"] = Named( "expression" ),
            ["variable named Expression"] = Named( "Expression" ),
            ["variable named Type"] = Named( "Type" ),
            ["variable with a name C# does not allow"] = Named( "<a>1 b" ),
            ["variable named as a number"] = Named( "1" ),
            ["variable named as a label"] = Block( [Variable( typeof( int ), "end" )], Goto( end ), Label( end ), Constant( 1 ) ),

            // Jumps
            ["goto"] = Block( [X], Goto( end ), Set( X, 5 ), Label( end ), X ),
            ["goto with a type"] = Condition( Constant( true ), Constant( 1 ), Block( Goto( end, typeof( int ) ), Label( end ), Constant( 2 ) ) ),
            ["return with a value"] = Block( Return( number, Constant( 5 ) ), Label( number, Constant( 0 ) ) ),
            ["return with a value and a type"] = Block( Return( number, Constant( 5 ), typeof( string ) ), Label( number, Constant( 0 ) ) ),
            ["loop with a break"] = Block( [X], Loop( IfThenElse( LessThan( X, Constant( 5 ) ), PreIncrementAssign( X ), Break( end ) ), end ), X ),
            ["loop with both labels"] = Block( [X], Loop( Block( PreIncrementAssign( X ), IfThen( LessThan( X, Constant( 5 ) ), Continue( again ) ), Break( end ) ), end, again ), X ),
            ["loop with only a continue"] = Block( [X], Loop( Block( PreIncrementAssign( X ), IfThen( LessThan( X, Constant( 5 ) ), Continue( again ) ), Goto( end ) ), null, again ), Label( end ), X ),
            ["loop with neither"] = Block( [X], Loop( Block( PreIncrementAssign( X ), IfThen( Equal( X, Constant( 5 ) ), Goto( end ) ) ) ), Label( end ), X ),
            ["loop with a value"] = Loop( Break( number, Constant( 5 ) ), number ),

            // Exceptions
            ["try, catch"] = TryCatch( Fail( typeof( int ) ), Catch( typeof( InvalidOperationException ), Constant( 5 ) ) ),
            ["try, catch with a variable"] = TryCatch( Block( Fail( typeof( void ) ), Constant( "" ) ), Catch( error, Property( error, "Message" ) ) ),
            ["try, catch with a filter"] = TryCatch( Fail( typeof( int ) ), Catch( error, Constant( 1 ), Constant( false ) ), Catch( error, Constant( 2 ), NotEqual( Property( error, "Message" ), Constant( "" ) ) ) ),
            ["try, finally"] = Block( [X], TryFinally( Set( X, 1 ), Set( X, 5 ) ), X ),
            ["try, catch, finally"] = Block( [X], TryCatchFinally( Fail( typeof( int ) ), Set( X, 5 ), Catch( typeof( Exception ), Constant( 1 ) ) ), X ),
            ["try that discards"] = Block( [X], MakeTry( typeof( void ), Set( X, 5 ), null, null, [Catch( typeof( Exception ), Constant( "a" ) )] ), X ),
            ["try with a wider type"] = MakeTry( typeof( object ), Constant( "a" ), null, null, [Catch( typeof( Exception ), Constant( 5, typeof( object ) ) )] ),
            ["try with a wider type, finally"] = MakeTry( typeof( object ), Constant( "a" ), Empty(), null, null ),
            ["rethrow"] = TryCatch( TryCatch( Fail( typeof( int ) ), Catch( typeof( Exception ), Block( Rethrow(), Constant( 1 ) ) ) ), Catch( typeof( InvalidOperationException ), Constant( 5 ) ) ),
            ["rethrow with a type"] = TryCatch( TryCatch( Fail( typeof( int ) ), Catch( typeof( Exception ), Rethrow( typeof( int ) ) ) ), Catch( typeof( InvalidOperationException ), Constant( 5 ) ) ),

            // Switches
            ["switch"] = Switch( Constant( 2 ), Constant( "none" ), SwitchCase( Constant( "one" ), Constant( 1 ) ), SwitchCase( Constant( "two" ), Constant( 2 ), Constant( 3 ) ) ),
            ["switch on text"] = Switch( Constant( "b" ), Constant( 0 ), SwitchCase( Constant( 1 ), Constant( "a" ) ), SwitchCase( Constant( 2 ), Constant( "b" ) ) ),
            ["switch with no default"] = Block( [X], Switch( Constant( 2 ), SwitchCase( Block( typeof( void ), Set( X, 5 ) ), Constant( 2 ) ) ), X ),
            ["switch that discards"] = Block( [X], Switch( typeof( void ), Constant( 2 ), null, null, SwitchCase( Set( X, 5 ), Constant( 2 ) ), SwitchCase( Constant( "a" ), Constant( 1 ) ) ), X ),
            ["switch with a wider type"] = Switch( typeof( object ), Constant( 2 ), Constant( "none" ), null, SwitchCase( Constant( "two" ), Constant( 2 ) ) ),
            ["switch with a comparison"] = Switch( Constant( "B" ), Constant( 0 ), typeof( Sample ).GetMethod( nameof( Sample.SameText ) ), SwitchCase( Constant( 5 ), Constant( "b" ) ) ),
            ["switch with no cases"] = Switch( typeof( int ), Constant( 2 ), Constant( 5 ), null ),

            // Operators
            ["compares values"] = Equal( Constant( 1 ), Constant( 1 ) ),
            ["compares text"] = Equal( Constant( "a" ), Constant( "a" ) ),
            ["compares text, not equal"] = NotEqual( Constant( "a" ), Constant( "a" ) ),
            ["compares references"] = ReferenceEqual( New( typeof( string ).GetConstructor( [typeof( char ), typeof( int )] )!, Constant( 'a' ), Constant( 1 ) ), Constant( "a" ) ),
            ["compares references, not equal"] = ReferenceNotEqual( New( typeof( string ).GetConstructor( [typeof( char ), typeof( int )] )!, Constant( 'a' ), Constant( 1 ) ), Constant( "a" ) ),
            ["compares with null"] = Equal( Constant( "a" ), Constant( null, typeof( string ) ) ),
            ["compares decimals"] = LessThan( Constant( 1M ), Constant( 2M ) ),
            ["compares, lifted"] = LessThan( Constant( 1, typeof( int? ) ), Constant( null, typeof( int? ) ) ),
            ["compares, lifted to null"] = LessThan( Constant( 1, typeof( int? ) ), Constant( null, typeof( int? ) ), true, null ),
            ["compares decimals, lifted to null"] = GreaterThanOrEqual( Constant( 1M, typeof( decimal? ) ), Constant( null, typeof( decimal? ) ), true, null ),
            ["adds decimals"] = Add( Constant( 1M ), Constant( 2.50M ) ),
            ["adds with a method"] = Add( Constant( "a" ), Constant( "b" ), typeof( string ).GetMethod( "Concat", [typeof( string ), typeof( string )] ) ),
            ["adds, checked"] = AddChecked( Constant( 1 ), Constant( 2 ) ),
            ["power"] = Power( Constant( 2D ), Constant( 3D ) ),
            ["coalesce"] = Coalesce( Constant( null, typeof( string ) ), Constant( "b" ) ),
            ["coalesce with a conversion"] = Coalesce( Constant( "abc" ), Constant( 0 ), Lambda( Property( text, "Length" ), text ) ),
            ["assigns an operator"] = Block( [X], Set( X, 5 ), AddAssign( X, Constant( 2 ) ), X ),
            ["assigns an operator with a conversion"] = Block( [text], Set( text, "a" ), AddAssign( text, Constant( "b" ), typeof( string ).GetMethod( "Concat", [typeof( string ), typeof( string )] ), Lambda( Call( text, "ToUpper", Type.EmptyTypes ), text ) ), text ),
            ["array index"] = ArrayIndex( NewArrayInit( typeof( int ), Constant( 1 ), Constant( 5 ) ), Constant( 1 ) ),
            ["increments"] = Block( [X], PostIncrementAssign( X ), PreDecrementAssign( X ), Increment( X ) ),
            ["negates a decimal"] = Negate( Constant( 5M ) ),
            ["not"] = Not( Constant( true ) ),
            ["array length"] = ArrayLength( NewArrayInit( typeof( int ), Constant( 1 ) ) ),
            ["type is"] = TypeIs( Constant( "a" ), typeof( object ) ),
            ["type equal"] = TypeEqual( Constant( "a" ), typeof( object ) ),
            ["condition"] = Condition( Constant( true ), Constant( "a" ), Constant( 5, typeof( object ) ), typeof( object ) ),

            // Conversions
            ["converts"] = Convert( Constant( 5 ), typeof( long ) ),
            ["converts, checked"] = ConvertChecked( Constant( 5 ), typeof( byte ) ),
            ["converts to a decimal"] = Convert( Constant( 5 ), typeof( decimal ) ),
            ["converts from a decimal"] = Convert( Constant( 5.9M ), typeof( long ) ),
            ["converts with a method"] = Convert( Constant( "5" ), typeof( int ), typeof( int ).GetMethod( "Parse", [typeof( string )] ) ),
            ["converts with an operator that shares its parameters"] = Convert( Constant( 5M, typeof( object ) ), typeof( decimal ) ),
            ["converts with an explicit operator"] = Convert( Constant( 5 ), typeof( decimal ), typeof( decimal ).GetMethod( "op_Implicit", [typeof( int )] ) ),
            ["converts with one of many operators"] = Convert( Constant( 5.9M ), typeof( short ), typeof( decimal ).GetMethods().Single( method => method.Name == "op_Explicit" && method.ReturnType == typeof( short ) ) ),
            ["as"] = TypeAs( Constant( "a", typeof( object ) ), typeof( string ) ),
            ["unbox"] = Unbox( Constant( 5, typeof( object ) ), typeof( int ) ),

            // Members and calls
            ["property"] = Property( Constant( "abc" ), "Length" ),
            ["static field"] = Field( null, typeof( int ), "MaxValue" ),
            ["static property"] = Property( null, typeof( Sample ), nameof( Sample.Shared ) ),
            ["private field"] = Field( New( typeof( Sample ) ), "_hidden" ),
            ["private static field"] = Field( null, typeof( Sample ).GetField( "SharedHidden", BindingFlags.NonPublic | BindingFlags.Static )! ),
            ["private property"] = Property( New( typeof( Sample ) ), typeof( Sample ).GetProperty( "Hidden", BindingFlags.NonPublic | BindingFlags.Instance )! ),
            ["call"] = Call( Constant( "abc" ), "Substring", null, Constant( 1 ) ),
            ["static call"] = Call( typeof( Math ), "Max", null, Constant( 1 ), Constant( 5 ) ),
            ["private call"] = Call( New( typeof( Sample ) ), Own( "Secret" ) ),
            ["private static call"] = Call( Own( "SharedSecret" ), Constant( 4 ) ),
            ["private generic call"] = Call( Own( "GenericSecret" ).MakeGenericMethod( typeof( int ) ), Constant( 5 ) ),
            ["generic call"] = Call( typeof( Enumerable ), "Count", [typeof( int )], NewArrayInit( typeof( int ), Constant( 1 ), Constant( 2 ) ) ),
            ["generic call with overloads"] = Call( typeof( Enumerable ), "Count", [typeof( int )], NewArrayInit( typeof( int ), Constant( 1 ), Constant( 2 ) ), Lambda<Func<int, bool>>( Equal( X, Constant( 2 ) ), X ) ),
            ["generic call on an instance"] = Call( New( typeof( Sample ) ), nameof( Sample.Echo ), [typeof( string )], Constant( "a" ) ),
            ["generic call with an array"] = Call( typeof( Array ), "IndexOf", [typeof( int )], NewArrayInit( typeof( int ), Constant( 1 ), Constant( 2 ) ), Constant( 2 ) ),
            ["call with a reference"] = Block( [X], Call( typeof( int ), "TryParse", null, Constant( "5" ), X ), X ),
            ["call on a generic type"] = Call( New( typeof( List<int> ) ), "Contains", null, Constant( 1 ) ),
            ["call on a nested type"] = Call( typeof( Outer<int>.Inner<string> ), "Name", null ),

            // Creation
            ["new"] = New( typeof( DateTime ).GetConstructor( [typeof( int ), typeof( int ), typeof( int )] )!, Constant( 2026 ), Constant( 12 ), Constant( 22 ) ),
            ["new struct with no constructor"] = New( typeof( int ) ),
            ["new with a private constructor"] = Field( New( typeof( Sample ).GetConstructor( BindingFlags.NonPublic | BindingFlags.Instance, null, [typeof( int )], null )!, Constant( 5 ) ), "Value" ),
            ["array with a size"] = NewArrayBounds( typeof( int ), Constant( 3 ) ),
            ["array with two sizes"] = ArrayAccess( NewArrayBounds( typeof( int ), Constant( 3 ), Constant( 2 ) ), Constant( 1 ), Constant( 1 ) ),
            ["array of arrays"] = NewArrayBounds( typeof( int[] ), Constant( 3 ) ),
            ["array of generics"] = NewArrayInit( typeof( List<int> ), Constant( null, typeof( List<int> ) ) ),
            ["array element"] = Block( [array], Assign( array, NewArrayBounds( typeof( int ), Constant( 2 ) ) ), Assign( ArrayAccess( array, Constant( 1 ) ), Constant( 5 ) ), array ),
            ["indexer"] = MakeIndex( New( typeof( Sample ) ), typeof( Sample ).GetProperty( "Item", [typeof( int ), typeof( string )] ), [Constant( 1 ), Call( Constant( "a" ), "Trim", null )] ),
            ["list"] = ListInit( New( typeof( List<int> ) ), Constant( 1 ), Constant( 2 ) ),
            ["members"] = Block( [sample], Assign( sample, MemberInit( New( typeof( Sample ) ),
                Bind( typeof( Sample ).GetField( "Value" )!, Constant( 5 ) ),
                MemberBind( typeof( Sample ).GetProperty( "Child" )!, Bind( typeof( Child ).GetProperty( "Name" )!, Constant( "a" ) ) ),
                ListBind( typeof( Sample ).GetProperty( "Items" )!, ElementInit( typeof( List<int> ).GetMethod( "Add" )!, Constant( 7 ) ) ) ) ), Call( sample, "Describe", null ) ),
            ["default"] = Default( typeof( int? ) ),
            ["default of void"] = Block( Empty(), Constant( 1 ) ),

            // Lambdas
            ["lambda"] = Invoke( Lambda( Add( X, Y ), X, Y ), Constant( 1 ), Constant( 2 ) ),
            ["lambda with no parameters"] = Invoke( Lambda( Constant( 5 ) ) ),
            ["lambda that discards"] = Block( [X], Invoke( Lambda<Action>( Set( X, 5 ) ) ), X ),
            ["lambda with its own delegate"] = Invoke( Lambda<Predicate<int>>( Equal( X, Constant( 5 ) ), X ), Constant( 5 ) ),
            ["lambda with a wider result"] = Invoke( Lambda<Func<object>>( Constant( "a" ) ) ),
            ["lambda with a name"] = Invoke( Lambda( Constant( 5 ), "five", [] ) ),
            ["lambda with a tail call"] = Invoke( Lambda<Func<int, int>>( X, true, X ), Constant( 5 ) ),
            ["lambda with a reference"] = Block( [Y], Invoke( Lambda<ByReference>( Assign( reference, Constant( 5 ) ), reference ), Y ), Y ),
            ["quote"] = Call( typeof( Sample ), nameof( Sample.BodyOf ), null, Quote( Lambda<Func<int>>( Constant( 5 ) ) ) ),

            // The rest
            ["runtime variables"] = Block( [X, Y], Property( RuntimeVariables( X, Y ), "Count" ) ),
            ["debug info"] = Block( DebugInfo( SymbolDocument( "C:\\a.xs" ), 1, 2, 3, 4 ), ClearDebugInfo( SymbolDocument( "C:\\a.xs" ) ), Constant( 5 ) ),
            ["struct member"] = Block( [box], Assign( Field( box, "Value" ), Constant( 5 ) ), Field( box, "Value" ) ),
            ["list variable"] = Block( [list], Assign( list, New( typeof( List<int> ) ) ), Call( list, "Add", null, Constant( 5 ) ), list )
        };

        static Expression Named( string name )
        {
            var variable = Variable( typeof( int ), name );
            return Block( [variable], Assign( variable, Constant( 5 ) ), variable );
        }

        static Expression Unnamed( Type type, object value )
        {
            var variable = Variable( type );
            return Block( [variable], Assign( variable, Constant( value, type ) ), variable );
        }

        static Expression Shadowed()
        {
            var outer = Variable( typeof( int ), "x" );
            var inner = Variable( typeof( int ), "x" );

            return Block( [outer], Assign( outer, Constant( 1 ) ), Block( [inner], Assign( inner, Constant( 2 ) ), Add( Multiply( inner, Constant( 10 ) ), outer ) ) );
        }
    }

    public static IEnumerable<object[]> TreeNames => Trees.Keys.Select( name => new object[] { name } );

    [TestMethod]
    [DynamicData( nameof( TreeNames ) )]
    public async Task Tree_ShouldGiveTheSameResult( string name )
    {
        var tree = Trees[name];
        var result = await Rebuild( tree );

        Assert.AreEqual( tree.Type, result.Type );
        Assert.AreEqual( Run( tree ), Run( result ) );
    }

    [TestMethod]
    public async Task Tree_ShouldCompile_WithNoPrefix()
    {
        // With "using static", a variable must not hide the method that builds a constant.
        var variable = Variable( typeof( int ), "Constant" );
        var tree = Block( [variable], Assign( variable, Constant( 5 ) ), variable );

        var code = tree.ToExpressionString( new ExpressionVisitorConfig( Prefix: "" ) );
        var end = code.IndexOf( "\n\n", StringComparison.Ordinal );
        end = end < 0 ? code.IndexOf( "\r\n\r\n", StringComparison.Ordinal ) : end;

        code = $"{code[..end]}\nusing static System.Linq.Expressions.Expression;\n{code[end..]}\nreturn (Expression) expression;";

        Assert.AreEqual( "5", Run( await CSharpScript.EvaluateAsync<Expression>( code, Options ) ) );
    }

    // Scripts

    [TestMethod]
    [DataRow( "5L;" )]
    [DataRow( "1.5F;" )]
    [DataRow( "1.5D;" )]
    [DataRow( "12.50M;" )]
    [DataRow( "'a';" )]
    [DataRow( "\"a \\\"b\\\"\";" )]
    [DataRow( "int.MaxValue;" )]
    [DataRow( "DayOfWeek.Friday;" )]
    [DataRow( "3 as DayOfWeek;" )]
    [DataRow( "new int[3];" )]
    [DataRow( "\"a\" == \"b\";" )]
    [DataRow( "var x = 0; loop { x++; if ( x < 5 ) { continue; } break; } x;" )]
    [DataRow( "var x = 0; try { try { throw new Exception( \"a\" ); } catch ( Exception e ) { throw; } } catch ( Exception e ) { x = 5; } x;" )]
    [DataRow( "var x = 1; { var x = 2; x = 3; } x;" )]
    [DataRow( "var x = 1; if ( x == 1 ) { x = 5; } x;" )]
    public async Task Script_ShouldGiveTheSameResult( string script )
    {
        var tree = Xs.Parse( script );

        Assert.AreEqual( Run( tree ), Run( await Rebuild( tree ) ) );
    }

    private static async Task<Expression> Rebuild( Expression tree )
    {
        var code = tree.ToExpressionString();

        try
        {
            var result = await CSharpScript.EvaluateAsync<Expression>( $"{code}\nreturn (Expression) expression;", Options );

            Assert.AreEqual( code, result.ToExpressionString(), "The rebuilt tree writes other code." );

            return result;
        }
        catch ( CompilationErrorException exception )
        {
            throw new AssertFailedException( $"Does not compile: {exception.Message}\n{code}" );
        }
    }

    private static string Run( Expression tree )
    {
        return Text( Lambda( tree ).Compile().DynamicInvoke() );

        static string Text( object value ) => value switch
        {
            null => "null",
            string text => text,
            IEnumerable items => $"[{string.Join( ",", items.Cast<object>().Select( Text ) )}]",
            int number => number.ToString(),
            _ => $"{value} {value.GetType().Name}"
        };
    }

    public enum Keywords { @class = 1 }
    public enum Big : ulong { Top = ulong.MaxValue }

    public class Outer
    {
        public enum Kind { First, Second }
        public class Inner;
    }

    public class Outer<T>
    {
        public enum Kind { First, Second }
        public class Inner;

        public class Inner<TInner>
        {
            public static string Name() => $"{typeof( T ).Name} {typeof( TInner ).Name}";
        }
    }

    public struct Wrapped { public int Value; }

    public delegate void ByReference( ref int value );

    public class Child { public string Name { get; set; } }

    public class Sample
    {
        private static readonly int SharedHidden = 7;
        private readonly int _hidden = 6;

        public int Value;

        public Sample() { }
        private Sample( int value ) => Value = value;

        public static int Shared => 5;
        private int Hidden => _hidden + 2;

        public Child Child { get; } = new();
        public List<int> Items { get; } = [];

        public string this[int index] => $"{index}";
        public string this[int index, string text] => $"{index} {text}";

        public T Echo<T>( T value ) => value;
        public string Describe() => $"{Value} {Child.Name} {Items[0]}";

        public static bool SameText( string left, string right ) => string.Equals( left, right, StringComparison.OrdinalIgnoreCase );
        public static string BodyOf( Expression<Func<int>> lambda ) => lambda.Body.ToString();

        private int Secret() => _hidden;
        private static int SharedSecret( int value ) => value + SharedHidden;
        private static T GenericSecret<T>( T value ) => value;
    }
}
