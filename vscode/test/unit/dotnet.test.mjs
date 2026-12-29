import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createRequire } from 'node:module';
import path from 'node:path';

const { candidates, findDotnet, hasRuntime } = createRequire( import.meta.url )( '../../out/dotnet.js' );

const runtimes = ( ...versions ) => versions.map( version => `Microsoft.NETCore.App ${version} [C:\\dotnet\\shared]` ).join( '\r\n' );

test( 'the setting is the only candidate when there is one', () => {
    assert.deepEqual( candidates( 'D:/net/dotnet.exe', { DOTNET_ROOT: 'C:/other' }, 'win32' ), [ 'D:/net/dotnet.exe' ] );
} );

test( 'a setting of only spaces is no setting', () => {
    assert.deepEqual( candidates( '  ', {}, 'linux' ), [ 'dotnet' ] );
} );

test( 'DOTNET_ROOT comes before the PATH', () => {
    assert.deepEqual( candidates( '', { DOTNET_ROOT: '/opt/net' }, 'linux' ), [ path.join( '/opt/net', 'dotnet' ), 'dotnet' ] );
    assert.deepEqual( candidates( undefined, { DOTNET_ROOT: '/opt/net' }, 'win32' ), [ path.join( '/opt/net', 'dotnet.exe' ), 'dotnet' ] );
} );

test( 'a runtime of version 10 or later will do', () => {
    assert.equal( hasRuntime( runtimes( '8.0.1', '10.0.16' ) ), true );
    assert.equal( hasRuntime( runtimes( '11.0.1' ) ), true );
    assert.equal( hasRuntime( runtimes( '10.0.0-rc.1' ) ), true );
} );

test( 'an older one, or another framework, will not', () => {
    assert.equal( hasRuntime( runtimes( '8.0.1', '9.0.10' ) ), false );
    assert.equal( hasRuntime( 'Microsoft.AspNetCore.App 10.0.1 [C:\\dotnet\\shared]' ), false );
    assert.equal( hasRuntime( '' ), false );
} );

test( 'the first candidate that has the runtime is taken', async () => {
    const asked = [];
    const run = async file => {
        asked.push( file );
        if ( file === 'dotnet' )
            return runtimes( '10.0.1' );
        throw new Error( 'ENOENT' );
    };

    assert.equal( await findDotnet( '', { DOTNET_ROOT: '/gone' }, 'linux', run ), 'dotnet' );
    assert.equal( asked.length, 2 );
} );

test( 'without a runtime, the message says what to do', async () => {
    await assert.rejects( findDotnet( '', {}, 'linux', async () => runtimes( '8.0.1' ) ), /\.NET 10.*xs\.dotnetPath/s );
    await assert.rejects( findDotnet( '/my/dotnet', {}, 'linux', async () => { throw new Error( 'ENOENT' ); } ), /\/my\/dotnet/ );
} );
