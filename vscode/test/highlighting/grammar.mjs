// Loads the grammar the way VS Code does.

import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';

const require = createRequire( import.meta.url );
const oniguruma = require( 'vscode-oniguruma' );
const textmate = require( 'vscode-textmate' );

const root = new URL( '../../', import.meta.url );

await oniguruma.loadWASM( readFileSync( require.resolve( 'vscode-oniguruma/release/onig.wasm' ) ) );

const registry = new textmate.Registry( {
    onigLib: Promise.resolve( {
        createOnigScanner: patterns => new oniguruma.OnigScanner( patterns ),
        createOnigString: text => new oniguruma.OnigString( text )
    } ),
    loadGrammar: async scope => {
        if ( scope !== 'source.xs' )
            return null;

        const file = new URL( 'syntaxes/xs.tmLanguage.json', root );
        return textmate.parseRawGrammar( readFileSync( file, 'utf8' ), 'xs.tmLanguage.json' );
    }
} );

const grammar = await registry.loadGrammar( 'source.xs' );

/** The scopes of every character, by offset, and how many scopes are still open at the end. */
export function tokenize( text ) {
    const scopes = new Array( text.length ).fill( null );
    let state = textmate.INITIAL;
    let offset = 0;

    for ( const line of text.split( '\n' ) ) {
        const result = grammar.tokenizeLine( line, state );
        state = result.ruleStack;

        for ( const token of result.tokens )
            scopes.fill( token.scopes, offset + token.startIndex, offset + Math.min( token.endIndex, line.length ) );

        offset += line.length + 1;
    }

    return { scopes, depth: state.depth };
}

/** The innermost scope of a piece of text, without the ".xs" at the end. */
export function scopeOf( text, part, occurrence = 0 ) {
    let at = text.indexOf( part );

    for ( let i = 0; i < occurrence; i++ )
        at = text.indexOf( part, at + 1 );

    if ( at < 0 )
        throw new Error( `"${part}" is not in the text.` );

    const { scopes } = tokenize( text );
    const names = new Set( scopes.slice( at, at + part.length ).map( found => found.at( -1 ) ) );

    return [ ...names ].join( ' ' ).replaceAll( '.xs', '' );
}
