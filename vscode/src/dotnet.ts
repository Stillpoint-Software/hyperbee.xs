import { execFile } from 'node:child_process';
import * as os from 'node:os';
import * as path from 'node:path';

export const requiredVersion = 10;

export type Run = ( file: string ) => Promise<string>;

/** The places where the dotnet program can be. The one in the settings, when there is one, is the only one. */
export function candidates( setting: string | undefined, env: NodeJS.ProcessEnv, platform: NodeJS.Platform ): string[] {
    if ( setting?.trim() )
        return [ setting.trim() ];

    const program = platform === 'win32' ? 'dotnet.exe' : 'dotnet';

    return env.DOTNET_ROOT ? [ path.join( env.DOTNET_ROOT, program ), 'dotnet' ] : [ 'dotnet' ];
}

/** Whether the output of "dotnet --list-runtimes" has a runtime that is new enough. */
export function hasRuntime( list: string ): boolean {
    return [ ...list.matchAll( /^Microsoft\.NETCore\.App (\d+)\./gm ) ].some( match => Number( match[ 1 ] ) >= requiredVersion );
}

/** Finds a dotnet program that can run the programs of this extension. */
export async function findDotnet( setting: string | undefined, env = process.env, platform = process.platform, run: Run = listRuntimes ): Promise<string> {
    const files = candidates( setting, env, platform );

    for ( const file of files ) {
        try {
            if ( hasRuntime( await run( file ) ) )
                return file;
        } catch {
            // It is not there, or is something else
        }
    }

    throw new Error( `XS needs the .NET ${requiredVersion} runtime or later, and it was not found with ${files.map( file => `"${file}"` ).join( ' or ' )}. Install it, or set "xs.dotnetPath".` );
}

// Windows looks for a program in the current folder first, so that must not be the one of the user

function listRuntimes( file: string ): Promise<string> {
    return new Promise( ( resolve, reject ) =>
        execFile( file, [ '--list-runtimes' ], { cwd: os.homedir(), timeout: 15_000, windowsHide: true }, ( error, output ) => error ? reject( error ) : resolve( output ) ) );
}
