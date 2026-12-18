---
layout: default
title: Grammar
parent: Language
nav_order: 25
---

# Grammar

This page is the normative syntax of XS. It describes what the parser in `src/Hyperbee.XS`
accepts, not a design for one: where this page and the parser disagree, one of them has a
defect. The other Language pages explain what each construct means and how to use it.

XS reads like C#, so this page explains a construct in prose only where XS differs from C#.
Every `xs` example on this page is parsed by a test, so an example that stops parsing fails the
build. See [Verification](#11-verification).

## 1. Notation

```text
=            definition
|            alternatives
{ x }        zero or more
[ x ]        zero or one
( x )        grouping
'x'          literal terminal, matched case-sensitively
x .. y       inclusive character range
(* ... *)    comment
```

Two layers are distinguished. The **lexical** grammar (section 2) describes tokens. The
**phrase** grammar (sections 3 onward) describes how tokens form scripts. Whitespace, newlines
and comments may appear between any two tokens and are otherwise insignificant.

## 2. Lexical structure

### 2.1 Whitespace and comments

```ebnf
Whitespace   = ' ' | '\t' | '\r' | '\n' | (* other Unicode whitespace *) ;
LineComment  = '//' { (* any character except a newline *) } ;
```

- **Only line comments exist.** `/* ... */` is not a comment and is a syntax error.
- **A newline never ends a statement.** Only `;` does (section 2.6).

### 2.2 Identifiers

```ebnf
Identifier   = IdentStart { IdentPart } ;
IdentStart   = 'A' .. 'Z' | 'a' .. 'z' | '_' | '$' ;
IdentPart    = IdentStart | '0' .. '9' ;
QualifiedId  = Identifier { '.' Identifier } ;
```

- **ASCII only.** An identifier such as `é` is rejected.
- **Case-sensitive.** `Value` and `value` are different names, and so are `if` and `IF`.
- **No reserved words.** Keywords are recognised by position, not reserved. Section 10 lists
  where each keyword is recognised and what shadows it.

### 2.3 Numeric literals

```ebnf
NumericLiteral = IntLiteral | LongLiteral | FloatLiteral | DoubleLiteral ;
IntLiteral     = [ Sign ] Digits [ 'N' | 'n' ] ;
LongLiteral    = [ Sign ] Digits ( 'L' | 'l' ) ;
FloatLiteral   = [ Sign ] Decimal ( 'F' | 'f' ) ;
DoubleLiteral  = [ Sign ] Decimal ( 'D' | 'd' ) ;
Decimal        = Digits [ '.' Digits ] [ Exponent ] ;
Exponent       = ( 'e' | 'E' ) [ Sign ] Digits ;
Digits         = '0' .. '9' { '0' .. '9' } ;
Sign           = '+' | '-' ;
```

- **A fractional number needs a suffix.** `1.5` is a syntax error; write `1.5D` or `1.5F`. A
  bare `Digits` is an `int`.
- **No other bases or separators.** Hex (`0x10`), binary and digit separators (`1_000`) are
  rejected.
- **No `decimal`, `short` or unsigned literal.** Those types exist (section 6) but have no
  literal form; construct or convert them instead.

```xs
var count = 42;
var total = 42N;
var big = 10000L;
var ratio = 2.5F;
var e = 2.718D;
var scaled = 1e3D;
var negative = -5;
```

### 2.4 Character and string literals

```ebnf
CharLiteral      = "'" CharBody "'" ;                (* exactly one character after escapes *)
StringLiteral    = '"' { StringChar | Escape } '"' ;
RawStringLiteral = Quotes3 RawBody Quotes3 ;        (* opening and closing runs are equal *)
Quotes3          = '"""' { '"' } ;
Escape           = '\' ( 'n' | 't' | 'r' | '0' | '\' | '"' | "'" | 'u' HexDigit4 | ... ) ;
```

- **A raw string** opens with three or more quotes and closes with the same number. Its body
  may hold shorter runs of quotes, which is how one raw string can contain another.
- **No verbatim strings.** `@"..."` is a syntax error. Use a raw string.
- **No string concatenation.** `+` is not defined for `string`; use an interpolated string
  (section 7.2) or `string.Concat`.

```xs
var c = 'x';
var newline = '\n';
var path = "C:\\temp\tdata";
var quoted = """Raw string with "quotes" inside.""" ;
```

### 2.5 Other literals

```ebnf
BooleanLiteral = 'true' | 'false' ;
NullLiteral    = 'null' ;
```

`null` has type `object`. Assigning it to a variable makes that variable an `object`.

### 2.6 Statement termination

An expression statement ends with one or more `;`. The `;` becomes optional after a keyword
expression (section 5.5) or a block, because the parser clears its termination requirement
when either one finishes. A postfix `++` or `--` sets the requirement again.

```xs
var a = 1;;
var b = if ( a == 1 ) { 2; } else { 3; }
b++;
```

This is permissive by accident rather than by design: `var x = 1 var y = 2;` parses as two
declarations. Write the `;` anyway. See [Known defects](#9-known-defects).

## 3. Script structure

```ebnf
Script    = { Directive } { Statement } ;
Directive = UsingDirective | ExtensionDirective ;
UsingDirective = 'using' QualifiedId ';' ;
```

- **Directives come first.** After the first statement, `using` is no longer a directive. With
  the standard extensions it starts a `using` expression (section 7.1); without them it is an
  error.
- **The value of a script** is the value of its last statement. A script with no statements has
  type `void`.

```xs
using System.Collections.Generic;

var list = new List<int>();
list.Add( 1 );
list.Count;
```

## 4. Statements

```ebnf
Statement       = TerminatedStmt | ExpressionStmt | LabelStmt ;

TerminatedStmt  = 'break' ';'
                | 'continue' ';'
                | 'goto' Identifier ';'
                | 'return' [ Expression ] ';'
                | 'throw' [ Expression ] ';'
                | ExtensionTerminated ;

ExpressionStmt  = Expression { ';' } ;              (* see 2.6 for when ';' is required *)
LabelStmt       = Identifier ':' ;
```

- **There is no separate statement grammar.** `if`, `switch`, `loop`, `try` and blocks are
  expressions (section 5.5), so they appear wherever an expression can.
- **A label** marks the statement after it. `goto` may jump forward or backward within the
  method.

```xs
var x = 0;
loop {
    x++;
    if ( x < 3 ) continue;
    goto done;
}
done:
x;
```

## 5. Expressions

### 5.1 Precedence and associativity

Tightest first. Operators on one row share a level.

| Level | Operators | Associativity | Differs from C# |
|---|---|---|---|
| Primary | `x.y` `f(x)` `a[i]` | left | |
| Cast | `as?` `as` `is` | left | binds tighter than unary, so `!b is bool` is `!(b is bool)` |
| Unary | `?` `!?` `!` `-` `~` `++x` `--x` `x++` `x--` | right | `?` and `!?` are XS-only; there is no unary `+` |
| Exponent | `**` | right | XS-only |
| Multiplicative | `*` `/` `%` | left | |
| Additive | `+` `-` | left | |
| Shift | `<<` `>>` | left | |
| Relational | `<` `<=` `>` `>=` | left | |
| Equality | `==` `!=` | left | |
| Bitwise and | `&` | left | |
| Bitwise xor | `^` | left | |
| Bitwise or | `\|` | left | |
| Conditional and | `&&` | left | |
| Conditional or | `\|\|` | left | |
| Null coalescing | `??` | right | |
| Assignment | `=` `+=` `-=` `*=` `/=` `%=` `**=` `??=` `&=` `\|=` `^=` `<<=` `>>=` | right | `**=` is XS-only |

- **There is no `?:` operator.** `if` is an expression and takes its place (section 5.5).
- **There is no `=>` operator** outside a lambda.

```xs
var x = 3;
var a = x == 1 + 2;
var b = 1 << 1 + 1;
var c = 6 | 3 & 1;
var d = 2 ** 3 ** 2;
var e = x > 1 && x < 10 || false;
```

### 5.2 Operator grammar

```ebnf
Expression     = Assignment ;
Assignment     = Coalesce [ AssignOp Assignment ] ;
Coalesce       = OrElse [ '??' Coalesce ] ;
OrElse         = AndAlso { '||' AndAlso } ;
AndAlso        = BitOr { '&&' BitOr } ;
BitOr          = BitXor { '|' BitXor } ;
BitXor         = BitAnd { '^' BitAnd } ;
BitAnd         = Equality { '&' Equality } ;
Equality       = Relational { ( '==' | '!=' ) Relational } ;
Relational     = Shift { ( '<=' | '>=' | '<' | '>' ) Shift } ;
Shift          = Additive { ( '<<' | '>>' ) Additive } ;
Additive       = Multiplicative { ( '+' | '-' ) Multiplicative } ;
Multiplicative = Exponent { ( '*' | '/' | '%' ) Exponent } ;
Exponent       = Unary [ '**' Exponent ] ;

Unary          = UnaryOp Unary | Prefix | Postfix | Cast ;
UnaryOp        = '?' | '!?' | '!' | '-' | '~' ;
Prefix         = ( '++' | '--' ) Variable ;
Postfix        = Variable ( '++' | '--' ) ;

Cast           = Accessor { ( 'as?' | 'as' | 'is' ) Accessor } ;   (* right side must name a type *)

AssignOp       = '=' | '+=' | '-=' | '*=' | '/=' | '%=' | '**=' | '??='
               | '&=' | '|=' | '^=' | '<<=' | '>>=' ;
```

### 5.3 Primary expressions

```ebnf
Accessor   = Primary { MemberSuffix | InvokeSuffix | IndexSuffix } ;

Primary    = Variable
           | Literal
           | TypeName                       (* a type, for static member access *)
           | '(' Expression ')'
           | Block
           | KeywordExpr
           | Lambda ;

Literal    = NumericLiteral | RawStringLiteral | CharLiteral | StringLiteral
           | BooleanLiteral | NullLiteral | ExtensionLiteral ;

Variable   = Identifier ;                   (* only a name already declared in scope *)
Block      = '{' { Statement } '}' ;

MemberSuffix = '.' Identifier [ '<' TypeList '>' ] [ '(' [ Arguments ] ')' ] ;
InvokeSuffix = '(' [ Arguments ] ')' ;
IndexSuffix  = '[' Expression { ',' Expression } ']' ;
Arguments    = Expression { ',' Expression } ;
```

- **The alternatives are tried in order.** A declared variable wins over a type of the same
  name and over a keyword expression. Section 10 shows what that shadows.
- **A block is an expression.** Its value is its last statement's value, and its variables are
  scoped to it.
- **A method's type arguments are explicit.** `list.Select<int, int>( ... )` names them; XS
  does not infer them.

```xs
var list = new List<int>();
list.Add( 1 );
var doubled = list.Select<int, int>( ( int i ) => i * 2 ).First();
var inner = { var t = 2; t * 3; };
var len = "text".ToUpper().Length;
```

### 5.4 Lambdas

```ebnf
Lambda     = '(' [ Parameter { ',' Parameter } ] ')' '=>' Expression ;
Parameter  = TypeName Identifier ;
```

- **Parameter types are required.** `( x ) => x` is rejected; write `( int x ) => x`.
- **A body with statements is a block**, because a block is an expression. `return` inside it
  returns from the lambda.

```xs
var add = ( int a, int b ) => a + b;
var twice = ( int a ) => { var c = a + a; return c; };
var seven = () => 7;
add( 1, 2 ) + twice( 3 ) + seven();
```

### 5.5 Keyword expressions

Each of these starts with a keyword and yields a value, so it can stand anywhere an expression
can.

```ebnf
KeywordExpr = Declaration | IfExpr | SwitchExpr | LoopExpr | TryExpr
            | NewExpr | DefaultExpr | ExtensionExpr ;

Declaration = 'var' Identifier '=' Expression ;

IfExpr      = 'if' '(' Expression ')' Statement [ 'else' Statement ] ;

SwitchExpr  = 'switch' '(' Expression ')' '{' { Case } [ DefaultCase ] '}' ;
Case        = 'case' Expression ':' { Statement } ;
DefaultCase = 'default' ':' { Statement } ;

LoopExpr    = 'loop' Block ;

TryExpr     = 'try' Statement { Catch } [ 'finally' Statement ] ;
Catch       = 'catch' '(' Identifier [ Identifier ] ')' Statement ;

NewExpr     = 'new' TypeName { '[' ']' } ( ObjectCtor | ArrayCtor ) ;
ObjectCtor  = '(' [ Arguments ] ')' [ Initializer ] ;
ArrayCtor   = '[' [ Arguments ] ']' [ Initializer ] ;
Initializer = '{' Expression { ',' Expression } '}' ;

DefaultExpr = 'default' '(' TypeName ')' ;
```

- **`if` and `switch` produce values.** `var y = if ( c ) 1; else 2;` takes the value of the
  branch that ran.
- **Switch cases do not fall through** and take no `break`. A case's value is its last
  statement's value.
- **`loop` repeats until `break`**, `goto` or `return` leaves it. There is no loop condition.
- **`catch` names a type and an optional variable.** The type is resolved like any type name.
  The variable is not yet visible in the catch body (section 9).
- **An initializer after `new T( ... )`** builds a collection with `Add`. After `new T[]` it
  supplies the array elements, and `new T[n]` gives bounds. Jagged arrays repeat `[]`.

```xs
var x = 2;
var size = switch ( x ) {
    case 1: "small";
    case 2: "medium";
    default: "large";
};
var sign = if ( x < 0 ) -1; else 1;
var fallback = default( int );
var numbers = new List<int>() { 1, 2, 3 };
var grid = new int[2, 3];
var jagged = new int[][] { new int[] { 1 } };
var caught = try {
    int.Parse( "42" );
} catch ( FormatException ) {
    -1;
} finally {
    fallback = 0;
};
```

## 6. Types

```ebnf
TypeName = QualifiedId [ '<' TypeList '>' ] ;
TypeList = TypeName { ',' TypeName } ;
```

- **Built-in names:** `int`, `long`, `short`, `byte`, `sbyte`, `uint`, `ulong`, `ushort`,
  `float`, `double`, `decimal`, `bool`, `char`, `string`, `object` and `void`.
- **Other names** match a type's simple name or full name in the referenced assemblies. When
  that fails, each namespace from a `using` directive is tried as a prefix.
- **Trailing segments are backtracked.** In `System.Math.PI`, the parser tries
  `System.Math.PI` as a type, then `System.Math`, and treats the rest as member access.
- **Nested generics close cleanly.** `List<List<int>>` parses; the `>>` is not read as a
  shift there.
- **Nullable value types** are written `Nullable<int>`. There is no `int?` shorthand, but
  `as?` converts to the nullable form of its type.

```xs
var lists = new List<List<int>>();
var map = new Dictionary<string, List<int>>();
var maybe = new Nullable<int>( 3 );
var asNullable = 3 as? int;
var isList = lists is List<List<int>>;
```

## 7. Extensions

An `IParseExtension` plugs into one of four places in the grammar. Each one is registered under
a keyword, except a literal extension, which has none.

| `ExtensionType` | Joins | Grammar hook | Termination |
|---|---|---|---|
| `Directive` | the directive lookup | `ExtensionDirective` (section 3) | the extension reads its own `;` |
| `Literal` | the literal choice | `ExtensionLiteral` (section 5.3) | as for any expression |
| `Expression` | the keyword expressions | `ExtensionExpr` (section 5.5) | `;` optional after it, as section 2.6 says |
| `Terminated` | the terminated statements | `ExtensionTerminated` (section 4) | the extension reads its own `;` |

An extension registered under a keyword the core already uses **replaces** the core parser for
that keyword. The lookup is a dictionary, and extensions are added after the core keywords.

### 7.1 Standard extensions

`XsExtensions.Extensions()` in `Hyperbee.XS.Extensions` returns this set.

```ebnf
(* Expression extensions *)
WhileExpr      = 'while' '(' Expression ')' Statement ;
ForExpr        = 'for' '(' Expression ';' Expression ';' Expression ')' Statement ;
ForEachExpr    = 'foreach' '(' 'var' Identifier 'in' Expression ')' Statement ;
UsingExpr      = 'using' '(' 'var' Identifier '=' Expression ')' Statement ;
AsyncExpr      = 'async' '{' { Statement } '}' ;
AwaitExpr      = 'await' Expression ;
EnumerableExpr = 'enumerable' '{' { Statement } '}' ;
YieldExpr      = 'yield' Expression ;
InjectExpr     = 'inject' '<' TypeName '>' [ '::' QualifiedId ] ;
ConfigExpr     = 'config' [ '<' TypeName '>' ] '::' QualifiedId ;

(* Terminated extensions *)
DebugStmt      = 'debug' '(' [ Expression ] ')' ';' ;
YieldBreakStmt = 'break' ';' ;                       (* replaces the core 'break'; see 9 *)

(* Directive extensions *)
PackageDir     = 'package' QualifiedId [ ':' StringLiteral ] ';' ;   (* not in netstandard2.1 *)

(* Literal extensions *)
FormatLiteral  = '`' { FormatChar | '{' Expression '}' } '`' ;
```

- **`PackageSourceParseExtension`** (`source "url";`) ships in the package but is not in the
  standard set. Add it to `XsConfig.Extensions` to use it.
- **`for` takes three expressions.** Its initializer is a `var` declaration, which is an
  expression.
- **`config` and `inject` keys** are qualified identifiers. `config::a.b` reads the
  configuration key `a:b`.

```xs
var total = 0;
for ( var i = 0; i < 3; i++ ) total += i;
foreach ( var n in new int[] { 1, 2, 3 } ) total += n;
var w = 0;
while ( w < 3 ) w++;
var items = enumerable {
    yield 1;
    yield 2;
};
var message = `total = {total}`;
```

### 7.2 Interpolated strings

A backtick string is the `StringFormatParseExtension` literal. Each `{ ... }` holds an
expression over the variables in scope, and the result is a `string`. Without the extension,
a backtick is a syntax error.

## 8. Constraints the grammar does not express

- **Declare before use.** `Variable` matches only a name already declared in an enclosing
  scope. Redeclaring a name in the same scope fails with "Key already exists".
- **A block may shadow an outer variable.** `var x = 1; { var x = 2; } x;` is `1`.
- **`++` and `--` apply only to a variable**, never to a member or an indexer.
- **The right side of `as`, `as?` and `is` must be a type.** Any other expression fails with
  "The right-side of a cast operator requires a Type".
- **No implicit numeric conversion.** `1.5D * 2` fails because `Multiply` is not defined for
  `double` and `int`. Write `1.5D * 2D` or convert with `as`.
- **Chained comparison does not work.** `1 < 2 < 3` compares a `bool` with an `int` and fails.
- **`break` and `continue` need an enclosing loop.** `break` inside a `switch` case is an error,
  because cases do not fall through.
- **`throw` takes an `Exception`.** Any other type fails with "Invalid throw argument".
- **Both branches of `if` must have one type.** The `if` takes its type from the true branch,
  and a false branch of another type fails when the expression is built.

## 9. Known defects

Writing this page against the parser found these. Each one is observed behaviour at the time
of writing, not intended syntax.

- **`break` never leaves a loop when the standard extensions are loaded.** The yield-break
  extension is registered under `break`, so it replaces the core `break` everywhere (section 7).
  `loop { ... break; }` then runs forever, and `while`, `for` and `foreach` run until their
  condition ends them. Without extensions, `break` works.
- **`continue` inside a `for` fails to parse** with "No enclosing Statement frame found".
- **A raw string fails when its body is one character,** or when `;` follows the closing quotes
  with no space between. `"""abc""";` and `"""a""" ;` are both rejected.
- **A catch variable cannot be used.** `catch ( Exception ex ) { ex.Message; }` fails with
  "Invalid syntax", because the parser never adds `ex` to the catch body's scope. The example on
  the Try-Catch-Finally page fails the same way.
- **`return` as the only statement** parses but fails when compiled: "Cannot jump to undefined
  label 'ReturnLabel'". It works when any statement or declaration comes before it.
- **The `;` is optional more often than intended** (section 2.6).

## 10. Keywords

XS has no reserved words. A keyword is recognised only where its lookup runs, and a declared
variable can shadow it. For example, after `var if = 5;`, the name `if` is the variable, and an
`if ( ... )` expression no longer parses.

| Keyword | Where recognised | Section |
|---|---|---|
| `using` | directive, at the start of a script | 3 |
| `break` `continue` `goto` `return` `throw` | start of a statement | 4 |
| `var` `if` `else` `switch` `case` `default` `loop` `try` `catch` `finally` `new` | expression | 5.5 |
| `as` `as?` `is` | after an operand | 5.1 |
| `true` `false` `null` | literal | 2.5 |
| `int` `long` `string` and the other built-in type names | type name | 6 |

The standard extensions add these:

| Keyword | Extension type | Section |
|---|---|---|
| `package` | Directive | 7.1 |
| `while` `for` `foreach` `in` `using` `async` `await` `enumerable` `yield` `inject` `config` | Expression | 7.1 |
| `debug` `break` | Terminated | 7.1 |

## 11. Verification

`GrammarDocTests` in `test/Hyperbee.XS.Extensions.Tests` reads this page and parses each
fenced `xs` block with the standard extensions loaded. A block that stops parsing fails the
test, so the examples here cannot drift from the parser. The test checks parsing only; it does
not run the examples.
