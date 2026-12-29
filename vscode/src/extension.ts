import * as vscode from 'vscode';
import { LanguageClient, TransportKind } from 'vscode-languageclient/node';
import { registerBreakpoints } from './breakpoints';
import { registerDebugger } from './debug';
import { findDotnet } from './dotnet';

let client: LanguageClient | undefined;
let work: Promise<void> = Promise.resolve();

export async function activate( context: vscode.ExtensionContext ): Promise<void> {
    const restart = () => work = work.then( async () => {
        await stop();
        await start( context );
    } );

    context.subscriptions.push(
        vscode.commands.registerCommand( 'xs.restartServer', restart ),
        vscode.workspace.onDidGrantWorkspaceTrust( restart ),
        vscode.workspace.onDidChangeConfiguration( event => {
            if ( event.affectsConfiguration( 'xs.dotnetPath' ) )
                void restart();
        } )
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

        client = new LanguageClient( 'xs', 'XS Language Server', {
            command: dotnet,
            args: [ context.asAbsolutePath( 'server/Hyperbee.XS.LanguageServer.dll' ) ],
            transport: TransportKind.stdio,
            options: { cwd: context.extensionPath } // Windows looks for a program here first
        }, {
            documentSelector: [ { language: 'xs', scheme: 'file' }, { language: 'xs', scheme: 'untitled' } ]
        } );

        await client.start();
    } catch ( error ) {
        client = undefined;
        void showError( error instanceof Error ? error.message : String( error ) );
    }
}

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
