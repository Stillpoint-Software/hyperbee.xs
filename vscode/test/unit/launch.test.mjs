import assert from 'node:assert/strict';
import { test } from 'node:test';
import path from 'node:path';
import { createRequire } from 'node:module';

const { findLaunchTypes } = createRequire( import.meta.url )( '../../out/launch.js' );

const root = path.resolve( '/work/shop' );
const file = path.join( root, 'scripts', 'price.xs' );
const folder = { name: 'shop', path: root };
const other = { name: 'other', path: path.resolve( '/work/other' ) };

const launch = ( name, more ) => ( { type: 'xs', request: 'launch', name, program: '${file}', ...more } );
const find = ( ...configurations ) => findLaunchTypes( file, folder, [ folder, other ], configurations );

test( 'the settings get their variables', () => {
    process.env.XS_TEST_NAME = 'Env';

    const { types, count } = find( launch( 'mine', {
        cwd: '${workspaceFolder}',
        services: { assembly: '${workspaceFolder}/bin/App.dll', method: 'A.B' },
        references: [ '${workspaceFolder:other}/a.dll', '${fileDirname}/${fileBasenameNoExtension}.dll', '${env:XS_TEST_NAME}.dll', '${command:pick}.dll', 5 ],
        packages: [ 'Humanizer.Core:2.14.1' ],
        configuration: [ 'appsettings.json' ]
    } ) );

    assert.equal( count, 1 );
    assert.deepEqual( types, {
        name: 'mine',
        folder: root,
        application: `${root}/bin/App.dll`,
        references: [ `${other.path}/a.dll`, `${path.dirname( file )}/price.dll`, 'Env.dll' ],
        packages: [ 'Humanizer.Core:2.14.1' ],
        configuration: true
    } );
} );

test( 'relative paths start at the folder of the script', () => {
    assert.equal( find( launch( 'mine', { packages: [ 'A' ] } ) ).types.folder, path.dirname( file ) );
} );

test( 'one that names the script comes first', () => {
    const found = find(
        launch( 'open file', { packages: [ 'A' ] } ),
        launch( 'another script', { program: '${workspaceFolder}/scripts/other.xs', packages: [ 'B' ] } ),
        launch( 'this script', { program: '${workspaceFolder}/scripts/price.xs', packages: [ 'C' ] } ) );

    assert.deepEqual( [ found.types.name, found.count ], [ 'this script', 1 ] );
} );

test( 'a relative program starts at cwd', () => {
    assert.equal( find( launch( 'mine', { program: 'price.xs', cwd: '${workspaceFolder}/scripts', packages: [ 'A' ] } ) ).types.name, 'mine' );
} );

test( 'of more than one, the first that names types counts', () => {
    const found = find( launch( 'plain' ), launch( 'first', { packages: [ 'A' ] } ), launch( 'second', { packages: [ 'B' ] } ) );
    assert.deepEqual( [ found.types.name, found.count ], [ 'first', 2 ] );
} );

test( 'others give nothing', () => {
    assert.equal( find( launch( 'plain' ) ), undefined );
    assert.equal( find( launch( 'attach', { request: 'attach', packages: [ 'A' ] } ) ), undefined );
    assert.equal( find( { ...launch( 'node', { packages: [ 'A' ] } ), type: 'node' } ), undefined );
    assert.equal( find( launch( 'asks', { program: '${input:script}', packages: [ 'A' ] } ) ), undefined );
    assert.equal( find( null, 'x', {} ), undefined );
    assert.equal( findLaunchTypes( file, undefined, [], undefined ), undefined );
} );

test( 'a script outside of a folder has no workspace folder', () => {
    const found = findLaunchTypes( file, undefined, [], [ launch( 'mine', { references: [ '${workspaceFolder}/a.dll', 'b.dll' ] } ) ] );
    assert.deepEqual( found.types.references, [ 'b.dll' ] );
} );
