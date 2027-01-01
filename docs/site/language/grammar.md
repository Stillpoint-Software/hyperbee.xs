---
layout: default
title: Grammar
parent: Language
nav_order: 36
description: "The exact syntax of XS: tokens, statements, expressions, precedence, types, keywords, constraints and known limits."
---

# Grammar

This page is the normative syntax of XS. It describes what the parser in `src/Hyperbee.XS`
accepts, not a design for one: where this page and the parser disagree, one of them has a
defect. The other Language pages explain what each construct means and how to use it.

This page explains a construct in prose only where its syntax or meaning may surprise a .NET developer.
Every `xs` example on this page is run by a test, so an example that stops working fails the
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
BlockComment = '/*' (* anything but the next '*/' *) '*/' ;
```

- **Block comments don't nest**, as in C#. One without an end is an error.
- **Nesting has a limit.** A script that nests expressions, blocks or functions too deeply is refused (section 9).
- **A newline never ends a statement.** Only `;` does (section 2.6).

### 2.2 Identifiers

```ebnf
Identifier   = IdentStart { IdentPart } ;
IdentStart   = 'A' .. 'Z' | 'a' .. 'z' | '_' | '$' ;
IdentPart    = IdentStart | '0' .. '9' ;
QualifiedId  = Identifier { '.' Identifier } ;
```

- **ASCII only.** An identifier such as `é` is rejected. Text and comments can have any character.
- **Case-sensitive.** `Value` and `value` are different names, and so are `if` and `IF`.
- **No reserved words.** Keywords are recognised by position, not reserved. Section 10 lists
  where each keyword is recognised and what shadows it.

### 2.3 Numeric literals

```ebnf
NumericLiteral = [ '+' ] ( Integer [ IntSuffix ] | Real [ RealSuffix ] | Digits RealSuffix ) ;
Integer        = Digits | '0' ( 'x' | 'X' ) HexDigits | '0' ( 'b' | 'B' ) BinaryDigits ;
Real           = [ Digits ] '.' Digits [ Exponent ] | Digits Exponent ;
Exponent       = ( 'e' | 'E' ) [ '+' | '-' ] Digits ;
IntSuffix      = 'U' | 'L' | 'UL' | 'LU' | 'N' ;     (* in either case *)
RealSuffix     = 'F' | 'D' | 'M' ;                   (* in either case *)
Digits         = '0' .. '9' { '0' .. '9' | '_' } ;   (* does not end with '_' *)
```

- **The type is the one C# gives.** `1.5` is a `double`. A whole number without a suffix is the
  first of `int`, `uint`, `long` and `ulong` that holds it, and one too large for a `ulong` is an
  error.
- **`N` is XS's own** and marks an `int`.
- **A `-` is an operator**, not part of the number, so `-5` is the constant -5.
- **A `decimal` keeps its trailing zeros**, as in C#: `12.50M` prints as `12.50`.
- **`byte`, `sbyte`, `short`, `ushort`, `nint` and `nuint` have no literal.** Declare the variable with its type,
  or cast: `byte b = 5;`, `(short) 5`.

```xs
var count = 42;
var total = 42N;
var big = 10000L;
var ratio = 2.5F;
var e = 2.718D;
var scaled = 1e3;
var mask = 0xFF_FF;
var bits = 0b1010;
var unsigned = 5UL;
var price = 12.50M;
var negative = -5;
```

### 2.4 Character and string literals

```ebnf
CharLiteral      = "'" CharBody "'" ;                (* exactly one character after escapes *)
StringLiteral    = '"' { StringChar | Escape } '"' ;
VerbatimLiteral  = '@"' { (* any character except '"' *) | '""' } '"' ;
InterpolatedLiteral = ( '$"' | '$@"' | '@$"' ) { StringChar | Escape | '{{' | '}}' | Hole } '"' ;
Hole             = '{' Expression [ ',' Width ] [ ':' Format ] '}' ;
RawStringLiteral = Quotes3 RawBody Quotes3 ;        (* opening and closing runs are equal *)
Quotes3          = '"""' { '"' } ;
Escape           = '\' ( 'n' | 't' | 'r' | '0' | '\' | '"' | "'" | 'u' HexDigit4 | ... ) ;
```

- **A raw string** opens with three or more quotes and closes with the same number. Its body
  may hold shorter runs of quotes, which is how one raw string can contain another.
- **`$"..."` works as in C#**, with a width and a format. A `?:` in a hole needs parentheses,
  because its `:` would start a format. There is no interpolated raw string.
- **`+` joins text**, as in C#. When either side is a `string`, the other can be any value:
  `"a" + 1` is `"a1"`, and `null` adds nothing. It groups to the left, so `1 + 2 + "a"` is
  `"3a"`. `+=` appends to a variable, property or indexer that can hold a `string`.

```xs
var c = 'x';
var newline = '\n';
var path = "C:\\temp\tdata";
var quoted = """Raw string with "quotes" inside.""";
var tiny = """a""";
var folder = @"C:\temp";
var label = $"{path} is {path.Length,4:D2} long";
```

### 2.5 Other literals

```ebnf
BooleanLiteral = 'true' | 'false' ;
NullLiteral    = 'null' ;
```

`null` takes the type that its place asks for, as in `string s = null;`. On its own it is an
`object`, so `var x = null;` declares an `object`.

### 2.6 Statement termination

A statement ends with one or more `;`. A block, a `case` and a script can also start with one or
more, which do nothing. Only a statement that is a block, or that ends with its
own body, needs none: `if`, `switch`, `try`, `loop`, `while`, `for`, `foreach`, `using ( ... )`,
`async` and `enumerable`. A local function with its body in braces needs none either.

When one of these is only part of a statement, the statement still needs its `;`. So do a
lambda with a block body, an initializer, a `switch` expression and `do ... while ( ... )`.

**An operator right after a statement that ends with a `}` is an error**, because it can go on with
the statement or start the next one. `if ( a ) { b = 1; } -b;` is refused, and so is `{ 5; } * 2;`.
Write what you mean:

- One statement: `( { 5; } - 2 );` is 3.
- Two statements: `{ 5; }; -2;` is -2. `return -2;` is clear too.

What can only start a statement does so, as in `if ( a ) { b = 1; } ++b;`. A `.` goes on with the block:
`{ "a"; }.Length;`.

**A `(` or a `[` starts the next statement too, without an error.** `{ f; } ( 2 );` is 2 and doesn't
call `f`, and `{ a; } [ 1 ];` is a new list, not item 1 of `a`. Put the whole statement in parentheses
to call or index the value: `( { f; } ( 2 ) );`.

As part of a value the form goes on, and an operator takes all of it, not only its last block:
`var x = { f; } ( 2 );` is a call, and `var x = if ( a ) { 1; } else { 2; } + 10;` is 11 or 12.
Parentheses make a statement a value: `( if ( a ) { 1; } else { 2; } ) + 10;`.

Nothing after a `;` belongs to the statement before it: `if ( a ) b = 1; -b;` is two statements.

```xs
var a = 1;;
var b = if ( a == 1 ) { 2; } else { 3; };
if ( b == 2 ) { b++; }
var f = ( int x ) => { return x + b; };
f( 1 );
```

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
Statement       = Function | TerminatedStmt | ExpressionStmt | LabelStmt ;

Function        = ( 'void' | TypeName ) Identifier '(' [ Parameter [ '=' Expression ] { ',' Parameter [ '=' Expression ] } ] ')'
                  ( Block | '=>' Expression ';' ) ;     (* Parameter: see 5.4 *)

TerminatedStmt  = 'break' ';'
                | 'continue' ';'
                | 'goto' Identifier ';'
                | 'return' [ Expression ] ';'
                | 'throw' [ Expression ] ';'
                | ExtensionTerminated ;

ExpressionStmt  = Expression { ';' } ;              (* see 2.6 for when ';' can be left out *)
LabelStmt       = Identifier ':' ;
```

- **There is no separate statement grammar.** `if`, `switch`, `loop`, `try` and blocks are
  expressions (section 5.5), so they appear wherever an expression can.
- **A function** stands directly in a script, a block, a `case` or the body of a lambda. The whole
  block or case can call it, also above its declaration. See [Local functions](local-functions.html).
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
| Primary | `x.y` `x?.y` `f(x)` `a[i]` `a?[i]` `x++` `x--` `x!` | left | |
| Cast | `as?` `as` | left | binds tighter than unary, so `-x as int` is `-(x as int)` |
| Unary | `?` `!?` `!` `-` `+` `~` `^` `++x` `--x` `(T) x` `await x` | right | `?` and `!?` are XS-only |
| Range | `..` | none | |
| Switch | `x switch { ... }` `x with { ... }` | left | `with` copies anonymous objects only |
| Exponent | `**` | right | XS-only |
| Multiplicative | `*` `/` `%` | left | |
| Additive | `+` `-` | left | |
| Shift | `<<` `>>` `>>>` | left | |
| Relational | `<` `<=` `>` `>=` `is` | left | |
| Equality | `==` `!=` | left | |
| Bitwise and | `&` | left | |
| Bitwise xor | `^` | left | |
| Bitwise or | `\|` | left | |
| Conditional and | `&&` | left | |
| Conditional or | `\|\|` | left | |
| Null coalescing | `??` | right | |
| Choice | `? :` | right | |
| Assignment | `=` `+=` `-=` `*=` `/=` `%=` `**=` `??=` `&=` `\|=` `^=` `<<=` `>>=` `>>>=` | right | `**=` is XS-only |

- **Numbers of different types mix as in C#.** See [Type System](type-system.html).
- **`x ? a : b`** needs sides with one common type, as in C#. `if` is an expression too
  (section 5.5).
- **`throw` can be a value** after `??`, on one side of `? :`, as the body of a lambda and as the
  result of a switch arm, as in C#.
- **There is no `=>` operator** outside a lambda and a switch arm.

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
Assignment     = Choice [ AssignOp Assignment ]
               | TupleTarget '=' Assignment ;
Choice         = Coalesce [ '?' OrThrow ':' OrThrow ] ;
Coalesce       = OrElse [ '??' ( Coalesce | Throw ) ] ;
OrThrow        = Expression | Throw ;                     (* not both sides of one choice *)
Throw          = 'throw' Expression ;
OrElse         = AndAlso { '||' AndAlso } ;
AndAlso        = BitOr { '&&' BitOr } ;
BitOr          = BitXor { '|' BitXor } ;
BitXor         = BitAnd { '^' BitAnd } ;
BitAnd         = Equality { '&' Equality } ;
Equality       = Relational { ( '==' | '!=' ) Relational } ;
Relational     = Shift { ( '<=' | '>=' | '<' | '>' ) Shift | 'is' Pattern } ;
Shift          = Additive { ( '<<' | '>>' | '>>>' ) Additive } ;
Additive       = Multiplicative { ( '+' | '-' ) Multiplicative } ;
Multiplicative = Exponent { ( '*' | '/' | '%' ) Exponent } ;
Exponent       = Switched [ '**' Exponent ] ;
Switched       = Range { 'switch' '{' Arm { ',' Arm } [ ',' ] '}'
                       | 'with' '{' [ NewValue { ',' NewValue } [ ',' ] ] '}' } ;
NewValue       = Identifier '=' Expression ;
Arm            = Pattern [ 'when' Expression ] '=>' OrThrow ;

Range          = Unary [ '..' [ Unary ] ] | '..' [ Unary ] ;

Unary          = UnaryOp Unary | Prefix | TypeCast | Cast ;
TypeCast       = '(' TypeName ')' Unary ;
UnaryOp        = '?' | '!?' | '!' | '-' | '+' | '~' | '^' ;
Prefix         = ( '++' | '--' ) Accessor ;               (* a variable, member or indexer *)

Cast           = Accessor { ( 'as?' | 'as' ) Accessor } ;   (* right side must name a type *)

AssignOp       = '=' | '+=' | '-=' | '*=' | '/=' | '%=' | '**=' | '??='
               | '&=' | '|=' | '^=' | '<<=' | '>>=' | '>>>=' ;
```

#### Patterns

A pattern follows `is`, starts a switch arm, or follows `case`.

```ebnf
Pattern      = AndPattern { 'or' AndPattern } ;
AndPattern   = NotPattern { 'and' NotPattern } ;
NotPattern   = { 'not' } ( '_'                                (* anything; not after 'is' *)
                         | 'null'
                         | 'var' Identifier
                         | ( '<' | '<=' | '>' | '>=' ) Constant
                         | 'var' TupleNames
                         | TypeName [ Parts ] [ Members ] [ Identifier ]
                         | Parts [ Members ] [ Identifier ]     (* with a ',' or a name in it *)
                         | Members [ Identifier ]
                         | '[' [ ItemPattern { ',' ItemPattern } [ ',' ] ] ']' [ Identifier ]
                         | Constant
                         | '(' Pattern ')' ) ;
ItemPattern  = Pattern | '..' [ Pattern ] ;                          (* one '..' at most *)
Parts        = '(' Part { ',' Part } ')' ;
Part         = [ Identifier ':' ] Pattern ;
Members      = '{' [ Member { ',' Member } [ ',' ] ] '}' ;    (* '{ }' is anything but null *)
Member       = QualifiedId ':' Pattern ;
```

- **They mean what they mean in C#.** A name in a pattern declares a variable. In an `if` or a
  statement it stays in scope after it, and in the condition of a loop it belongs to the loop.
- **A variable has its type's default when its pattern did not match.** C# refuses to read it there.
- **A switch expression with no arm that matches** throws `SwitchExpressionException`. C# warns
  about it, and XS does not.
- **`Constant` is a literal, an enum member, a `const` variable**, or arithmetic on these. `case`
  also takes any other value, as it always has.
- **The arms need one common type**, or a place that gives them one: `object o = x switch { ... };`.

```xs
object value = "text";
var length = value is string s ? s.Length : 0;
var isLong = value is string { Length: > 10 and < 100 };
if ( value is not null ) length++;
var kind = length switch {
    < 0 => throw new ArgumentException( "negative" ),
    0 or 1 => "tiny",
    var n when n % 2 == 0 => "even",
    _ => "odd"
};
switch ( value ) {
    case int i when i > 5: length = i; break;
    case string { Length: 4 } four: kind = four; break;
    default: break;
}
var name = kind ?? throw new InvalidOperationException( "no kind" );
```

### 5.3 Primary expressions

```ebnf
Accessor   = Primary { MemberSuffix | InvokeSuffix | IndexSuffix | NullSuffix | '++' | '--' | '!' } ;

Primary    = Variable
           | Literal
           | TypeName                       (* a type, for static member access *)
           | '(' Expression ')'
           | Tuple
           | List
           | Block
           | KeywordExpr
           | Lambda ;

Literal    = NumericLiteral | RawStringLiteral | CharLiteral | StringLiteral
           | VerbatimLiteral | InterpolatedLiteral | BooleanLiteral | NullLiteral | ExtensionLiteral ;

Variable   = Identifier ;                   (* only a name already declared in scope *)
Block      = '{' { ';' } { Statement } '}' ;
Tuple      = '(' TupleValue ',' TupleValue { ',' TupleValue } ')' ;
TupleValue = [ Identifier ':' ] Expression ;
List       = '[' [ ListItem { ',' ListItem } [ ',' ] ] ']' ;
ListItem   = [ '..' ] Expression ;

TupleTarget = '(' TuplePart ',' TuplePart { ',' TuplePart } ')' ;
TuplePart   = 'var' Identifier | TypeName Identifier | '_' | Target | TupleTarget | 'var' TupleNames ;
TupleNames  = '(' ( Identifier | TupleNames ) ',' ( Identifier | TupleNames ) { ',' ( Identifier | TupleNames ) } ')' ;

MemberSuffix = '.' Identifier [ '<' TypeList '>' ] [ '(' [ Arguments ] ')' ] ;
InvokeSuffix = '(' [ Arguments ] ')' ;
IndexSuffix  = '[' Expression { ',' Expression } ']' ;
NullSuffix   = '?' ( MemberSuffix | IndexSuffix ) ;     (* skips the rest of the chain on null *)
Arguments    = [ Identifier ':' ] Argument { ',' [ Identifier ':' ] Argument } ;
Argument     = Expression
             | 'out' ( 'var' Identifier | TypeName Identifier | '_' | Target )
             | 'ref' Target
             | 'in' Expression ;
Target       = Expression ;                  (* a variable, a field or an array element *)
```

- **The alternatives are tried in order.** A declared variable wins over a type of the same
  name and over a keyword expression. Section 10 shows what that shadows.
- **A block is an expression.** Its value is its last statement's value, and its variables are
  scoped to it.
- **A `,` between parentheses makes a tuple.** With a `=>` after them they are the parameters of a
  lambda, and with a `=` they are what a tuple is taken apart into. See [Tuples](tuples.html).
- **A method's type arguments are inferred** from its arguments, as in C#. When the arguments say
  nothing about one, name it: `list.OfType<string>()`.
- **An argument with a name** goes to that parameter: `text.Substring( length: 2, startIndex: 1 )`. The
  arguments run in the order in which they are written. See [Method calls](method-calls.html).
- **`out var x` declares `x`** in the scope around the call, as in C#. `out _` ignores the value.

```xs
var list = new List<int>();
list.Add( 1 );
var doubled = list.Select( i => i * 2 ).First();
var parsed = int.TryParse( "42", out var number ) ? number : -1;
var inner = { var t = 2; t * 3; };
var len = "text".ToUpper().Length;
```

### 5.4 Lambdas

```ebnf
Lambda     = Parameters '=>' OrThrow ;
Parameters = '(' [ Parameter { ',' Parameter } ] ')'
           | '(' Identifier { ',' Identifier } ')'
           | Identifier ;
Parameter  = [ 'ref' | 'out' | 'in' ] TypeName Identifier ;
```

- **Parameter types can be left out** where the lambda is given to a method, a constructor or a
  variable that has a delegate type: `list.Where( x => x > 1 )`. `var f = x => x;` gives it no
  type and is refused; write `( int x ) => x`.
- **The body is read again for each method that could take the lambda**, as the C# compiler does.
- **A body with statements is a block**, because a block is an expression. `return` inside it
  returns from the lambda. When no `return` is reached, the value is that of the last statement.
  A body or script that can end without a value is refused when a `return` gives one. A last
  statement that nothing gets past, such as `throw`, needs no value.
- **The values can have different types.** Each converts to what the delegate returns, when the
  lambda goes to one. Without a delegate, the lambda returns the one type among the values that all
  the others convert to, as in C#: `1` and `2.5` give a `double`, and `1` and `"a"` are refused.
  A script and an `async` block find their type the same way, and a block that goes to a `Task<T>`
  converts its values to `T`.

```xs
var add = ( int a, int b ) => a + b;
var twice = ( int a ) => { var c = a + a; return c; };
var seven = () => 7;
Func<int, int> next = x => x + 1;
var sum = new List<int> { 1, 2, 3 }.Where( x => x > 1 ).Sum( x => next( x ) );
add( 1, 2 ) + twice( 3 ) + seven() + sum;
```

### 5.5 Keyword expressions

Each of these starts with a keyword and yields a value, so it can stand anywhere an expression
can. Only a `Declaration` can't come right after an operator or a `=`, unless it is in parentheses:
`var x = 1 + var y = 2;` is refused, and `var x = 1 + ( var y = 2 );` works.

```ebnf
KeywordExpr = Declaration | IfExpr | SwitchExpr | LoopExpr | DoExpr | TryExpr
            | NewExpr | DefaultExpr | TypeOfExpr | NameOfExpr | SizeOfExpr | CheckedExpr
            | LockExpr | ExtensionExpr ;

Declaration = 'var' ( Identifier | TupleNames ) '=' Expression
            | [ 'const' ] TypeName Declarator { ',' Declarator } ;
Declarator  = Identifier [ '=' ( Expression | Elements ) ] ;     (* 'const' needs the value *)

IfExpr      = 'if' '(' Expression ')' Statement [ 'else' Statement ] ;

SwitchExpr  = 'switch' ( '(' Expression ')' | Tuple ) '{' { Case } [ DefaultCase ] '}' ;
Case        = 'case' ( Expression | Pattern [ 'when' Expression ] ) ':' { ';' } { Statement } ;
DefaultCase = 'default' ':' { ';' } { Statement } ;

LoopExpr    = 'loop' Block ;
DoExpr      = 'do' Statement 'while' '(' Expression ')' ;

TryExpr     = 'try' Statement { Catch } [ 'finally' Statement ] ;
Catch       = 'catch' [ '(' TypeName [ Identifier ] ')' ] [ 'when' '(' Expression ')' ] Statement ;

NewExpr     = 'new' ( TypeName ( ObjectCtor | ArrayCtor ) | '[' ']' Elements | Anonymous ) ;
Anonymous   = '{' [ Member { ',' Member } [ ',' ] ] '}' ;
Member      = [ Identifier '=' ] Expression ;           (* the name can be left out for a variable or a member *)
ObjectCtor  = '(' [ Arguments ] ')' [ Initializer ] | Initializer ;
ArrayCtor   = '[' Arguments ']' { '[' ']' } | '[' ']' { '[' ']' } Elements ;
Elements    = '{' [ Expression { ',' Expression } [ ',' ] ] '}' ;
Initializer = Elements
            | '{' Identifier '=' Content { ',' Identifier '=' Content } '}'
            | '{' '[' Arguments ']' '=' Content { ',' '[' Arguments ']' '=' Content } '}'
            | '{' '{' Arguments '}' { ',' '{' Arguments '}' } '}' ;

Content     = Initializer | Expression ;                (* '{' with a ';' after its first part is a block *)

DefaultExpr = 'default' [ '(' TypeName ')' ] ;        (* the type can be left out where the place gives it *)
TypeOfExpr  = 'typeof' '(' TypeName ')' ;
NameOfExpr  = 'nameof' '(' ( QualifiedId | TypeName { '.' Identifier } ) ')' ;
SizeOfExpr  = 'sizeof' '(' TypeName ')' ;
LockExpr    = 'lock' '(' Expression ')' Statement ;
CheckedExpr = ( 'checked' | 'unchecked' ) ( '(' Expression ')' | Block ) ;
```

- **`new { Id = 1 }` makes an [anonymous object](anonymous-objects.html)**, whose type has no name.
- **`if` and `switch` produce values.** `var y = if ( c ) 1; else 2;` takes the value of the
  branch that ran.
- **Switch cases do not fall through.** `break` ends one, as in C#, and is optional. Labels stack:
  `case 1: case 2:` is one case with two values.
- **A `switch` has a value** when it has a `default` and every case ends with a value of the same
  type, without a `break`. The value is that of the last statement in the case that ran.
- **A typed declaration converts its value** the way C# does, so `long x = 5;` is a `long`.
  Without a value the variable has its type's default. A `const` can't change.
- **`loop` repeats until `break`**, `goto` or `return` leaves it. There is no loop condition.
- **`catch` can name a type and a variable.** The type is resolved like any type name, and without
  one the `catch` takes every exception. The variable is in scope in the `when` condition and the
  catch body, and nowhere else. The `catch` is skipped when its condition is `false`.
- **An initializer after `new T( ... )` or `new T`** sets members, sets keys, or calls `Add`. One
  initializer does one of these. After `new T[]` it supplies the array elements, and `new T[n]`
  gives bounds. Jagged arrays repeat `[]`. An initializer after `Name =` or `[key] =` fills what is
  there already: `new T { Items = { 1, 2 } }`.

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
var ages = new Dictionary<string, int> { ["Ann"] = 30, ["Bob"] = 40 };
int? missing = null;
const int limit = 10;
int[] primes = { 2, 3, 5 };
var kind = 0;
switch ( x ) {
    case 1:
    case 2: kind = 1; break;
    default: kind = 2; break;
}
do { x++; } while ( x < limit );
var caught = try {
    int.Parse( "42" );
} catch ( FormatException ex ) {
    -ex.Message.Length;
} finally {
    fallback = 0;
};
```

## 6. Types

```ebnf
TypeName = ( QualifiedId [ '<' TypeList '>' ] | '(' TupleItem ',' TupleItem { ',' TupleItem } ')' ) [ '?' ] { '[' { ',' } ']' } ;
TupleItem = TypeName [ Identifier ] ;
TypeList = TypeName { ',' TypeName } ;
```

- **Built-in names:** `int`, `long`, `short`, `byte`, `sbyte`, `uint`, `ulong`, `ushort`,
  `nint`, `nuint`, `float`, `double`, `decimal`, `bool`, `char`, `string`, `object` and `void`.
- **Other names resolve in a fixed order,** the way C# resolves them. For a name `N`, the
  parser tries, in order:
  1. `U.N` for each namespace `U` from a `using` directive, in directive order.
  2. `System.N`, an implicit `using System`.
  3. `N` as written, matched against each referenced type's full name or simple name.
- **The first match wins.** So a bare `Console` is `System.Console` even though CoreLib also
  has a public `Internal.Console`. A name of your own that also exists as `System.N` needs a
  `using` for its namespace, or its full name.
- **Step 3 is order-dependent.** When two referenced types share a simple name and neither
  `using` nor `System` picks one, which one matches depends on assembly load order. Qualify
  the name or add a `using`.
- **Trailing segments are backtracked.** In `System.Math.PI`, the parser tries
  `System.Math.PI` as a type, then `System.Math`, and treats the rest as member access. Type
  arguments go with their segment: in `Tuple.Create<int>( 42 )`, `<int>` drops along with
  `Create` and becomes the method's type argument.
- **Static members need no instance.** `Math.PI`, `String.Empty` and `Console.Out` read a
  static field or property of the type.
- **The type must be referenced.** `Console` needs `System.Console.dll` in the host's
  references. Without it, step 3 finds `Internal.Console` instead, and member lookup fails.
- **Nested generics close cleanly.** `List<List<int>>` parses; the `>>` is not read as a
  shift there.
- **The type of a tuple** is written `( int, string )`, or `( int id, string name )` with names. After `as`, `as?`, `is` and `out`, name it
  instead: `ValueTuple<int, string>`.
- **Nullable value types** are written `int?` or `Nullable<int>`. After `as`, `as?` and `is`, a
  `?` starts a choice when an operand follows it, as in `x is int ? 1 : 2`.

```xs
var lists = new List<List<int>>();
var map = new Dictionary<string, List<int>>();
var maybe = new Nullable<int>( 3 );
int?[] some = { 1, null };
var pair = Tuple.Create<int, char>( 42, 'g' );
var tau = Math.PI * 2D;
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
| `Expression` | the keyword expressions | `ExtensionExpr` (section 5.5) | `;` after it, unless it ends with its own body (section 2.6) |
| `Terminated` | the terminated statements | `ExtensionTerminated` (section 4) | the extension reads its own `;` |

An extension may register a keyword the core already uses. The lookup tries the extension's
parser first and **falls back** to the core parser when it does not match, so an extension
narrows a keyword instead of replacing it. Yield-break works this way (section 7.1).

### 7.1 Standard extensions

`XsExtensions.Extensions()` in `Hyperbee.XS.Extensions` returns this set.

```ebnf
(* Expression extensions *)
WhileExpr      = 'while' '(' Expression ')' Statement ;
ForExpr        = 'for' '(' [ Expression ] ';' [ Expression ] ';' [ Expression { ',' Expression } ] ')' Statement ;
ForEachExpr    = 'foreach' '(' ( ( 'var' | TypeName ) Identifier | 'var' TupleNames | TupleTarget ) 'in' Expression ')' Statement ;
UsingExpr      = 'using' '(' ( 'var' | TypeName ) Identifier '=' Expression ')' Statement
               | 'using' ( 'var' | TypeName ) Identifier '=' Expression ';' ;
AsyncExpr      = 'async' '{' { ';' } { Statement } '}' ;
AwaitExpr      = 'await' Unary ;
EnumerableExpr = 'enumerable' '{' { ';' } { Statement } '}' ;
YieldExpr      = 'yield' Expression ;
InjectExpr     = 'inject' '<' TypeName '>' [ '::' QualifiedId ] ;
ConfigExpr     = 'config' [ '<' TypeName '>' ] '::' QualifiedId ;

(* Terminated extensions *)
DebugStmt      = 'debug' '(' [ Expression ] ')' ';' ;
YieldBreakStmt = 'break' ';' ;                       (* only where the nearest break target is an enumerable *)

(* Directive extensions *)
PackageDir     = 'package' QualifiedId [ ':' StringLiteral ] ';' ;   (* not in netstandard2.1 *)

(* Literal extensions *)
FormatLiteral  = '`' { FormatChar | Escape | '\`' | '{{' | '}}' | Hole } '`' ;     (* Hole is in section 2.4 *)
```

- **`PackageSourceParseExtension`** (`source "url";`) ships in the package but is not in the
  standard set. Add it to `XsConfig.Extensions` to use it.
- **Each part of a `for` can be left out.** Without a condition it repeats until something leaves it.
  Its initializer is a declaration, which is an expression, and its last part can hold several:
  `i++, j--`.
- **`using var x = ...;`** closes `x` when its block ends, whichever way that happens. Several close
  in reverse order. The variable can't be assigned again, and neither can the one of `using ( var x = ... )`. At the end of a script, or of a command in
  the interactive session, it closes too.
- **Each pass of a loop has its own variables**, from the condition of a `while`, `for` or `do`, from the
  last part of a `for`, and for the item of a `foreach`. A lambda that uses one keeps the value of its
  pass. All passes share only what the first part of a `for` declares. None of them exist after the loop.
- **`break` and `continue` work in `while`, `for` and `foreach`** as in C#. A `continue` in a
  `for` still runs the iteration expression.
- **`break` in an `enumerable` block** ends the enumeration, like C#'s `yield break`. Inside a
  loop in that block, `break` leaves the loop instead.
- **`config` and `inject` keys** are qualified identifiers. `config::a.b` reads the
  configuration key `a:b`.

```xs
var total = 0;
for ( var i = 0; i < 3; i++ ) total += i;
for ( var j = 0; j < 9; j++ ) {
    if ( j == 1 ) continue;
    if ( j == 4 ) break;
    total += j;
}
foreach ( var n in new int[] { 1, 2, 3 } ) total += n;
var w = 0;
while ( w < 3 ) w++;
var items = enumerable {
    yield 1;
    yield 2;
    break;
};
var message = `total = {total}, next = {total + 1}`;
{
    using var stream = new System.IO.MemoryStream();
    stream.WriteByte( 1 );
}
```

### 7.2 Interpolated strings

A backtick string is the `StringFormatParseExtension` literal. It follows the
rules of `$"..."` (section 2.4): each `{ ... }` holds an expression, with an optional width and
format, and the result is a `string`. A brace in the text is written twice, and `` \` `` is a
backtick. A single brace without its match is a syntax error, and so is a backtick string without
the extension.

## 8. Constraints the grammar does not express

- **Declare before use.** `Variable` matches only a name already declared in an enclosing
  scope. Redeclaring a name in the same scope fails with "The name 'x' is already declared".
- **A block may shadow an outer variable.** `var x = 1; { var x = 2; } x;` is `1`.
- **`++` and `--` need a target that can be assigned**: a variable, a member or an indexer.
- **The right side of `as` and `as?` must be a type.** Any other expression fails with
  "'as' needs a type after it".
- **A conversion that can lose data must be written out**, as in C#. `int x = 1.5;` fails. Write
  `(int) 1.5` or `1.5 as int`.
- **Chained comparison does not work.** `1 < 2 < 3` compares a `bool` with an `int` and fails.
- **`break` needs an enclosing loop or `switch`, and `continue` a loop.** Neither can leave a
  lambda.
- **`throw` takes an `Exception`.** Any other type fails with "Invalid throw argument". `throw;`
  needs a `catch` around it.
- **`catch` takes an `Exception` type.** `catch ( int x )` fails with "is not an exception".
- **A `catch` or a `case` that can never run is an error.** Either no value matches it, as in
  `> 5 and < 3`, or the ones before it take everything that it matches. They count together, so `_`
  after `true` and `false`, or after `> 5` and `<= 5`, never runs. Members count too, so
  `{ Length: 7 }` never runs after `{ Length: > 5 }`. A `default` that is never reached is accepted, with a warning.
- **A condition must be a `bool`**, in `if`, `while`, `do`, `for`, `when` and `? :`.
- **`goto` needs a label in the same script, lambda or `async` block**, and a label stands there once.
- **A jump can't enter a `try`, `using`, `foreach` or `enumerable` block.** It can leave all but the
  last. It can't enter a `catch`, or enter or leave a `finally`, unless the `try` waits or yields in
  an `async` or `enumerable` block. It can never enter or leave the condition of a `catch`.
- **A jump can't enter a value**, as in `goto a; x = { a: 5; };`. It can leave one.
- **A `switch` has one `default`**, and it is the last part.
- **An array with values needs no size.** `new int[2] { 1 }` fails, because the two don't match. A size
  that is given has to be a constant.
- **A backslash in text starts an escape**: `\0` `\a` `\b` `\f` `\n` `\r` `\t` `\v` `\'` `\"` `\\`, `\x` with one to
  four digits, or `\u` with four. Any other, as in `"\d"`, is a syntax error. Write `"\\d"` or `@"\d"`.
- **A format must be one that the type of the value has**, when that is a type of .NET. `$"{5:Q}"`
  is a syntax error.
- **`await` binds as tightly as a unary operator**, so `await f() + 1` is `( await f() ) + 1`.
- **`yield` needs an `enumerable` block**, which can't have a `return`. Its items take the type of
  the first one.
- **In an `async` block, the condition of a `catch` can't use `await`.**
- **An `if` has a value only when its branches have a common type.** `if ( c ) 1; else 2.5;` is a
  `double`. Without a common type the `if` still runs, and using its value is an error.
- **`x is T` is `false` when it can never be true**, such as `5 is string`. C# refuses to compile it. XS gives a warning.
- **Code that never runs and statements that do nothing are accepted**, as in `return 1; 2;` and `x == 2;`.
  They give a [warning](../warnings.html).
- **Constants that always fail are an error**: `1 / 0`, `1 % 0`, `decimal.MaxValue + 1` and `new int[-1]`.
  `1.0 / 0` is infinity, and `x / 0` with a variable gives a warning.

### Future

XS does not have this syntax yet. It is an error today.

| Syntax | Until then |
|---|---|
| Raw interpolated strings `$"""..."""` | `$"..."` |

## 9. Known defects

XS uses version 1.7.21 of Hyperbee.Expressions and version 1.7.17 of the Hyperbee expression compiler. No defect of
those versions is known that a script can reach. The packages bring them, so only a host that forces an older
version has the defects below.

Four limits remain:

- Expressions and blocks can be 800 levels deep, and functions, lambdas and `async` blocks 100. An `if` with
  a block takes two levels, so a chain of 390 `else if` fits. A deeper script is refused with a syntax error.
- Where .NET can't compile code while it runs, such as in an app with ahead-of-time compilation, there is only
  .NET's interpreter. It can't give a method the variable itself, so `Interlocked` and `Volatile` are refused there
  with a syntax error. `async` and `enumerable` blocks, anonymous objects and spans don't work there either.
  [Where .NET can't compile code](../running-scripts.html#where-net-cant-compile-code) lists the limits and says what
  to use instead.
- With .NET's interpreter, a library or package stays loaded after a script uses it, also when the host drops the
  script. A host that loads many of them should compile its scripts.
- With the .NET Standard build, XS can't load two different libraries with the same assembly name in one process.
  The second one gives the error "Assembly with same name is already loaded".

A host can choose .NET's interpreter with `Compile( preferInterpretation: true )`. A script that passes a variable
with `ref`, has a `catch` with a `when`, uses `Delegate.Combine` or a member of a delegate, or calls a method that
changes a struct inside another one, then compiles itself when it first runs, because the interpreter would give a wrong result. The same goes for a member of an `object`,
which can hold a delegate. That took 1 to 2 milliseconds for short scripts, once for each delegate. Other scripts run in
the interpreter.

With version 1.7.20 of Hyperbee.Expressions or older, an `async` block that ends without a value fails after an
`await` that gives one, as in `async { var x = await Task.FromResult( 1 ); Console.Write( x ); }`. The error is an
`InvalidCastException` or an `ArgumentException`. Let the block give a value, such as `true;` as its last statement.

With version 1.7.19 of Hyperbee.Expressions or older, a `foreach` over an `int[]` that is used as a `uint[]`, as in
`(uint[]) (object) numbers`, fails with an `InvalidCastException`. The same goes for other pairs of integers of one size.

With version 1.7.18 of Hyperbee.Expressions or older, `inject` and `fetch` in an `async` or `enumerable` block fail
with a `TypeAccessException` when the script runs. That happens when the host uses the Hyperbee compiler and a service
provider of a scope, such as the one of a web request. The .NET compiler runs them.

With version 1.7.17 of Hyperbee.Expressions or older, an item of a span can't be the value of a `yield` or an `await`,
as in `yield s[0];`. The script is refused with a syntax error. Put the item in a variable first.

The versions below are those of the compiler. With version 1.7.15 or older, a `try` inside the condition of a
`catch`, as in `catch when ( try { Check(); } catch { false; } )`, fails when the script is compiled. Put the `try`
in a function, and call that function in the condition.

With version 1.7.14 or older, more than about 1,000 calls in a
row, such as `s.Trim().Trim()...`, can end the process. How many fit depends on the stack of the thread. The
.NET compiler has this limit too. Use a loop, or a variable for a part of the calls.

With version 1.7.11 or older, the first two of these end the process:

- `new int[n]` when `n` is an `int?` or another nullable number. Write `new int[n.Value]`.
- An expression with more than about 1,000 operators in a row, such as `1 + 1 + 1 + ...`. In an `async` block
  this also needs version 1.7.17 of Hyperbee.Expressions.
- A lambda or function with more than 16 parameters and variables from outside together. The script is refused
  with an `ArgumentException` when it is compiled. Put some of the values in a tuple or an object.

With version 1.7.10 or older, `<` and `>` with a `NaN` count as `true` where they choose what runs next,
as in `if`, `? :`, `while` and a pattern: `double.NaN < 5.0 ? 1 : 2` is `1`, and should be `2`. These are
also wrong with those versions:

- `as` with a struct and an interface that it lacks, as in `5 as IDisposable`, gives a value that can't be
  used. It should throw an `InvalidCastException`.
- `-m`, `~m` and `!m` fail when `m` is a nullable struct and its operator gives another type.
- `m as decimal?` gives `0` when `m` is a nullable struct whose own conversion gives a `decimal?`.
- `( true ? a : b ).Change()` changes the variable `a` when it holds a struct and the script also has a loop
  or an `async` block. It should change a copy. A `switch` or `if` on a constant does the same.
- A number that a .NET method has as the default of an `object` parameter is a new object for each call.
- `x is void` fails. It should be `false`.

With version 1.7.9 or older, a lambda or function that reads the variable of a `for`, `foreach` or
`using` can see the wrong value or throw a `NullReferenceException`.

## 10. Keywords

XS has no reserved words. A keyword is recognised only where its lookup runs, and a declared
variable can shadow it. For example, after `var if = 5;`, the name `if` is the variable, and an
`if ( ... )` expression no longer parses.

| Keyword | Where recognised | Section |
|---|---|---|
| `using` | directive, at the start of a script | 3 |
| `break` `continue` `goto` `return` `throw` | start of a statement | 4 |
| `throw` | after `??`, in a choice, a lambda or a switch arm | 5.1 |
| `var` `const` `if` `else` `switch` `case` `default` `loop` `do` `while` `try` `catch` `finally` `new` `typeof` `nameof` `sizeof` `checked` `unchecked` `lock` | expression | 5.5 |
| `as` `as?` `is` `switch` `with` | after an operand | 5.1 |
| `and` `or` `not` `when` `_` | in a pattern | 5.2 |
| `when` | after `catch` and its type | 5.5 |
| `out` `ref` `in` | start of an argument, before a name | 5.3 |
| `true` `false` `null` | literal | 2.5 |
| `int` `long` `string` and the other built-in type names | type name | 6 |

The standard extensions add these:

| Keyword | Extension type | Section |
|---|---|---|
| `package` | Directive | 7.1 |
| `while` `for` `foreach` `in` `using` `async` `await` `enumerable` `yield` `inject` `config` | Expression | 7.1 |
| `debug` `break` | Terminated | 7.1 |

## 11. Verification

`DocSampleTests` in `test/Hyperbee.XS.Extensions.Tests` reads the pages of this documentation and
runs each fenced `xs` block with the standard extensions loaded. A block that stops working fails
the test, so the examples cannot drift from the parser. The test does not check the `ebnf` blocks
or the values that comments give.
