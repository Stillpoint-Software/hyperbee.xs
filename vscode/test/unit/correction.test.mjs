import assert from 'node:assert/strict';
import { test } from 'node:test';
import Module, { createRequire } from 'node:module';

// The breakpoints of VS Code, which are in two places: the list of the extension, and the window. The window reports
// each change later, and a breakpoint that the extension has removed in the meantime is in the list again until the
// report of its end comes. Here the test says when a report comes.

class SourceBreakpoint {
    static count = 0;

    constructor( location, enabled = true, condition, hitCondition, logMessage ) {
        Object.assign( this, { id: `${++SourceBreakpoint.count}`, location, enabled, condition, hitCondition, logMessage } );
    }
}

const document = { languageId: 'xs', version: 1, uri: 'file:///a.xs' };
const reports = [];
let list = [];
let changed;

const report = () => reports.shift()?.();

const vscode = {
    SourceBreakpoint,
    Location: class { constructor( uri, start ) { Object.assign( this, { uri, range: { start } } ); } },
    Position: class { constructor( line, character ) { Object.assign( this, { line, character } ); } },
    workspace: { isTrusted: true, textDocuments: [ document ] },
    window: { setStatusBarMessage: () => {} },
    commands: { executeCommand: () => new Promise( resolve => reports.push( resolve ) ).then( () => {} ) },
    debug: {
        get breakpoints() { return [ ...list ]; },
        onDidChangeBreakpoints: listener => { changed = listener; return {}; },
        addBreakpoints: points => {
            list.push( ...points );
            changed( { added: points, removed: [], changed: [] } );

            reports.push( () => {
                const back = points.filter( point => !list.includes( point ) );
                list.push( ...back );
                if ( back.length )
                    changed( { added: back, removed: [], changed: [] } );
            } );
        },
        removeBreakpoints: points => {
            list = list.filter( point => !points.includes( point ) );
            reports.push( () => list = list.filter( point => !points.includes( point ) ) );
        }
    }
};

const load = Module._load;
Module._load = ( name, ...rest ) => name === 'vscode' ? vscode : load( name, ...rest );
const { registerBreakpoints } = createRequire( import.meta.url )( '../../out/breakpoints.js' );

// A statement starts on line 4 only, or on line 3 when counted from 0

let whileFinding = () => {};

registerBreakpoints( { subscriptions: [] }, async ( _, lines ) => {
    whileFinding();
    return lines.map( line => line <= 3 ? 3 : null );
} );

const at = line => new SourceBreakpoint( new vscode.Location( document.uri, new vscode.Position( line - 1, 0 ) ) );
const lines = () => list.map( point => point.location.range.start.line + 1 ).join();
const turn = () => new Promise( resolve => setImmediate( resolve ) );

async function finish() {
    for ( let quiet = 0; quiet < 5; quiet++ ) {
        await turn();

        while ( reports.length ) {
            quiet = 0;
            report();
            await turn();
        }
    }
}

test( 'a breakpoint moves', async () => {
    list = [];
    vscode.debug.addBreakpoints( [ at( 2 ) ] );
    await finish();
    assert.equal( lines(), '4' );
} );

// A click is in the window first, and gets to the extension with the next report

const click = point => reports.push( () => {
    list.push( point );
    changed( { added: [ point ], removed: [], changed: [] } );
} );

test( 'one that comes back for a moment does not count', async () => {
    list = [];
    const first = at( 4 );
    vscode.debug.addBreakpoints( [ first ] );
    vscode.debug.removeBreakpoints( [ first ] );

    const end = reports.pop();
    click( at( 2 ) );
    reports.push( end );

    // The first one is back, and the click arrives before the report of its end

    report();
    report();
    assert.equal( lines(), '4,2' );

    await finish();
    assert.equal( lines(), '4' );
} );

test( 'a click on the statement itself counts while another one moves there', async () => {
    list = [];
    vscode.debug.addBreakpoints( [ at( 2 ) ] );
    report();

    const clicked = at( 4 );
    whileFinding = () => {
        whileFinding = () => {};
        click( clicked );
    };

    await finish();
    assert.deepEqual( list, [ clicked ] );
} );
