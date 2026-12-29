import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

// What the documentation site says about the extension has to be what package.json has

const page = readFileSync( new URL( '../../../docs/site/vscode.md', import.meta.url ), 'utf8' ).replaceAll( '\r\n', '\n' );
const extension = JSON.parse( readFileSync( new URL( '../../package.json', import.meta.url ), 'utf8' ) );
const { launch } = extension.contributes.debuggers[ 0 ].configurationAttributes;

test( 'the page has every launch setting', () => {
    const names = [ ...page.matchAll( /^\| `(\w+)` +\|/gm ) ].map( match => match[ 1 ] );
    assert.deepEqual( names.sort(), Object.keys( launch.properties ).sort() );
} );

test( 'the launch.json of the page has settings that exist', () => {
    const { configurations } = JSON.parse( page.match( /^```json\n(.*?)^```/ms )[ 1 ] );
    const known = [ 'type', 'request', 'name', ...Object.keys( launch.properties ) ];

    for ( const configuration of configurations ) {
        assert.deepEqual( Object.keys( configuration ).filter( name => !known.includes( name ) ), [] );
        assert.deepEqual( launch.required.filter( name => !( name in configuration ) ), [] );
    }
} );

test( 'the page has the settings, the command and the version of VS Code', () => {
    for ( const name of Object.keys( extension.contributes.configuration.properties ) )
        assert.ok( page.includes( `\`${name}\`` ), name );

    for ( const { category, title } of extension.contributes.commands )
        assert.ok( page.includes( `**${category}: ${title}**` ), title );

    assert.ok( page.includes( `Visual Studio Code ${extension.engines.vscode.match( /\d+\.\d+/ )[ 0 ]} or later` ) );
} );
