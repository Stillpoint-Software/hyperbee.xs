// Every sample of the documentation is highlighted right: each comment, text, number and keyword,
// and nothing that is none of these.

import assert from 'node:assert/strict';
import { test } from 'node:test';
import { tokenize } from './grammar.mjs';
import { classify } from './lexer.mjs';
import { samples } from './samples.mjs';

const always = new Set( `if else switch case default do while for foreach try catch finally break continue goto return throw
    using var const new typeof nameof sizeof checked unchecked lock is as true false null await yield
    int long short byte sbyte uint ulong ushort nint nuint float double decimal bool char string object void`.split( /\s+/ ) );

// These are also good names, so they are keywords only in their place
const sometimes = new Set( 'loop async enumerable with in out ref when and or not config inject debug package source'.split( ' ' ) );

test( 'there are samples', () => assert.ok( samples.length > 120, `only ${samples.length} samples were found` ) );

for ( const { name, text } of samples ) {
    test( name, () => {
        const { scopes, depth } = tokenize( text );
        const { kinds, words } = classify( text );
        const mistakes = [];

        assert.equal( depth, 1, 'something is still open at the end' );

        kinds.forEach( ( kind, at ) => {
            if ( text.slice( at - 2, at + 1 ) === 'as?' ) // one operator
                return;

            if ( kind === 'space' || text[at] === '\n' || text[at] === '.' && scopes[at].at( -1 ).startsWith( 'entity.name.type' ) ) // System.Linq is one name
                return;

            if ( kindOf( scopes[at] ) !== kind )
                mistakes.push( `${at} '${text[at]}' in "${text.split( '\n' )[text.slice( 0, at ).split( '\n' ).length - 1].trim()}": ${kind}, not ${scopes[at].join( ' ' )}` );
        } );

        for ( const word of words ) {
            const scope = scopes[word.start].at( -1 );
            const isKeyword = /^(keyword|storage|constant\.language)/.test( scope );

            if ( !word.isMember && sometimes.has( word.text ) )
                continue;

            if ( isKeyword !== ( always.has( word.text ) && !word.isMember ) )
                mistakes.push( `the word '${word.text}' is ${scope}` );
        }

        assert.deepEqual( mistakes, [] );
    } );
}

function kindOf( scopes ) {
    const last = scopes.at( -1 );
    const hole = scopes.lastIndexOf( 'meta.interpolation.xs' );
    const inner = scopes.slice( hole + 1 );

    if ( last.startsWith( 'constant.other.format' ) ) return 'format';
    if ( inner.some( scope => scope.startsWith( 'comment' ) ) ) return 'comment';
    if ( inner.some( scope => scope.startsWith( 'string' ) ) ) return 'string';
    if ( last.startsWith( 'constant.numeric' ) ) return 'number';
    if ( last === 'source.xs' || /^(keyword\.operator\.(?!expression|new)|punctuation|storage\.type\.function\.arrow|meta)/.test( last ) ) return 'mark';
    return 'word';
}
