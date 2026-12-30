import { homedir } from 'node:os';
import * as path from 'node:path';

/** What a launch configuration says about the types that a script can use. */
export interface LaunchTypes {
    name: string;
    folder: string;
    application?: string;
    references: string[];
    packages: string[];
    configuration: boolean;
}

export interface Folder {
    name: string;
    path: string;
}

/**
 * Finds the launch configuration of a script: one that runs it by its name, or else one that runs the open file. Of
 * more than one, the first that names types counts.
 */
export function findLaunchTypes( file: string, folder: Folder | undefined, folders: Folder[], configurations: unknown ): { types: LaunchTypes, count: number } | undefined {
    const found = ( Array.isArray( configurations ) ? configurations : [] )
        .filter( item => item?.type === 'xs' && item.request === 'launch' && typeof item.program === 'string' )
        .map( item => ( { item, program: replace( item.program, file, folder, folders ) } ) )
        .filter( ( { item, program } ) => program !== undefined && isSame( path.resolve( replace( item.cwd, file, folder, folders ) ?? path.dirname( file ), program ), file ) )
        .map( ( { item } ) => ( { types: read( item, file, folder, folders ), isOwn: !/\$\{(file|relativeFile)/.test( item.program ) } ) )
        .filter( ( { types } ) => types.application || types.references.length || types.packages.length || types.configuration );

    const own = found.filter( item => item.isOwn );
    const best = own.length > 0 ? own : found;

    return best.length > 0 ? { types: best[ 0 ].types, count: best.length } : undefined;
}

function read( item: any, file: string, folder: Folder | undefined, folders: Folder[] ): LaunchTypes {
    const text = ( value: unknown ) => replace( value, file, folder, folders );
    const texts = ( value: unknown ) => ( Array.isArray( value ) ? value : [] ).map( text ).filter( value => value !== undefined );

    return {
        name: String( item.name ?? '' ),
        folder: text( item.cwd ) || path.dirname( file ),
        application: text( item.services?.assembly ) || undefined,
        references: texts( item.references ),
        packages: texts( item.packages ),
        configuration: texts( item.configuration ).length > 0
    };
}

const isSame = ( first: string, second: string ) => process.platform === 'linux' ? first === second : first.toLowerCase() === second.toLowerCase();

/** Fills in the variables of a launch configuration, or gives undefined when one is only known at the start. */
function replace( value: unknown, file: string, folder: Folder | undefined, folders: Folder[] ): string | undefined {
    if ( typeof value !== 'string' )
        return undefined;

    let isKnown = true;

    const text = value.replace( /\$\{([^}]*)\}/g, ( _, variable: string ) => {
        const found = find( variable );
        isKnown &&= found !== undefined;
        return found ?? '';
    } );

    return isKnown ? text : undefined;

    function find( variable: string ): string | undefined {
        const [ name, argument ] = variable.split( /:(.*)/s );

        switch ( name ) {
            case 'file': return file;
            case 'fileDirname': return path.dirname( file );
            case 'fileBasename': return path.basename( file );
            case 'fileBasenameNoExtension': return path.basename( file, path.extname( file ) );
            case 'relativeFile': return folder && path.relative( folder.path, file );
            case 'workspaceFolder': return argument === undefined ? folder?.path : folders.find( item => item.name === argument )?.path;
            case 'workspaceFolderBasename': return folder && path.basename( folder.path );
            case 'userHome': return homedir();
            case 'env': return process.env[ argument ] ?? '';
            case 'pathSeparator': case '/': return path.sep;
            default: return undefined;
        }
    }
}
