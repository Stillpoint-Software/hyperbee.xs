namespace Hyperbee.XS.Extensions.Tests;

// Operators and conversions that take their values with "in"

public static class CSharpInCases
{
    public static readonly (string Setup, string Result)[] Operators =
    [
        ("var a = new Mass( 40 ); var b = new Mass( 2 );", "( a + b ).Grams"),
        ("var a = new Mass( 40 ); var b = new Mass( 2 );", "( a - b ).Grams"),
        ("var a = new Mass( 40 );", "( a * 2 ).Grams"),
        ("var a = new Mass( 40 ); var b = new Mass( 40 );", "a == b"),
        ("var a = new Mass( 40 ); var b = new Mass( 40 );", "a != b"),
        ("var a = new Mass( 40 ); var b = new Mass( 41 );", "a < b"),
        ("var a = new Mass( 40 ); var b = new Mass( 41 );", "a > b"),
        ("var a = new Mass( 40 );", "( -a ).Grams"),
        ("var a = new Mass( 40 );", "( ~a ).Grams"),
        ("var a = new Mass( 40 );", "!a"),
        ("var a = new Mass( 40 ); a += new Mass( 2 );", "a.Grams"),
        ("var a = new Mass( 40 ); a *= 2;", "a.Grams"),
        ("var a = new[] { new Mass( 40 ) }; var i = 0; a[i++] += new Mass( 2 );", "a[0].Grams + i"),
        ("var a = new Mass( 40 ); a++;", "a.Grams"),
        ("var a = new Mass( 40 ); var b = a++;", "a.Grams * 100 + b.Grams"),
        ("var a = new Mass( 40 ); var b = --a;", "a.Grams * 100 + b.Grams"),
        ("Mass a = 42;", "a.Grams"),
        ("Mass? a = 42;", "a.Value.Grams"),
        ("var a = new Mass( 40 );", "( a + 2 ).Grams"),
        ("var a = new Mass( 40 );", "( 2 + a ).Grams"),
        ("var a = new Mass( 40 );", "(int) a"),
        ("Mass? a = new Mass( 40 );", "(int?) a"),
        ("Mass? a = null;", "(int?) a"),
        ("var a = new Mass( 40 );", "(double) a"),
        ("Mass? a = new Mass( 40 ); var b = new Mass( 2 );", "( a + b ).Value.Grams"),
        ("Mass? a = null; var b = new Mass( 2 );", "( a + b ).HasValue"),
        ("Mass? a = null; var b = new Mass( 2 );", "a == b"),
        ("Mass? a = null; var b = new Mass( 2 );", "a != b"),
        ("Mass? a = null;", "a == null"),
        ("Mass? a = null; Mass? b = null;", "a == b"),
        ("Mass? a = null; var b = new Mass( 2 );", "a < b"),
        ("Mass? a = null;", "( -a ).HasValue"),
        ("Mass? a = new Mass( 1 );", "( -a ).Value.Grams"),
        ("var a = new Caption( \"x\" ); var b = new Caption( \"x\" );", "a == b"),
        ("var a = new Caption( \"x\" );", "( a + \"y\" ).Text"),
        ("string a = new Caption( \"x\" );", "a"),
        ("var x = new[] { new Mass( 1 ), new Mass( 2 ) };", "x.Aggregate( ( a, b ) => a + b ).Grams"),
        ("int F( Mass a ) => a.Grams;", "F( 42 )"),
    ];
}

public readonly struct Mass( int grams )
{
    public int Grams => grams;

    public static Mass operator +( in Mass a, in Mass b ) => new( a.Grams + b.Grams );
    public static Mass operator -( in Mass a, in Mass b ) => new( a.Grams - b.Grams );
    public static Mass operator *( in Mass a, int b ) => new( a.Grams * b );
    public static bool operator ==( in Mass a, in Mass b ) => a.Grams == b.Grams;
    public static bool operator !=( in Mass a, in Mass b ) => a.Grams != b.Grams;
    public static bool operator <( in Mass a, in Mass b ) => a.Grams < b.Grams;
    public static bool operator >( in Mass a, in Mass b ) => a.Grams > b.Grams;
    public static Mass operator -( in Mass a ) => new( -a.Grams );
    public static Mass operator ~( in Mass a ) => new( ~a.Grams );
    public static bool operator !( in Mass a ) => a.Grams == 0;
    public static Mass operator ++( in Mass a ) => new( a.Grams + 1 );
    public static Mass operator --( in Mass a ) => new( a.Grams - 1 );
    public static implicit operator Mass( in int grams ) => new( grams );
    public static explicit operator int( in Mass a ) => a.Grams;
    public static explicit operator double( in Mass a ) => a.Grams + 0.5;

    public override bool Equals( object other ) => other is Mass mass && mass == this;
    public override int GetHashCode() => Grams;
}

public class Caption( string text )
{
    public string Text => text;

    public static Caption operator +( in Caption a, in string b ) => new( a.Text + b );
    public static bool operator ==( in Caption a, in Caption b ) => a?.Text == b?.Text;
    public static bool operator !=( in Caption a, in Caption b ) => !(a == b);
    public static implicit operator string( in Caption a ) => a.Text;

    public override bool Equals( object other ) => other is Caption caption && caption == this;
    public override int GetHashCode() => Text.GetHashCode();
}
