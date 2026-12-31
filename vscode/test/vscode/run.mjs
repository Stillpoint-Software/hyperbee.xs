// Runs suite.cjs inside the VS Code of this computer, with settings and extensions of its own. Once
// in a folder that is trusted and once in one that is not. VSCODE_PATH names another VS Code, and XS_EXTENSION the folder of another
// build of the extension, such as the one in a .vsix.

import { execFileSync, spawn } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname( fileURLToPath( import.meta.url ) );
const extension = process.env.XS_EXTENSION ?? path.resolve( here, '../..' );

const places = [
    process.env.VSCODE_PATH,
    path.join( process.env.LOCALAPPDATA ?? '', 'Programs/Microsoft VS Code/Code.exe' ),
    path.join( process.env.ProgramFiles ?? '', 'Microsoft VS Code/Code.exe' ),
    '/Applications/Visual Studio Code.app/Contents/MacOS/Electron',
    '/usr/share/code/code'
];

const code = places.find( place => place && existsSync( place ) );

if ( !code )
    throw new Error( 'VS Code was not found. Set VSCODE_PATH.' );

// The application whose services a script uses. It is built for the .NET that the adapter runs on and for a newer one.

const application = path.resolve( here, '../../../test/Hyperbee.XS.DebugAdapter.SampleHost' );
execFileSync( 'dotnet', [ 'build', application, '-c', 'Release', '-v', 'quiet', '--nologo' ], { stdio: 'inherit' } );

async function run( trust ) {
    const root = mkdtempSync( path.join( tmpdir(), 'xs-vscode-' ) );
    const workspace = path.join( root, 'workspace' );
    const results = path.join( root, 'results.txt' );
    const settings = path.join( root, 'data', 'User' );

    writeFileSync( results, '' );
    mkdirSync( workspace );
    mkdirSync( settings, { recursive: true } );
    // VS Code can send a command for the editor to the input of its chat, also when the chat is closed
    writeFileSync( path.join( settings, 'settings.json' ), JSON.stringify( {
        'chat.disableAIFeatures': true,
        'workbench.secondarySideBar.defaultVisibility': 'hidden',
        'security.workspace.trust.startupPrompt': 'never',
        'telemetry.telemetryLevel': 'off',
        'update.mode': 'none',
        'extensions.autoUpdate': false,
        'workbench.startupEditor': 'none'
    } ) );

    // Without this, a VS Code that started this one makes the new one act as Node or join it
    const env = Object.fromEntries( Object.entries( process.env ).filter( ( [ name ] ) => !/^(ELECTRON|VSCODE)_/.test( name ) ) );

    const child = spawn( code, [
        workspace,
        `--extensionDevelopmentPath=${extension}`,
        `--extensionTestsPath=${path.join( here, 'suite.cjs' )}`,
        `--user-data-dir=${path.join( root, 'data' )}`,
        `--extensions-dir=${path.join( root, 'extensions' )}`,
        '--skip-welcome', '--skip-release-notes', '--disable-gpu', '--no-sandbox',
        ...( trust ? [ '--disable-workspace-trust' ] : [] )
    ], { env: { ...env, XS_TRUST: String( trust ), XS_RESULTS: results, XS_APPLICATION: path.join( application, 'bin', 'Release' ) }, stdio: [ 'ignore', 'pipe', 'pipe' ] } );

    const stop = setTimeout( () => child.kill(), 240_000 );

    let output = '';
    child.stdout.on( 'data', data => output += data );
    child.stderr.on( 'data', data => output += data );

    const result = await new Promise( resolve => child.on( 'exit', resolve ) );
    clearTimeout( stop );

    const report = readFileSync( results, 'utf8' );
    console.log( report );

    if ( !report )
        console.log( `The window ended with ${result}.\n${output.slice( -3000 )}` );

    rmSync( root, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 } );
    return result === 0;
}

const passed = await Promise.all( [ run( true ), run( false ) ] );
process.exitCode = passed.every( Boolean ) ? 0 : 1;
