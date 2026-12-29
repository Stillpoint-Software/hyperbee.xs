// The xs samples of the documentation.

import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath( new URL( '../../../', import.meta.url ) );

// XS_DOCS names another copy of the docs, such as the one of a branch that is not merged yet.
const docs = process.env.XS_DOCS ?? join( root, 'docs/site' );

export const samples = pages( docs ).flatMap( readSamples );

function pages( folder ) {
    return readdirSync( folder ).flatMap( name => {
        const path = join( folder, name );
        return statSync( path ).isDirectory() ? pages( path ) : name.endsWith( '.md' ) ? [ path ] : [];
    } );
}

function readSamples( path ) {
    const lines = readFileSync( path, 'utf8' ).replaceAll( '\r\n', '\n' ).split( '\n' );
    const found = [];
    let start = -1;

    lines.forEach( ( line, i ) => {
        if ( start < 0 && line.trim() === '```xs' ) start = i + 1;
        else if ( start >= 0 && line.trim() === '```' ) {
            found.push( { name: `${relative( root, path ).replaceAll( '\\', '/' )}:${start + 1}`, text: lines.slice( start, i ).join( '\n' ) } );
            start = -1;
        }
    } );

    return found;
}
