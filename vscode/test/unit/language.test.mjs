// What the editor does with brackets, words and new lines.

import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const settings = JSON.parse( readFileSync( new URL( '../../language-configuration.json', import.meta.url ), 'utf8' ) );
const words = text => text.match( new RegExp( settings.wordPattern, 'g' ) );

// Completion replaces the whole word at the caret, so "1..one" has to be two words

const texts = [
    [ 'numbers[1..one]', [ 'numbers', '1', 'one' ] ],
    [ 'numbers[..one]', [ 'numbers', 'one' ] ],
    [ '5.ToString()', [ '5', 'ToString' ] ],
    [ '1.5 + 0xFF_FF + 12.50M', [ '1.5', '0xFF_FF', '12.50M' ] ],
    [ 'person.name', [ 'person', 'name' ] ],
    [ '$x + _y', [ '$x', '_y' ] ]
];

for ( const [ text, expected ] of texts )
    test( `the words of ${text}`, () => assert.deepEqual( words( text ), expected ) );

const lines = [
    [ 'int Twice( int x ) {', true ],
    [ 'var all = [', true ],
    [ 'var person = (', true ],
    [ 'var next = order with {', true ],
    [ 'lock ( gate ) {', true ],
    [ 'new Order { Customer = {', true ],
    [ 'checked {', true ],
    [ 'var all = [1, 2];', false ],
    [ 'var ( a, b ) = ( 1, 2 );', false ],
    [ 'int Twice( int x ) => x * 2;', false ],
    [ 'numbers[^1];', false ]
];

for ( const [ line, isMore ] of lines )
    test( `the line after ${line}`, () => assert.equal( new RegExp( settings.indentationRules.increaseIndentPattern ).test( line ), isMore ) );

for ( const line of [ '}', '    ];', ');' ] )
    test( `${line} goes back`, () => assert.ok( new RegExp( settings.indentationRules.decreaseIndentPattern ).test( line ) ) );
