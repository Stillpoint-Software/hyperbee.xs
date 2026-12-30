import { readFileSync } from 'node:fs';
import * as path from 'node:path';
import * as vscode from 'vscode';
import { findDotnet, requiredVersion } from './dotnet';

const untrusted = 'Debugging runs the script, so it needs a folder that you trust.';

export function registerDebugger( context: vscode.ExtensionContext ): void {
    context.subscriptions.push(
        vscode.debug.registerDebugConfigurationProvider( 'xs', { resolveDebugConfiguration } ),
        vscode.debug.registerDebugAdapterDescriptorFactory( 'xs', {
            createDebugAdapterDescriptor: session => createAdapter( context, session.configuration )
        } )
    );
}

// Without a launch.json the configuration is empty, and F5 debugs the open script

async function resolveDebugConfiguration(
    _folder: vscode.WorkspaceFolder | undefined,
    configuration: vscode.DebugConfiguration
): Promise<vscode.DebugConfiguration | undefined> {

    if ( !vscode.workspace.isTrusted )
        return refuse( untrusted );

    if ( configuration.type || configuration.request || configuration.name )
        return configuration;

    const document = vscode.window.activeTextEditor?.document;

    if ( document?.languageId !== 'xs' )
        return refuse( 'Open the XS script to debug.' );

    if ( document.uri.scheme !== 'file' )
        return refuse( 'Save the script to a file to debug it.' );

    // What is given for Run Without Debugging stays

    return { ...configuration, type: 'xs', request: 'launch', name: 'Debug XS script', program: document.uri.fsPath };
}

async function createAdapter( context: vscode.ExtensionContext, configuration: vscode.DebugConfiguration ): Promise<vscode.DebugAdapterDescriptor> {
    if ( !vscode.workspace.isTrusted )
        throw new Error( untrusted );

    const dotnet = await findDotnet( vscode.workspace.getConfiguration( 'xs' ).get<string>( 'dotnetPath' ) );

    return new vscode.DebugAdapterExecutable(
        dotnet,
        [ ...rollForward( configuration ), context.asAbsolutePath( 'debugAdapter/Hyperbee.XS.DebugAdapter.dll' ) ],
        { cwd: context.extensionPath } // Windows looks for a program here first
    );
}

/**
 * The options that let the adapter load the application in the "services" setting. The adapter runs on the
 * oldest .NET that it can, and an application that is built for a newer one doesn't load there.
 */
export function rollForward( configuration: Record<string, any> ): string[] {
    try {
        const folder = configuration.cwd || path.dirname( configuration.program );
        const file = path.resolve( folder, configuration.services.assembly ).replace( /\.\w+$/, '.deps.json' );
        const target: string = JSON.parse( readFileSync( file, 'utf8' ) ).runtimeTarget.name;
        const version = Number( target.match( /^\.NETCoreApp,Version=v(\d+)/ )?.[ 1 ] );

        return version > requiredVersion ? [ '--roll-forward', 'LatestMajor' ] : [];
    } catch {
        return []; // There is no application, or the adapter says what is wrong with it
    }
}

function refuse( message: string ): undefined {
    void vscode.window.showErrorMessage( message );
    return undefined;
}
