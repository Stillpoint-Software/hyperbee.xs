import * as vscode from 'vscode';
import { LanguageClient, TransportKind } from 'vscode-languageclient/node';
import { registerBreakpoints } from './breakpoints';
import { registerDebugger, rollForward } from './debug';
import { findDotnet } from './dotnet';
import { findLaunchTypes, Folder } from './launch';

let client: LanguageClient | undefined;
let work: Promise<void> = Promise.resolve();
let status: vscode.LanguageStatusItem | undefined;
let runtime: string[] = [];

export async function activate( context: vscode.ExtensionContext ): Promise<void> {
    const restart = () => work = work.then( async () => {
        await stop();
        await start( context );
    } );

    context.subscriptions.push(
        vscode.commands.registerCommand( 'xs.restartServer', restart ),
        vscode.workspace.onDidGrantWorkspaceTrust( restart ),
        vscode.workspace.onDidChangeConfiguration( event => {
            if ( event.affectsConfiguration( 'xs.dotnetPath' ) || event.affectsConfiguration( 'launch' ) && needsOtherRuntime() )
                void restart();
            else if ( event.affectsConfiguration( 'launch' ) )
                vscode.workspace.textDocuments.filter( isScript ).forEach( document => void sendLaunchTypes( document ) );
        } ),
        vscode.window.onDidChangeActiveTextEditor( showLaunchTypes )
    );

    registerDebugger( context );
    registerBreakpoints( context, findBreakpointLines );
    await restart();
}

export async function deactivate(): Promise<void> {
    await work;
    await stop();
}

// The server loads the packages that a script names, which is code that can run. So a folder
// that the user doesn't trust only gets the highlighting, which needs no server.

async function start( context: vscode.ExtensionContext ): Promise<void> {
    if ( !vscode.workspace.isTrusted )
        return;

    try {
        const dotnet = await findDotnet( vscode.workspace.getConfiguration( 'xs' ).get<string>( 'dotnetPath' ) );
        runtime = findRuntime();

        client = new LanguageClient( 'xs', 'XS Language Server', {
            command: dotnet,
            args: [ ...runtime, context.asAbsolutePath( 'server/Hyperbee.XS.LanguageServer.dll' ) ],
            transport: TransportKind.stdio,
            options: { cwd: context.extensionPath } // Windows looks for a program here first
        }, {
            documentSelector: [ { language: 'xs', scheme: 'file' }, { language: 'xs', scheme: 'untitled' } ],
            middleware: {
                didOpen: ( document, next ) => {
                    // First, so that no error comes and goes. Nobody waits for it, or a question about the
                    // document could get to the server before the document does.
                    void sendLaunchTypes( document );
                    return next( document );
                }
            }
        } );

        await client.start();
        showLaunchTypes();
    } catch ( error ) {
        client = undefined;
        void showError( error instanceof Error ? error.message : String( error ) );
    }
}

// The types that launch.json gives a script

const isScript = ( document: vscode.TextDocument ) => document.languageId === 'xs' && document.uri.scheme === 'file';
const toFolder = ( folder: vscode.WorkspaceFolder ): Folder => ( { name: folder.name, path: folder.uri.fsPath } );

function findTypes( document: vscode.TextDocument ) {
    const folder = vscode.workspace.getWorkspaceFolder( document.uri );
    const configurations = vscode.workspace.getConfiguration( 'launch', document.uri ).get( 'configurations' );

    return findLaunchTypes( document.uri.fsPath, folder && toFolder( folder ), ( vscode.workspace.workspaceFolders ?? [] ).map( toFolder ), configurations );
}

async function sendLaunchTypes( document: vscode.TextDocument ): Promise<void> {
    if ( !client || !isScript( document ) )
        return;

    await client.sendNotification( 'xs/launchTypes', { uri: client.code2ProtocolConverter.asUri( document.uri ), types: findTypes( document )?.types ?? null } );
    showLaunchTypes();
}

function showLaunchTypes(): void {
    const document = vscode.window.activeTextEditor?.document;
    const found = client && document && isScript( document ) ? findTypes( document ) : undefined;

    status?.dispose();
    status = undefined;

    if ( !found )
        return;

    status = vscode.languages.createLanguageStatusItem( 'xs.launchTypes', { language: 'xs' } );
    status.name = 'XS types';
    status.text = `Types: ${found.types.name}`;
    status.detail = found.count > 1 ? `the first of ${found.count} configurations in launch.json for this script` : 'from launch.json';
    status.command = { command: 'workbench.action.debug.configure', title: 'Open launch.json' };
}

// An application that is built for a newer .NET than the server runs on can't be read there

function findRuntime(): string[] {
    const folders = vscode.workspace.workspaceFolders ?? [];
    const configurations = [ ...folders.map( folder => folder.uri ), undefined ].flatMap( ( uri, i ) => {
        const all = vscode.workspace.getConfiguration( 'launch', uri ).get( 'configurations' );
        const file = `${uri?.fsPath ?? '.'}/any.xs`;

        return ( Array.isArray( all ) ? all : [] )
            .map( item => findLaunchTypes( file, folders[ i ] && toFolder( folders[ i ] ), folders.map( toFolder ), [ { ...item, program: file } ] )?.types )
            .filter( types => types?.application );
    } );

    return configurations.map( types => rollForward( { cwd: types!.folder, services: { assembly: types!.application } } ) ).find( options => options.length > 0 ) ?? [];
}

const needsOtherRuntime = () => runtime.length === 0 && findRuntime().length > 0;

async function findBreakpointLines( document: vscode.TextDocument, lines: number[] ): Promise<( number | null )[] | undefined> {
    await work;

    const uri = client?.code2ProtocolConverter.asUri( document.uri );
    const answer = await client?.sendRequest<{ lines: ( number | null )[] | null }>( 'xs/breakpointLines', { uri, version: document.version, lines } );
    return answer?.lines ?? undefined;
}

async function stop(): Promise<void> {
    const last = client;
    client = undefined;

    try {
        await last?.dispose();
    } catch {
        // It had already stopped
    }
}

async function showError( message: string ): Promise<void> {
    if ( await vscode.window.showErrorMessage( message, 'Open Settings' ) )
        await vscode.commands.executeCommand( 'workbench.action.openSettings', 'xs.dotnetPath' );
}
