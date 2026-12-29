using Parlot;
using Parlot.Fluent;
using Parlot.Rewriting;

namespace Hyperbee.XS.Core.Parsers;

// Parlot builds a lookup table for a choice from the ISeekable hints of its
// alternatives: the chars each one can start with, and whether it skips leading
// white space. An alternative that declares nothing is added to every char's
// group, so it is tried whatever comes next, and a choice whose alternatives
// disagree about white space gets no table at all and tries them all in order.
// GrammarAnalyzer reports the first as PARLOT102 and the second as PARLOT101.
//
// The custom parsers here already skip white space and already test their first
// char. They just never said so, so every choice holding one ran linearly.
// These hints are what those parsers already do, written down.
//
// Getting a hint wrong is silent. A parser whose ExpectedChars omit a char it
// can start with is never invoked for that char, and the parse fails with no
// indication why. So each implementation names the first thing its Parse does,
// which is what makes the hint true.

internal static class SeekHints
{
    // The chars Character.IsIdentifierStart accepts, which is what
    // IdentifierReader tests before reading anything: "$_", A-Z and a-z. Parlot
    // keeps the same array for its own Identifier parser, but internally, so
    // this is built from the public const behind it. All ASCII, so no parser
    // here needs OneOf<T>.NonAsciiSeekableChar.
    public static readonly char[] IdentifierStart = Character.DefaultIdentifierStart.ToCharArray();

    // The type of a tuple starts with "(".
    public static readonly char[] TypeStart = [.. IdentifierStart, '('];

    // Forwards the hints of the parser that reads first, for a parser that wraps
    // another. Read on demand and never cached, because a wrapped Deferred can
    // have its parser set after the wrapper is built, which is how Parlot's own
    // wrappers read them. A parser that cannot seek leaves the wrapper unable to.
    public static (bool CanSeek, char[] ExpectedChars, bool SkipWhitespace) Of<T>( Parser<T> parser )
    {
        return parser is ISeekable seekable && seekable.CanSeek
            ? (true, seekable.ExpectedChars, seekable.SkipWhitespace)
            : (false, [], false);
    }
}
