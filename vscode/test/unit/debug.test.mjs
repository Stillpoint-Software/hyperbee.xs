import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import Module, { createRequire } from 'node:module';

// The part of VS Code that debugging uses

const messages = [];
let provider;
let factory;

const vscode = {
    workspace: { isTrusted: true, getConfiguration: () => ( { get: () => process.execPath } ) },
    window: { activeTextEditor: undefined, showErrorMessage: async message => void messages.push( message ) },
    debug: {
        registerDebugConfigurationProvider: ( type, value ) => { provider = value; return {}; },
        registerDebugAdapterDescriptorFactory: ( type, value ) => { factory = value; return {}; }
    },
    DebugAdapterExecutable: class {
        constructor( command, args, options ) {
            Object.assign( this, { command, args, options } );
        }
    }
};

const load = Module._load;
Module._load = ( name, ...rest ) => name === 'vscode' ? vscode : load( name, ...rest );
createRequire( import.meta.url )( '../../out/debug.js' )
    .registerDebugger( { subscriptions: [], extensionPath: '/ext', asAbsolutePath: name => `/ext/${name}` } );

const editor = ( languageId, scheme = 'file' ) => ( { document: { languageId, uri: { scheme, fsPath: 'C:\\a\\b.xs' } } } );

function set( { trusted = true, active } = {} ) {
    vscode.workspace.isTrusted = trusted;
    vscode.window.activeTextEditor = active;
    messages.length = 0;
}

const session = { configuration: { program: '/a/b.xs' } };
const resolve = configuration => provider.resolveDebugConfiguration( undefined, configuration );

test( 'an empty configuration debugs the open script', async () => {
    set( { active: editor( 'xs' ) } );
    assert.deepEqual( await resolve( {} ), { type: 'xs', request: 'launch', name: 'Debug XS script', program: 'C:\\a\\b.xs' } );
} );

test( 'Run Without Debugging stays that', async () => {
    set( { active: editor( 'xs' ) } );
    assert.equal( ( await resolve( { noDebug: true } ) ).noDebug, true );
} );

test( 'a configuration of the user is left alone', async () => {
    set( { active: editor( 'xs' ) } );
    const mine = { type: 'xs', request: 'launch', name: 'mine', program: 'C:\\c.xs' };
    assert.deepEqual( await resolve( { ...mine } ), mine );
} );

test( 'without a script there is a message', async () => {
    for ( const active of [ undefined, editor( 'csharp' ) ] ) {
        set( { active } );
        assert.equal( await resolve( {} ), undefined );
        assert.match( messages.join(), /Open the XS script/ );
    }
} );

test( 'a script that was never saved gives a message', async () => {
    set( { active: editor( 'xs', 'untitled' ) } );
    assert.equal( await resolve( {} ), undefined );
    assert.match( messages.join(), /Save the script/ );
} );

test( 'a folder that is not trusted gets no debugging', async () => {
    set( { trusted: false, active: editor( 'xs' ) } );
    assert.equal( await resolve( {} ), undefined );
    assert.equal( await resolve( { type: 'xs', request: 'launch', name: 'mine', program: 'C:\\c.xs' } ), undefined );
    assert.match( messages.join(), /trust/ );
    await assert.rejects( factory.createDebugAdapterDescriptor( session ), /trust/ );
} );

test( 'a program that is not dotnet gives a message, and no adapter', async () => {
    set();
    await assert.rejects( factory.createDebugAdapterDescriptor( session ), /\.NET/ );
} );

// The adapter runs on .NET 10 when that is there, and an application that is built for a newer one can't load in it

const { rollForward } = createRequire( import.meta.url )( '../../out/debug.js' );

test( 'an application for a newer .NET gets the newest one', () => {
    const folder = mkdtempSync( path.join( tmpdir(), 'xs-unit-' ) );
    const program = path.join( folder, 'script.xs' );
    const build = target => writeFileSync( path.join( folder, 'MyApp.deps.json' ), JSON.stringify( { runtimeTarget: { name: target } } ) );
    const services = { assembly: 'MyApp.dll', method: 'MyApp.XsServices.Configure' };
    const newest = [ '--roll-forward', 'LatestMajor' ];

    try {
        assert.deepEqual( rollForward( { program, services } ), [] ); // no such application, and the adapter says so

        build( '.NETCoreApp,Version=v11.0' );
        assert.deepEqual( rollForward( { program, services } ), newest );
        assert.deepEqual( rollForward( { program: 'script.xs', cwd: folder, services } ), newest );
        assert.deepEqual( rollForward( { program: '/other/script.xs', services: { ...services, assembly: path.join( folder, 'MyApp.dll' ) } } ), newest );
        assert.deepEqual( rollForward( { program } ), [] );

        build( '.NETCoreApp,Version=v11.0/win-x64' );
        assert.deepEqual( rollForward( { program, services } ), newest );

        for ( const target of [ '.NETCoreApp,Version=v10.0', '.NETCoreApp,Version=v8.0', '.NETStandard,Version=v2.1/', undefined ] ) {
            build( target );
            assert.deepEqual( rollForward( { program, services } ), [], target );
        }

        for ( const wrong of [ 'MyApp.dll', null, {}, { assembly: 5 } ] )
            assert.deepEqual( rollForward( { program, services: wrong } ), [] );
    } finally {
        rmSync( folder, { recursive: true, force: true } );
    }
} );
