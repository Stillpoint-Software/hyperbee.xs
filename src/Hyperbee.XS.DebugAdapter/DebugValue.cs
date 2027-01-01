using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Hyperbee.XS.Core;

namespace Hyperbee.XS.DebugAdapter;

/// <summary>
/// A variable, a member or an item, as the debugger shows it.
/// </summary>
/// <param name="Name">The name, or the index in brackets.</param>
/// <param name="Type">The type that a new value must have.</param>
/// <param name="Read">Reads the value. It can throw, as a property can.</param>
/// <param name="Write">Changes the value, or null when it can't be changed.</param>
internal sealed record DebugItem( string Name, Type Type, Func<object> Read, Action<object> Write = null )
{
    /// <summary>
    /// What a script writes to read the value, or null when it can't.
    /// </summary>
    public string Expression { get; init; }

    /// <summary>
    /// Code that reads the value, or null. It is never run: it knows the names of a tuple, which its type does not.
    /// </summary>
    public Expression Source { get; init; }

    /// <summary>
    /// Whether reading runs code, which can take any time.
    /// </summary>
    public bool RunsCode { get; init; }
}

/// <summary>
/// Something that has items to show below it.
/// </summary>
internal interface IDebugContainer
{
    /// <summary>
    /// The number of items with an index, which a client asks for in parts.
    /// </summary>
    int IndexedCount { get; }

    IEnumerable<DebugItem> Named();
    IEnumerable<DebugItem> Indexed( int start, int count );
}

/// <summary>
/// The members and the items of an object.
/// </summary>
/// <param name="target">The object.</param>
/// <param name="expression">What a script writes to read the object, or null when it can't.</param>
/// <param name="source">Code that reads the object as the type that it has, or null.</param>
internal sealed class ObjectContainer( object target, string expression, Expression source ) : IDebugContainer
{
    public int IndexedCount { get; } = DebugValue.CountItems( target ) ?? 0;

    public IEnumerable<DebugItem> Named()
    {
        // A collection shows its items. Its members only repeat what they say.
        if ( DebugValue.CountItems( target ) != null )
            yield break;

        if ( DebugValue.IsTuple( target ) )
        {
            foreach ( var item in TupleItems( (ITuple) target ) )
                yield return item;

            yield break;
        }

        var type = target.GetType();

        // A struct in an object is a copy, and a change to it would be lost
        var canWrite = !type.IsValueType;

        foreach ( var property in type.GetProperties( BindingFlags.Public | BindingFlags.Instance ) )
        {
            if ( !property.CanRead || property.GetMethod is not { IsPublic: true } || property.GetIndexParameters().Length > 0 || !CanShow( property.PropertyType ) )
                continue;

            // It would wait for the task, which is one that a library defines
            if ( target is Task { IsCompletedSuccessfully: false } && property.Name == "Result" )
                continue;

            yield return new DebugItem(
                property.Name,
                property.PropertyType,
                () => property.GetValue( target ),
                canWrite && property.SetMethod is { IsPublic: true } setter && !IsInitOnly( setter ) ? value => property.SetValue( target, value ) : null )
            { RunsCode = true, Expression = Member( property.Name ), Source = source == null ? null : Expression.Property( source, property ) };
        }

        foreach ( var field in type.GetFields( BindingFlags.Public | BindingFlags.Instance ) )
        {
            if ( CanShow( field.FieldType ) )
                yield return new DebugItem( field.Name, field.FieldType, () => field.GetValue( target ), canWrite && !field.IsInitOnly ? value => field.SetValue( target, value ) : null ) { Expression = Member( field.Name ), Source = source == null ? null : Expression.Field( source, field ) };
        }

        static bool CanShow( Type type ) => !type.IsByRefLike && !type.IsPointer && !type.IsByRef && !type.IsFunctionPointer;

        static bool IsInitOnly( MethodInfo setter ) =>
            setter.ReturnParameter.GetRequiredCustomModifiers().Any( modifier => modifier.FullName == "System.Runtime.CompilerServices.IsExternalInit" );
    }

    private string Member( string name ) => expression == null ? null : $"{expression}.{name}";

    // A tuple is a copy, as any struct in an object

