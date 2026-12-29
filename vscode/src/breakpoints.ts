import * as vscode from 'vscode';
import { plan } from './breakpoint-plan';

/** Finds the line where a breakpoint on each line belongs, or undefined when that can't be told. */
export type FindLines = ( document: vscode.TextDocument, lines: number[] ) => Promise<( number | null )[] | undefined>;

const messageTime = 5000;

/**
 * Moves a breakpoint that is added where no statement starts to the next statement, as the debugger would when the
 * script runs. VS Code has no way to refuse one. Those that move because their text does are left alone.
 */
export function registerBreakpoints( context: vscode.ExtensionContext, findLines: FindLines ): void {
    let work = Promise.resolve();

    // One after the other, so that each sees what the last one did

    context.subscriptions.push( vscode.debug.onDidChangeBreakpoints( event => {
        const added = event.added.filter( point => point instanceof vscode.SourceBreakpoint );

        if ( added.length > 0 )
            work = work.then( () => correct( added, findLines ) ).catch( error => console.error( error ) );
    } ) );
}

const lineOf = ( point: vscode.SourceBreakpoint ) => point.location.range.start.line;

const pointsIn = ( document: vscode.TextDocument ) => vscode.debug.breakpoints.filter( ( point ): point is vscode.SourceBreakpoint =>
    point instanceof vscode.SourceBreakpoint && point.location.uri.toString() === document.uri.toString() );

// The list in the extension can be behind the window. A breakpoint that was added and removed here even comes back for a
// moment, when the window reports it. The window answers in order, so after an answer the list has all that it did before.

const catchUp = () => vscode.commands.executeCommand( 'setContext', 'xs.breakpoints', true );

async function correct( added: vscode.SourceBreakpoint[], findLines: FindLines ): Promise<void> {
    if ( !vscode.workspace.isTrusted )
        return;

    const asked = new Map( added.map( point => [ point.id, lineOf( point ) ] ) );

    for ( const document of vscode.workspace.textDocuments.filter( document => document.languageId === 'xs' ) ) {
        const isAsked = ( point: vscode.SourceBreakpoint ) => asked.get( point.id ) === lineOf( point );
        const lines = [ ...new Set( pointsIn( document ).filter( isAsked ).map( lineOf ) ) ];

        if ( lines.length === 0 )
            continue;

        const version = document.version;
        const found = await findLines( document, lines );
        await catchUp();

        // After an edit the lines are other ones

        if ( !found || document.version !== version )
            continue;

        const points = pointsIn( document );
        const isFound = ( point: vscode.SourceBreakpoint ) => isAsked( point ) && lines.includes( lineOf( point ) );
        const now = points.filter( isFound );
        const others = points.filter( point => !isFound( point ) ).map( lineOf );
        const changes = plan( now.map( lineOf ), now.map( point => found[ lines.indexOf( lineOf( point ) ) ] ), others );

        const removed = now.filter( ( _, i ) => changes[ i ] );

        if ( removed.length === 0 )
            continue;

        vscode.debug.removeBreakpoints( removed );
        vscode.debug.addBreakpoints( now.flatMap( ( point, i ) => {
            const line = changes[ i ]?.line;

            return line === undefined ? [] : [ new vscode.SourceBreakpoint(
                new vscode.Location( document.uri, new vscode.Position( line, 0 ) ), point.enabled, point.condition, point.hitCondition, point.logMessage ) ];
        } ) );

        const message = changes.filter( change => change ).at( -1 )!.message;
        vscode.window.setStatusBarMessage( `$(debug-breakpoint-unverified) ${message}`, messageTime );
    }
}
