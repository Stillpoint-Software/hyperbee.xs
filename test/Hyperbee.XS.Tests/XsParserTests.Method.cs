using static System.Linq.Expressions.Expression;

namespace Hyperbee.XS.Tests;

[TestClass]
public class XsParserMethodTests
{
    public static XsParser Xs { get; set; } = new( TestInitializer.XsConfig );

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithMethodCall( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = new Hyperbee.XS.Tests.TestClass(42);
            x.MethodValue();
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithMethodCallArgs( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = new Hyperbee.XS.Tests.TestClass(-1);
            x.AddNumbers(10,32);
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithGenericMethodCall( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = new Hyperbee.XS.Tests.TestClass(-1);
            x.GenericAdd<int>(10,32);
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithGenericMethodCallTypeInference( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = new Hyperbee.XS.Tests.TestClass(-1);
            x.GenericAdd(10,32);
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithMethodCallChaining( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = new Hyperbee.XS.Tests.TestClass(-1);
            x.MethodThis().AddNumbers(10,32);
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithMethodCallPropertyChaining( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = new Hyperbee.XS.Tests.TestClass(42);
            x.MethodThis().PropertyThis.MethodValue();
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithStaticMethodCallArgs( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = Hyperbee.XS.Tests.TestClass.StaticAddNumbers(10,32);
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithExtensionMethods( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            var x = new int[] {1,2,3,4,5};
            x.Select( ( int i ) => i * 10 ).Sum();
            """ );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 150, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithStaticOverloadThatHasParameterlessSibling( CompilerType compiler )
    {
        // ValueTuple.Create has a parameterless overload alongside the generic ones.
        var expression = Xs.Parse(
            """
            ValueTuple.Create( 42, 'g' );
            """ );

        var lambda = Lambda<Func<ValueTuple<int, char>>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( (42, 'g'), result );
    }

    [TestMethod]
    [DataRow( "var n = 5; n.ToString( \"D3\" );", "005" )]
    [DataRow( "var s = \"abca\"; s.Trim( 'a' );", "bc" )]
    [DataRow( "var g = new Guid( \"00000000-0000-0000-0000-000000000001\" ); g.ToString( \"N\" );", "00000000000000000000000000000001" )]
    public void Compile_ShouldSucceed_WithInstanceOverloadThatHasParameterlessSibling( string script, string expected )
    {
        // ToString() and Trim() have parameterless overloads alongside the ones called here.
        var expression = Xs.Parse( script );

        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile();
        var result = function();

        Assert.AreEqual( expected, result );
    }

    [TestMethod]
    [DataRow( "Console.Out;" )]
    [DataRow( "System.Console.Out;" )]
    [DataRow( "using System; Console.Out;" )]
    public void Compile_ShouldResolvePublicType_WhenInternalTypeSharesName( string script )
    {
        // CoreLib has an internal Internal.Console. With System.Console.dll referenced,
        // Console must resolve to the public System.Console.
        var xs = new XsParser( new XsConfig( Core.TypeResolver.Create( typeof( Console ).Assembly ) ) );

        var expression = xs.Parse( script );

        var lambda = Lambda<Func<System.IO.TextWriter>>( expression );

        var function = lambda.Compile();
        var result = function();

        Assert.AreSame( Console.Out, result );
    }

    [TestMethod]
    [DataRow( "Math.Abs( -42 );", 42 )]
    [DataRow( "System.Math.Abs( -42 );", 42 )]
    [DataRow( "Math.Max( 40, 42 );", 42 )]
    public void Compile_ShouldPreferExactOverload_WhenWideningOverloadsExist( string script, int expected )
    {
        // Math.Abs and Math.Max have int, long, float, double and decimal overloads.
        // An int argument must pick the int overload, as in C#.
        var expression = Xs.Parse( script );

        var lambda = Lambda<Func<int>>( expression );

        var function = lambda.Compile();
        var result = function();

        Assert.AreEqual( expected, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithStaticGenericMethodCall( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            Tuple.Create<int>( 42 );
            """ );

        var lambda = Lambda<Func<Tuple<int>>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result.Item1 );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithStaticGenericMethodCall_MultipleTypeArgs( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            ValueTuple.Create<int, char>( 42, 'g' );
            """ );

        var lambda = Lambda<Func<ValueTuple<int, char>>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( (42, 'g'), result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithFullyQualifiedStaticGenericMethodCall( CompilerType compiler )
    {
        var expression = Xs.Parse(
            """
            System.Tuple.Create<int, char>( 42, 'g' );
            """ );

        var lambda = Lambda<Func<Tuple<int, char>>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( 42, result.Item1 );
        Assert.AreEqual( 'g', result.Item2 );
    }

    [TestMethod]
    [DataRow( "Math.PI;", Math.PI )]
    [DataRow( "double.MaxValue;", double.MaxValue )]
    [DataRow( "var x = Math.E; x;", Math.E )]
    public void Compile_ShouldSucceed_WithStaticFieldAccess( string script, double expected )
    {
        // Math.PI, Math.E and double.MaxValue are const fields.
        var expression = Xs.Parse( script );

        var lambda = Lambda<Func<double>>( expression );

        var function = lambda.Compile();
        var result = function();

        Assert.AreEqual( expected, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithStaticPropertyAndReadOnlyFieldAccess( CompilerType compiler )
    {
        // String.Empty is a static readonly field; Environment.NewLine is a static property.
        var expression = Xs.Parse(
            """
            String.Concat( String.Empty, Environment.NewLine );
            """ );

        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( Environment.NewLine, result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithInferredGenericCallsOnDifferentTypes( CompilerType compiler )
    {
        // Two inferred calls to the same generic method with different type
        // arguments must each get their own closed method.
        var expression = Xs.Parse(
            """
            var ints = new List<int>();
            ints.Add( 1 );
            var first = ints.Select<int, int>( ( int i ) => i ).First();
            var strings = new List<string>();
            strings.Add( "x" );
            strings.Select<string, string>( ( string s ) => s ).First();
            """ );

        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( "x", result );
    }

    [TestMethod]
    [DataRow( CompilerType.Hyperbee )]
    [DataRow( CompilerType.System )]
    [DataRow( CompilerType.Interpret )]
    public void Compile_ShouldSucceed_WithGenericArgumentInferredThroughInterface( CompilerType compiler )
    {
        // First<T>( IEnumerable<T> ) called on a List<string>: T comes from
        // the IEnumerable<string> that List<string> implements.
        var expression = Xs.Parse(
            """
            var strings = new List<string>();
            strings.Add( "x" );
            strings.First();
            """ );

        var lambda = Lambda<Func<string>>( expression );

        var function = lambda.Compile( compiler );
        var result = function();

        Assert.AreEqual( "x", result );
    }

    [TestMethod]
    [DataRow( "new HostDerived().Get();", 2 )]
    [DataRow( "new HostDerived().Get( 1 );", 2 )]
    [DataRow( "new HostDerived().All( new List<int>() );", 2 )]
    [DataRow( "new HostDerived().Of( 5 );", 2 )]
    [DataRow( "new HostDerived().Of<int>( 5 );", 2 )]
    [DataRow( "new HostDerived().OfMany( new List<int>(), new int[ 1 ] );", 2 )]
    [DataRow( "new HostDerived().Name();", "derived" )]
    [DataRow( "new HostDerived().Pick( 1 );", "int" )]
    [DataRow( "new HostDerived().Pick( `a` );", "string" )]
    [DataRow( "new HostDerived().Pick( 1, 2 );", "generic" )]
    [DataRow( "new HostDerived().Value;", 2 )]
    [DataRow( "new HostDerived().Field;", 2 )]
    [DataRow( "new HostDerived()[ 0 ];", 2 )]
    [DataRow( "new HostDerived().Mix<int>( 5 );", "base" )]
    [DataRow( "new HostDerived().Mix<int>( `a` );", "derived" )]
    [DataRow( "new HostDerived().Lists( new int[ 1 ] );", "base" )]
    [DataRow( "new HostDerived().Lists( 1 );", "derived" )]
    [DataRow( "new HostDerived().Items( 1 );", "base" )]
    [DataRow( "new HostDerived().Items( new int[ 1 ] );", "derived" )]
    [DataRow( "new HostDerived().Refs( new int[ 1 ] );", "base" )]
    [DataRow( "new HostDerived().Ranks( new int[ 1 ] );", "base" )]
    [DataRow( "new HostDerived().Ranks( new int[ 1, 1 ] );", "derived" )]
    [DataRow( "HostBase h = new HostDerived(); h.Get();", "base" )]
    [DataRow( "HostBase h = new HostDerived(); h.Name();", "derived" )]
    public void Call_ShouldUseTheMethodThatReplacesTheOneOfItsBase( string script, object expected )
    {
        var body = Xs.Parse( script.Replace( '`', '"' ) );

        Assert.AreEqual( expected, Lambda<Func<object>>( Convert( body, typeof( object ) ) ).Compile()() );
    }

    [TestMethod]
    [DataRow( "IList<int> l = new List<int> { 1 }; l.Add( 2 ); l.Count;", 2 )]
    [DataRow( "IList<int> l = new List<int> { 1 }; l.Clear(); l.Count;", 0 )]
    [DataRow( "IList<int> l = new List<int> { 1, 5 }; l[ 1 ];", 5 )]
    [DataRow( "IList<int> l = new List<int> { 1 }; l.Contains( 1 );", true )]
    [DataRow( "IReadOnlyList<int> l = new List<int> { 1 }; l.Count;", 1 )]
    [DataRow( "IDictionary<string, int> d = new Dictionary<string, int>(); d.Add( `a`, 1 ); d.Count;", 1 )]
    [DataRow( "IDictionary<string, int> d = new Dictionary<string, int> { [`a`] = 5 }; d[ `a` ];", 5 )]
    [DataRow( "IEnumerable<int> l = new List<int> { 7 }; var e = l.GetEnumerator(); e.MoveNext(); e.Current;", 7 )]
    [DataRow( "IEnumerable<int> l = new List<int> { 7, 8 }; l.Count();", 2 )]
    [DataRow( "IHostHigh h = new HostParts(); h.High();", 3 )]
    [DataRow( "IHostHigh h = new HostParts(); h.Low( 4 );", 4 )]
    [DataRow( "IHostHigh h = new HostParts(); h.Get();", 2 )]
    [DataRow( "IHostHigh h = new HostParts(); h.Kind;", 2 )]
    [DataRow( "IHostLow h = new HostParts(); h.Get();", "low" )]
    [DataRow( "IHostLow h = new HostParts(); h.Kind;", "low" )]
    [DataRow( "IHostHigh h = new HostParts(); h.ToString();", "parts" )]
    [DataRow( "IHostHigh h = new HostParts(); h.Equals( h );", true )]
    [DataRow( "IHostHigh h = new HostParts(); h?.Low( 4 );", 4 )]
    [DataRow( "IHostHigh h = new HostParts(); h switch { { Kind: 2 } => 1, _ => 2 };", 1 )]
    [DataRow( "IList<int> l = new List<int> { 1 }; l switch { { Count: 1 } => 1, _ => 2 };", 1 )]
    public void Interface_ShouldHaveTheMembersOfTheOnesBelowIt( string script, object expected )
    {
        var body = Xs.Parse( script.Replace( '`', '"' ) );

        foreach ( var compiler in new[] { CompilerType.Hyperbee, CompilerType.System, CompilerType.Interpret } )
            Assert.AreEqual( expected, Lambda<Func<object>>( Convert( body, typeof( object ) ) ).Compile( compiler )() );
    }

    [TestMethod]
    [DataRow( "IList<int> l = new List<int>(); l.Foo();", "Method 'Foo' not found on type" )]
    [DataRow( "IList<int> l = new List<int>(); l.Foo;", "Member 'Foo' not found on type" )]
    [DataRow( "IList<int> l = new List<int>(); l.Add( `a` );", "The method 'Add' of" )]
    public void Interface_ShouldNotHaveOtherMembers( string script, string message )
    {
        var error = Assert.ThrowsExactly<SyntaxException>( () => Xs.Parse( script.Replace( '`', '"' ) ) );

        Assert.Contains( message, error.Message );
    }
}