    private IEnumerable<DebugItem> TupleItems( ITuple tuple )
    {
        var types = DebugValue.TypesOfTuple( target.GetType() );
        var values = source?.GetTupleValues();

        for ( var i = 0; i < tuple.Length; i++ )
        {
            var index = i;
            var name = values?[i].Name ?? $"Item{i + 1}";

            yield return new DebugItem( name, types[i], () => tuple[index] ) { Expression = Member( name ), Source = values?[i].Value };
        }
    }

    public IEnumerable<DebugItem> Indexed( int start, int count )
    {
        switch ( target )
        {
            case Array { Rank: 1 } array:
                return Range( array.Length ).Select( index => new DebugItem( $"[{index}]", array.GetType().GetElementType(), () => array.GetValue( index ), value => array.SetValue( value, index ) ) { Expression = Item( index ), Source = Element( index ) } );

            case Array array:
                return Range( array.Length ).Select( index =>
                {
                    var place = PlaceOf( array, index );
                    return new DebugItem( $"[{string.Join( ", ", place )}]", array.GetType().GetElementType(), () => array.GetValue( place ), value => array.SetValue( value, place ) ) { Expression = Item( string.Join( ", ", place ) ), Source = Element( place ) };
                } );

            case IDictionary dictionary:
                var valueType = DebugValue.ArgumentOf( target.GetType(), typeof( IDictionary<,> ), 1 ) ?? typeof( object );

                return dictionary.Keys.Cast<object>().Skip( start ).Take( count ).ToArray().Select( key =>
                    new DebugItem( $"[{DebugValue.Describe( key )}]", valueType, () => dictionary[key], dictionary.IsReadOnly ? null : value => dictionary[key] = value ) { Expression = key is int or string ? Item( DebugValue.Describe( key, isComplete: true ) ) : null, Source = Indexer( key ) } );

            case IList list:
                var itemType = DebugValue.ArgumentOf( target.GetType(), typeof( IList<> ), 0 ) ?? typeof( object );

                return Range( list.Count ).Select( index => new DebugItem( $"[{index}]", itemType, () => list[index], list.IsReadOnly ? null : value => list[index] = value ) { Expression = Item( index ), Source = Indexer( index ) } );

            default:
                var first = FirstItem();

                return ((IEnumerable) target).Cast<object>().Skip( start ).Take( count ).ToArray()
                    .Select( ( item, index ) => new DebugItem( $"[{start + index}]", item?.GetType() ?? typeof( object ), () => item ) { Source = first?.Type == item?.GetType() ? first : null } );
        }

        string Item( object index ) => expression == null ? null : $"{expression}[{index}]";

        Expression Element( params int[] place ) => source == null ? null : Expression.ArrayAccess( source, place.Select( index => Expression.Constant( index ) ) );

        Expression Indexer( object key ) => source?.Type.GetProperty( "Item", [key.GetType()] ) is { } property ? Expression.Property( source, property, Expression.Constant( key ) ) : null;

        // Without an index, any item says what the names of all of them are

        Expression FirstItem() => source != null && DebugValue.ArgumentOf( source.Type, typeof( IEnumerable<> ), 0 ) is { } item ? Expression.Call( typeof( Enumerable ), nameof( Enumerable.First ), [item], source ) : null;

        IEnumerable<int> Range( int length ) => Enumerable.Range( start, Math.Max( 0, Math.Min( count, length - start ) ) );
    }

    private static int[] PlaceOf( Array array, int index )
    {
        var place = new int[array.Rank];

        for ( var i = array.Rank - 1; i >= 0; i-- )
        {
            place[i] = array.GetLowerBound( i ) + (index % array.GetLength( i ));
            index /= array.GetLength( i );
        }

        return place;
    }
}

