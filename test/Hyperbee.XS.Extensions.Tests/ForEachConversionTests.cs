using System.Linq.Expressions;
using Hyperbee.Expressions;
using Hyperbee.Expressions.Compiler;
using Hyperbee.Xs.Extensions;
using Hyperbee.XS.Core.Writer;
using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Extensions.Tests;

// The parser converts the items itself, before ForEachExpression sees them. A host can make
// the expression with an element of another type, and then it converts them.

[TestClass]
public class ForEachConversionTests
{
    private static readonly XsParser Xs = new( TestInitializer.XsConfig );
    private static readonly XsVisitorConfig WriterConfig = new( "  ", [.. XsExtensions.Extensions().OfType<IXsWriter>()] );

    [TestMethod]
    public void Int_FromUIntArray() => AssertItems( new uint[] { 1, 4000000000 }, 1, unchecked((int) 4000000000) );

    [TestMethod]
    public void Int_FromUIntList() => AssertItems( new List<uint> { 1, 4000000000 }, 1, unchecked((int) 4000000000) );

    [TestMethod]
    public void UInt_FromIntArray() => AssertItems( new[] { 1, -1 }, 1u, uint.MaxValue );

    [TestMethod]
    public void Byte_FromSByteArray() => AssertItems( new sbyte[] { 1, -1 }, (byte) 1, byte.MaxValue );

    [TestMethod]
    public void Long_FromIntArray() => AssertItems( new[] { 1, -1 }, 1L, -1L );

    [TestMethod]
    public void Int_FromLongArray() => AssertItems( new[] { 1L, 5000000000L }, 1, unchecked((int) 5000000000L) );

    [TestMethod]
    public void Double_FromIntArray() => AssertItems( new[] { 1, 2 }, 1d, 2d );

    [TestMethod]
    public void Int_FromEnumArray() => AssertItems( new[] { DayOfWeek.Monday, DayOfWeek.Friday }, 1, 5 );

    [TestMethod]
    public void Enum_FromIntArray() => AssertItems( new[] { 1, 5 }, DayOfWeek.Monday, DayOfWeek.Friday );

    [TestMethod]
    public void NullableInt_FromIntArray() => AssertItems( new[] { 1, 2 }, (int?) 1, (int?) 2 );

    [TestMethod]
    public void Int_FromNullableIntArray() => AssertItems( new int?[] { 1, 2 }, 1, 2 );

    [TestMethod]
    public void Object_FromUIntArray() => AssertItems<object>( new uint[] { 1, 2 }, 1u, 2u );

    [TestMethod]
    public void Int_FromObjectArray() => AssertItems( new object[] { 1, 2 }, 1, 2 );

    [TestMethod]
    public void Int_FromArrayList() => AssertItems( new System.Collections.ArrayList { 1, 2 }, 1, 2 );

    private static void AssertItems<T>( object collection, params T[] expected )
    {
        var source = Parameter( collection.GetType(), "source" );
        var list = Variable( typeof( List<T> ), "list" );
        var item = Variable( typeof( T ), "item" );

        var tree = Block(
            [list],
            Assign( list, New( typeof( List<T> ) ) ),
            ExpressionExtensions.ForEach( source, item, Call( list, "Add", null, item ) ),
            list
        );

        var type = typeof( Func<,> ).MakeGenericType( collection.GetType(), typeof( List<T> ) );

        // ToXS() writes "foreach ( int item in source )", which the parser reads back

        var text = Lambda( type, tree, source ).ToXS( WriterConfig );
        var lambdas = new[] { Lambda( type, tree, source ), (LambdaExpression) Xs.Parse( text ) };

        foreach ( var lambda in lambdas )
            foreach ( var run in new[] { HyperbeeCompiler.Compile( lambda ), lambda.Compile(), lambda.Compile( preferInterpretation: true ) } )
                CollectionAssert.AreEqual( expected, (List<T>) run.DynamicInvoke( collection ), text );
    }
}