/// <summary>
/// Shows values as text.
/// </summary>
internal static class DebugValue
{
    private const int MaxLength = 1000;

    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof( bool )] = "bool",
        [typeof( byte )] = "byte",
        [typeof( sbyte )] = "sbyte",
        [typeof( char )] = "char",
        [typeof( short )] = "short",
        [typeof( ushort )] = "ushort",
        [typeof( int )] = "int",
        [typeof( uint )] = "uint",
        [typeof( long )] = "long",
        [typeof( ulong )] = "ulong",
        [typeof( float )] = "float",
        [typeof( double )] = "double",
        [typeof( decimal )] = "decimal",
        [typeof( nint )] = "nint",
        [typeof( nuint )] = "nuint",
        [typeof( string )] = "string",
        [typeof( object )] = "object",
        [typeof( void )] = "void"
    };

    /// <param name="value">The value.</param>
    /// <param name="isComplete">Whether a long text is shown in full.</param>
    public static string Describe( object value, bool isComplete = false )
    {
        var text = value switch
        {
            null => "null",
            string s => $"\"{Escape( s )}\"",
            '\'' => @"'\''",
            char c => $"'{(c == '"' ? "\"" : Escape( c.ToString() ))}'",
            bool b => b ? "true" : "false",
            Type type => TypeName( type ),
            Delegate => TypeName( value.GetType() ),
            _ when IsTuple( value ) => $"({string.Join( ", ", ItemsOf( (ITuple) value ).Select( item => Describe( item ) ) )})",
            _ when IsAnonymous( value.GetType() ) => DescribeAnonymous( value ),
            Array array => $"{TypeName( array.GetType().GetElementType() )}[{string.Join( ", ", Enumerable.Range( 0, array.Rank ).Select( array.GetLength ) )}]",
            _ when CountItems( value ) is { } count => $"{TypeName( value.GetType() )} (Count = {count})",
            _ when TaskValue.Of( value ) is { } task => DescribeTask( task, value.GetType() ),
            _ when TaskValue.ItemOfBlock( value.GetType() ) != null => "{enumerable block}",
            Exception exception => $"{{{TypeName( value.GetType() )}: {exception.Message}}}", // its text has the calls inside .NET
            IFormattable formattable => formattable.ToString( null, CultureInfo.InvariantCulture ),
            _ when HasText( value.GetType() ) => $"{{{value}}}",
            _ => $"{{{TypeName( value.GetType() )}}}"
        };

        return isComplete || text.Length <= MaxLength ? text : $"{text[..MaxLength]}...";
    }

    // The text of any other result could run code of the script

    private static string DescribeTask( TaskValue task, Type type ) =>
        task.ReadResult?.Invoke() is { } result && IsText( result )
            ? $"{TypeName( type )} ({task.Status}, Result = {Describe( result )})"
            : $"{TypeName( type )} ({task.Status})";

    /// <summary>
    /// The name of a type, as a script writes it.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="source">Code that gives a value of the type, for the names of a tuple, or null.</param>
    public static string TypeName( Type type, Expression source = null )
    {
        if ( Keywords.TryGetValue( type, out var keyword ) )
            return keyword;

        if ( type.IsArray )
            return $"{TypeName( type.GetElementType() )}[{new string( ',', type.GetArrayRank() - 1 )}]";

        if ( Nullable.GetUnderlyingType( type ) is { } underlying )
            return $"{TypeName( underlying, ValueOf( source ) )}?";

        if ( IsTuple( type ) )
            return TupleName( type, source );

        if ( IsAnonymous( type ) )
            return type.GetProperties() is { Length: > 0 } properties ? $"<anonymous type: {string.Join( ", ", properties.Select( property => $"{TypeName( property.PropertyType )} {property.Name}" ) )}>" : "<anonymous type>";

        if ( TaskValue.ItemOfBlock( type ) is { } item )
            return $"IEnumerable<{TypeName( item )}>";

        type = TaskValue.TypeOf( type );

        if ( !type.IsGenericType )
            return type.Name;

        var tick = type.Name.IndexOf( '`' );

        if ( tick < 0 )
            return type.Name;

        var arguments = type.GetGenericArguments().Select( argument => TypeName( argument ) ).ToArray();

        // XS makes a type for a function with a "ref", with what each part is in its name: Function|ref|=>`2

        return type.Name.StartsWith( "Function|", StringComparison.Ordinal ) && type.Name[..tick].Split( '|' )[1..] is var parts && parts.Length == arguments.Length
            ? $"<function: {string.Join( ", ", parts.Zip( arguments, ( part, argument ) => $"{part} {argument}".TrimStart() ) ).Replace( ", =>", " =>" )}>"
            : $"{type.Name[..tick]}<{string.Join( ", ", arguments )}>";
    }

    // Tuples and anonymous types

    public static bool IsTuple( object value ) => value != null && IsTuple( value.GetType() );

    private static bool IsTuple( Type type ) =>
        type.IsValueType && type.IsGenericType && typeof( ITuple ).IsAssignableFrom( type ) && type.GetGenericArguments().Length > 1;

    /// <summary>
    /// The types of the values. A long tuple keeps those after the seventh in another tuple.
    /// </summary>
    public static Type[] TypesOfTuple( Type type )
    {
        var types = type.GetGenericArguments();
        return types.Length == 8 ? [.. types[..7], .. TypesOfTuple( types[7] )] : types;
    }

    private static string TupleName( Type type, Expression source )
    {
        var values = source?.Type == type ? source.GetTupleValues() : null;

        return $"({string.Join( ", ", TypesOfTuple( type ).Select( ( item, i ) => $"{TypeName( item, values?[i].Value )} {values?[i].Name}".TrimEnd() ) )})";
    }

    private static IEnumerable<object> ItemsOf( ITuple tuple ) => Enumerable.Range( 0, tuple.Length ).Select( index => tuple[index] );

    private static bool IsAnonymous( Type type ) => type.Namespace == null && type.Name.Contains( "AnonymousType" );

    private static string DescribeAnonymous( object value ) =>
        value.GetType().GetProperties() is { Length: > 0 } properties
            ? $"{{ {string.Join( ", ", properties.Select( property => $"{property.Name} = {Describe( property.GetValue( value ) )}" ) )} }}"
            : "{ }";

    /// <summary>
    /// Code that reads the value of a type that can be null, such as <c>int?</c>.
    /// </summary>
    public static Expression ValueOf( Expression source ) =>
        source != null && Nullable.GetUnderlyingType( source.Type ) != null ? Expression.Property( source, "Value" ) : null;

    /// <summary>
    /// What a value shows below it, or null for one that is complete as text.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="expression">What a script writes to read the value, or null when it can't.</param>
    /// <param name="source">Code that reads the value as the type that it has, or null.</param>
    public static IDebugContainer ContainerOf( object value, string expression = null, Expression source = null )
    {
        // A query is its own enumerator, and has nothing to show before the script reads it
        if ( value is null or string or Type or Delegate or IEnumerator )
            return null;

        if ( IsText( value ) )
            return null;

        if ( TaskValue.Of( value ) is { } task )
            return new TaskContainer( task, value is Task, expression, source );

        var container = new ObjectContainer( value, expression, source );

        return container.IndexedCount > 0 || container.Named().Any() ? container : null;
    }

    private static bool IsText( object value ) =>
        value.GetType() is { IsPrimitive: true } or { IsEnum: true } || value is string or decimal or DateTime or DateTimeOffset or DateOnly or TimeOnly or TimeSpan or Guid;

    /// <summary>
    /// The number of items, or null for what is no collection. Something that works out its items when they
    /// are read, such as a query, is none, because reading it can change what the script does.
    /// </summary>
    public static int? CountItems( object value )
    {
        if ( value is ICollection collection )
            return collection.Count;

        if ( value is not IEnumerable )
            return null;

        var contract = FindInterface( value.GetType(), typeof( IReadOnlyCollection<> ) ) ?? FindInterface( value.GetType(), typeof( ICollection<> ) );

        return (int?) contract?.GetProperty( "Count" )!.GetValue( value );
    }

    public static Type ArgumentOf( Type type, Type contract, int index ) => FindInterface( type, contract )?.GetGenericArguments()[index];

    private static Type FindInterface( Type type, Type contract ) =>
        type.GetInterfaces().FirstOrDefault( item => item.IsGenericType && item.GetGenericTypeDefinition() == contract );

    // Whether the type says what it is itself

    private static bool HasText( Type type )
    {
        var declaring = type.GetMethod( nameof( ToString ), Type.EmptyTypes )?.DeclaringType;
        return declaring != typeof( object ) && declaring != typeof( ValueType );
    }

    private static string Escape( string text ) => text
        .Replace( "\\", "\\\\" )
        .Replace( "\"", "\\\"" )
        .Replace( "\r", "\\r" )
        .Replace( "\n", "\\n" )
        .Replace( "\t", "\\t" )
        .Replace( "\0", "\\0" );
}
