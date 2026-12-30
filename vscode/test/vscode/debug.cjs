// The tests of debugging, which run inside VS Code in a folder that is trusted. They use the commands
// behind the keys, and look at the messages between VS Code and the adapter.

const assert = require( 'node:assert/strict' );
const path = require( 'node:path' );
const vscode = require( 'vscode' );

const script = `var twice = ( int x ) => {
    var y = x * 2;
    return y;
};
var numbers = new int[] { 3, 4 };
var a = twice( 5 );
a = twice( a );
Console.WriteLine( $"a is {a}" );
a;
`;

// Each of the newer forms, with the lines where a step into everything stops

const newer = `var total = Sum( 1 );
var p = ( id: 1, name: "a" );
var ( x, y ) = ( p.id, 2 );
List<int> l = [x, .. new[] { 3, 4 }, y];
var o = new { Count = l.Count, Last = l[^1] };
int Sum( int from, int to = 3 )
{
    var sum = 0;
    for ( var i = from; i <= to; i++ ) sum += i;
    return sum;
}
var gate = new object();
lock ( gate ) { total += o.Last; }
var fs = new List<Func<int>>();
foreach ( var i in l.ToArray()[1..3] ) fs.Add( () => i * 10 );
total += checked( fs[0]() + fs[1]() );
if ( l is [1, .., var last] ) { total += last; }
( total + x, o with { Count = 0 } );
`;

// Lines of each kind that a breakpoint can be set on

const places = `var a = 1;

// comment
var b = a
    + 1;
if ( b > 1 )
{
    a = 3;
}
var f = ( int x ) =>
    x + 1;
f( a );
// end
`;

exports.create = ( { until, problems, complete } ) => {
    const folder = vscode.workspace.workspaceFolders[ 0 ].uri;
    const messages = [];

    vscode.debug.registerDebugAdapterTrackerFactory( 'xs', {
        createDebugAdapterTracker: () => ( {
            onWillReceiveMessage: message => messages.push( message ),
            onDidSendMessage: message => messages.push( message )
        } )
    } );

    const events = name => messages.filter( message => message.type === 'event' && message.event === name );
    const answers = command => messages.filter( message => message.type === 'response' && message.command === command && message.success );
    const output = category => events( 'output' ).filter( event => event.body.category === category ).map( event => event.body.output ).join( '' );

    async function write( name, content ) {
        const uri = vscode.Uri.joinPath( folder, name );
        await vscode.workspace.fs.writeFile( uri, Buffer.from( content ) );
        const document = await vscode.workspace.openTextDocument( uri );
        await vscode.window.showTextDocument( document );
        return { document };
    }

    const breakAt = ( document, ...lines ) => vscode.debug.addBreakpoints( lines.map( line =>
        new vscode.SourceBreakpoint( new vscode.Location( document.uri, new vscode.Position( line - 1, 0 ) ) ) ) );

    const lines = () => vscode.debug.breakpoints.map( point => point.location.range.start.line + 1 ).sort( ( a, b ) => a - b ).join();

    // The window can be busy for longer than any fixed time. It answers in order, so after an answer it has done what was
    // asked before, and has reported it. A breakpoint that was added and removed is in the list again until then.

    const catchUp = () => vscode.commands.executeCommand( 'setContext', 'xs.test', true );

    async function settle() {
        for ( let i = 0; i < 3; i++ ) {
            await catchUp();
            await new Promise( resolve => setTimeout( resolve, 250 ) );
        }

        await catchUp();
    }

    async function clear() {
        vscode.debug.removeBreakpoints( vscode.debug.breakpoints );
        await catchUp();
        await until( () => vscode.debug.breakpoints.length === 0, 'no breakpoints' );
    }

    // What VS Code shows as the place where the script stopped

    async function calls() {
        const session = vscode.debug.activeDebugSession;
        const { stackFrames } = await session.customRequest( 'stackTrace', { threadId: 1 } );
        return stackFrames;
    }

    const describe = frames => frames.map( frame => `${frame.name} ${frame.line}` ).join( ' < ' );

    async function act( command ) {
        const count = events( 'stopped' ).length;
        await vscode.commands.executeCommand( `workbench.action.debug.${command}` );
        await until( () => events( 'stopped' ).length > count, `a stop after ${command}` );
        await until( () => vscode.debug.activeStackItem?.frameId !== undefined, 'the frame' );
        return describe( await calls() );
    }

    async function end() {
        await vscode.debug.stopDebugging();
        await until( () => !vscode.debug.activeDebugSession, 'the end' );
        await clear();
        messages.length = 0;
    }

    const test = body => async () => {
        messages.length = 0;
        try {
            await body();
        } finally {
            await end();
        }
    };

    return {
        'F5 debugs the open script without a launch.json': test( async () => {
            const { document } = await write( 'debug.xs', script );
            breakAt( document, 6 );

            assert.equal( await act( 'start' ), '(script) 6' );
            assert.equal( vscode.debug.activeDebugSession.type, 'xs' );

            // The steps

            assert.equal( await act( 'stepInto' ), 'twice 2 < (script) 6' );
            assert.equal( await act( 'stepOver' ), 'twice 3 < (script) 6' );
            assert.equal( await act( 'stepOut' ), '(script) 7' );
            assert.equal( await act( 'stepOver' ), '(script) 8' );

            // VS Code goes to the place

            await until( () => vscode.window.activeTextEditor?.selection.active.line === 7, 'the line in the editor' );

            await vscode.commands.executeCommand( 'workbench.action.debug.continue' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );
            assert.match( output( 'stdout' ), /^a is 20\r?\n$/ );
            assert.equal( output( 'console' ), 'Result: 20\n' );
            assert.equal( events( 'exited' )[ 0 ].body.exitCode, 0 );
        } ),

        'variables, a watch and a changed variable': test( async () => {
            const { document } = await write( 'values.xs', script );
            breakAt( document, 7 );

            // The debug view asks for the variables and the watches itself

            await vscode.commands.executeCommand( 'workbench.view.debug' );
            await act( 'start' );
            await until( () => answers( 'variables' ).length, 'the variables' );

            const shown = answers( 'variables' )[ 0 ].body.variables.map( item => `${item.name}=${item.value}` ).sort();
            assert.deepEqual( shown, [ 'a=10', 'numbers=int[2]', 'twice=Func<int, int>' ] );

            // Add to Watch, from the menu of a variable

            const a = answers( 'variables' )[ 0 ].body.variables.find( item => item.name === 'a' );
            await vscode.commands.executeCommand( 'workbench.debug.action.focusWatchView' );
            await vscode.commands.executeCommand( 'debug.addToWatchExpressions', { variable: a } );
            await until( () => answers( 'evaluate' ).length, 'the value of the watch' );
            assert.equal( answers( 'evaluate' )[ 0 ].body.result, '10' );

            // Below a value

            const session = vscode.debug.activeDebugSession;
            const { scopes } = await session.customRequest( 'scopes', { frameId: ( await calls() )[ 0 ].id } );
            const numbers = answers( 'variables' )[ 0 ].body.variables.find( item => item.name === 'numbers' );
            const { variables } = await session.customRequest( 'variables', { variablesReference: numbers.variablesReference } );
            assert.deepEqual( variables.map( item => item.value ), [ '3', '4' ] );

            // A change counts for the script

            await session.customRequest( 'setVariable', { variablesReference: scopes[ 0 ].variablesReference, name: 'a', value: '50' } );
            await vscode.commands.executeCommand( 'workbench.action.debug.continue' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );
            assert.equal( output( 'console' ), 'Result: 100\n' );
        } ),

        'the newer syntax has no errors, stops at each statement, and shows its values': test( async () => {
            const { document } = await write( 'newer.xs', newer );

            // The checker is done when it has an error for a later mistake

            const edit = new vscode.WorkspaceEdit();
            edit.insert( document.uri, new vscode.Position( document.lineCount - 1, 0 ), 'total.Wrong;\n' );
            await vscode.workspace.applyEdit( edit );
            await until( () => problems( document ).some( problem => /Wrong/.test( problem.message ) ), 'the mistake' );
            assert.deepEqual( problems( document ).map( problem => problem.range.start.line ), [ document.lineCount - 2 ] );

            // Not with "undo", which can go to the chat box of VS Code: it can count as focused next to the editor

            const back = new vscode.WorkspaceEdit();
            back.delete( document.uri, document.lineAt( document.lineCount - 2 ).rangeIncludingLineBreak );
            await vscode.workspace.applyEdit( back );
            assert.equal( document.getText(), newer );
            await until( () => problems( document ).length === 0, 'no errors' );
            await document.save();

            breakAt( document, 1 );
            const stops = [ await act( 'start' ) ];

            for ( let i = 0; i < 10; i++ )
                stops.push( await act( 'stepInto' ) );

            assert.deepEqual( stops, [
                '(script) 1', 'Sum 8 < (script) 1', 'Sum 9 < (script) 1', 'Sum 9 < (script) 1', 'Sum 9 < (script) 1', 'Sum 9 < (script) 1', 'Sum 10 < (script) 1',
                '(script) 2', '(script) 3', '(script) 4', '(script) 5'
            ] );

            vscode.debug.removeBreakpoints( vscode.debug.breakpoints );
            breakAt( document, 18 );
            await act( 'continue' );

            const session = vscode.debug.activeDebugSession;
            const frameId = ( await calls() )[ 0 ].id;
            const { scopes } = await session.customRequest( 'scopes', { frameId } );
            const { variables } = await session.customRequest( 'variables', { variablesReference: scopes[ 0 ].variablesReference } );
            const shown = name => { const item = variables.find( item => item.name === name ); return `${item.type}: ${item.value}`; };

            assert.equal( shown( 'p' ), '(int id, string name): (1, "a")' );
            assert.equal( shown( 'l' ), 'List<int>: List<int> (Count = 4)' );
            assert.equal( shown( 'o' ), '<anonymous type: int Count, int Last>: { Count = 4, Last = 2 }' );
            assert.equal( shown( 'Sum' ), 'Func<int, int, int>: Func<int, int, int>' );

            const watch = async expression => ( await session.customRequest( 'evaluate', { expression, frameId, context: 'watch' } ) ).result;

            assert.equal( await watch( 'p.name' ), '"a"' );
            assert.equal( await watch( 'l[^2]' ), '4' );
            assert.equal( await watch( 'Sum( from: 2 )' ), '5' );

            await vscode.commands.executeCommand( 'workbench.action.debug.continue' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );
            const debugged = output( 'console' );
            assert.match( debugged, /^Result: \(81, / );

            // The same without the debugger

            messages.length = 0;
            await until( () => !vscode.debug.activeDebugSession, 'the end' );
            await vscode.commands.executeCommand( 'workbench.action.debug.run' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );
            assert.equal( output( 'console' ), debugged );
        } ),

        'config and inject get what the launch settings name': test( async () => {
            const { document } = await write( 'services.xs', 'var orders = inject<SampleHost.Core.IOrders>;\nvar name = config::Shop.Name;\nname + orders.Name + Environment.Version.Major;\n' );
            await write( 'shop.json', '{ "name": "file", "Shop": { "Name": "shop " } }' );
            await vscode.window.showTextDocument( document );

            const start = settings => vscode.debug.startDebugging( vscode.workspace.workspaceFolders[ 0 ], { type: 'xs', request: 'launch', name: 'services', program: '${file}', ...settings } );

            for ( const [ framework, version ] of [ [ 'net10.0', '10' ], [ 'net11.0', '11' ] ] ) {
                messages.length = 0;
                breakAt( document, 3 );

                assert.ok( await start( {
                    configuration: [ '${workspaceFolder}/shop.json' ],
                    services: { assembly: path.join( process.env.XS_APPLICATION, framework, 'Hyperbee.XS.DebugAdapter.SampleHost.dll' ), method: 'SampleHost.XsServices.ConfigureFromSettings' }
                } ) );

                await until( () => events( 'stopped' ).length, 'the stop' );
                await until( () => vscode.debug.activeStackItem?.frameId !== undefined, 'the frame' );

                const watch = await vscode.debug.activeDebugSession.customRequest( 'evaluate', { expression: 'orders.Count( 2 )', frameId: vscode.debug.activeStackItem.frameId, context: 'watch' } );
                assert.equal( watch.result, '42' );

                await vscode.commands.executeCommand( 'workbench.action.debug.continue' );
                await until( () => events( 'terminated' ).length, 'the end of the script' );
                assert.equal( output( 'console' ), `Result: shop file${version}\n` );
                assert.match( output( 'stdout' ), /Disposed file\./ );
                await until( () => !vscode.debug.activeDebugSession, 'the end' );
                vscode.debug.removeBreakpoints( vscode.debug.breakpoints );
            }
        } ),

        'the editor knows the types that launch.json names': test( async () => {
            const { document } = await write( 'types.xs', 'var orders = inject<SampleHost.Core.IOrders>;\norders.Count( 2 );\norders.\n' );
            const file = vscode.Uri.joinPath( folder, '.vscode', 'launch.json' );
            const messages = () => problems( document ).map( problem => problem.message ).join( '\n' );

            await until( () => messages().includes( 'SampleHost' ), 'the error' );

            // The second application is built for a newer .NET, so the server starts again for it

            for ( const framework of [ 'net10.0', 'net11.0' ] ) {
                const configurations = [ { type: 'xs', request: 'launch', name: 'types', program: '${file}', services: { assembly: path.join( process.env.XS_APPLICATION, framework, 'Hyperbee.XS.DebugAdapter.SampleHost.dll' ), method: 'SampleHost.XsServices.Configure' } } ];
                await vscode.workspace.fs.writeFile( file, Buffer.from( JSON.stringify( { version: '0.2.0', configurations } ) ) );

                await until( () => problems( document ).length === 1 && !messages().includes( 'SampleHost' ), `the types for ${framework}: ${messages()}` ); // the line without a member
                await until( async () => ( await complete( document, new vscode.Position( 2, 7 ) ) ).includes( 'Count' ), `the members for ${framework}` );
            }

            await vscode.workspace.fs.delete( file );
            await until( () => messages().includes( 'SampleHost' ), 'the error to come back' );
        } ),

        'a breakpoint goes to a line that can stop, without a session': test( async () => {
            const { document } = await write( 'places.xs', places );
            const add = ( line, ...rest ) => vscode.debug.addBreakpoints( [ new vscode.SourceBreakpoint( new vscode.Location( document.uri, new vscode.Position( line - 1, 0 ) ), ...rest ) ] );

            // Lines 2 to 5: a blank line, a comment, a statement, and the rest of it

            for ( const [ line, expected ] of [ [ 2, '4' ], [ 3, '4' ], [ 4, '4' ], [ 5, '6' ], [ 7, '7' ], [ 9, '10' ], [ 11, '12' ], [ 13, '' ], [ 14, '' ] ] ) {
                await clear();
                add( line );
                await until( () => lines() === expected, `line ${line} to become "${expected}", and not "${lines()}"` );
                await settle();
                assert.equal( lines(), expected );
            }

            // Everything else about it stays

            await clear();
            add( 2, false, 'a > 0', '3', 'a is {a}' );
            await until( () => lines() === '4', 'the move' );
            const [ moved ] = vscode.debug.breakpoints;
            assert.deepEqual( [ moved.enabled, moved.condition, moved.hitCondition, moved.logMessage ], [ false, 'a > 0', '3', 'a is {a}' ] );

            // There is only one on a statement, also when more are added at once

            add( 3 );
            await until( () => lines() === '4', 'the second one to go' );
            assert.equal( vscode.debug.breakpoints[ 0 ].id, moved.id );

            await clear();
            breakAt( document, 2, 3, 9, 13 );
            await until( () => lines() === '4,10', `one on each statement, and not ${lines()}` );
        } ),

        'an edit does not move a breakpoint, and one in a script with an error stays': test( async () => {
            const { document } = await write( 'edited.xs', places );
            breakAt( document, 4 );
            await settle();

            const change = async ( range, text ) => {
                const edit = new vscode.WorkspaceEdit();
                edit.replace( document.uri, range, text );
                await vscode.workspace.applyEdit( edit );
            };

            await change( document.lineAt( 0 ).range, 'var a = 1;\n\n' );
            await until( () => lines() === '6', 'VS Code to move it with its line' );
            await change( document.lineAt( 5 ).range, 'var b = a // c' );
            await change( new vscode.Range( 5, 0, 5, 0 ), '// ' );
            await settle();
            assert.equal( lines(), '6' );

            await clear();
            await change( new vscode.Range( 0, 0, 0, 0 ), 'var c = ; ' );
            breakAt( document, 2 );
            await settle();
            assert.equal( lines(), '2' );
        } ),

        'a breakpoint stays in a script with an ambiguous statement': test( async () => {
            const { document } = await write( 'ambiguous.xs', 'var a = 1;\n\nif ( a > 0 ) { a = 2; }\n- a;\n' );
            await until( () => problems( document ).some( problem => problem.message.startsWith( 'Ambiguous statement' ) ), 'the error' );
            const [ problem ] = problems( document );
            assert.equal( `${problem.range.start.line + 1} ${document.getText( problem.range )}`, '4 -' );

            breakAt( document, 2 );
            await settle();
            assert.equal( lines(), '2' );
        } ),

        'a task and an enumerable block show no internals': test( async () => {
            const { document } = await write( 'tasks.xs', 'var gate = new TaskCompletionSource<int>();\nvar open = async { await gate.Task; 5; };\nvar done = async { await Task.Delay( 1 ); 7; };\nawait done;\nvar items = enumerable { yield 1; };\ndone.Id;\n' );
            breakAt( document, 6 );
            await vscode.commands.executeCommand( 'workbench.action.debug.start' );
            await until( () => events( 'stopped' ).length === 1, 'the breakpoint' );

            const session = vscode.debug.activeDebugSession;
            const [ frame ] = await calls();
            const { scopes } = await session.customRequest( 'scopes', { frameId: frame.id } );
            const { variables } = await session.customRequest( 'variables', { variablesReference: scopes[ 0 ].variablesReference } );
            const show = name => variables.filter( item => item.name === name ).map( item => `${item.type}: ${item.value}` ).join();

            assert.equal( show( 'open' ), 'Task<int>: Task<int> (WaitingForActivation)' );
            assert.equal( show( 'done' ), 'Task<int>: Task<int> (RanToCompletion, Result = 7)' );
            assert.equal( show( 'items' ), 'IEnumerable<int>: {enumerable block}' );

            const inside = await session.customRequest( 'variables', { variablesReference: variables.find( item => item.name === 'done' ).variablesReference } );
            assert.deepEqual( inside.variables.map( item => `${item.name}=${item.value}` ), [ 'Status=RanToCompletion', 'Result=7' ] );
        } ),
        'a script with spans stops, steps and answers a watch': test( async () => {
            const { document } = await write( 'spans.xs', 'var a = new[] { 1, 2 };\nSpan<int> s = a;\n\nforeach ( var x in s )\n{\n    a[0] += x;\n}\ns[0];\n' );
            breakAt( document, 3, 6 );
            await until( () => lines() === '4,6', 'the breakpoint to move' );
            assert.equal( await act( 'start' ), '(script) 4' );
            assert.equal( await act( 'continue' ), '(script) 6' );

            const frameId = vscode.debug.activeStackItem.frameId;
            const { result } = await vscode.debug.activeDebugSession.customRequest( 'evaluate', { expression: 'a.AsSpan()[^1] + x', frameId, context: 'watch' } );
            assert.equal( result, '3' );
            assert.equal( await act( 'stepOver' ), '(script) 5' );
            await end();
        } ),

        'the debugger agrees with every line that a breakpoint goes to': test( async () => {
            const { document } = await write( 'agree.xs', places );
            breakAt( document, 1 );
            await act( 'start' );

            for ( let line = 2; line <= document.lineCount; line++ ) {
                await clear();
                breakAt( document, line );
                await settle();

                for ( const point of vscode.debug.breakpoints ) {
                    const placed = await vscode.debug.activeDebugSession.getDebugProtocolBreakpoint( point );
                    assert.deepEqual( [ line, placed.verified, placed.line ], [ line, true, point.location.range.start.line + 1 ] );
                }

                assert.equal( vscode.debug.breakpoints.length, line < 13 ? 1 : 0, `line ${line}` );
            }

            await clear();
            breakAt( document, 11 );
            await settle();
            assert.equal( await act( 'continue' ), '(script) 12' );
        } ),

        'debug() stops the script': test( async () => {
            await write( 'call.xs', 'var x = 1;\ndebug( x == 1 );\nx;\n' );
            assert.equal( await act( 'start' ), '(script) 2' );
        } ),

        'an exception that nothing catches stops the script, without a setting': test( async () => {
            await write( 'fails.xs', 'int half( int n ) {\n    return 10 / n;\n}\ntry { half( 0 ); } catch { }\nhalf( 0 );\n' );
            assert.equal( await act( 'start' ), 'half 2 < (script) 5' );
            assert.equal( events( 'stopped' )[ 0 ].body.reason, 'exception' );

            // VS Code shows the message at the line

            await until( () => answers( 'exceptionInfo' ).length, 'the question about the exception' );
            assert.equal( answers( 'exceptionInfo' )[ 0 ].body.exceptionId, 'System.DivideByZeroException' );

            await vscode.commands.executeCommand( 'workbench.action.debug.continue' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );
            assert.equal( events( 'exited' )[ 0 ].body.exitCode, 1 );
        } ),

        'a breakpoint on a blank line moves': test( async () => {
            const { document } = await write( 'moved.xs', 'var x = 1;\n\nx;\n' );
            breakAt( document, 2 );
            assert.equal( await act( 'start' ), '(script) 3' );
        } ),

        'conditions, hit counts and log points': test( async () => {
            const { document } = await write( 'conditions.xs', 'var sum = 0;\nforeach ( var i in new int[] { 1, 2, 3, 4 } ) {\n\n    sum += i;\n    sum += 0;\n    sum += 0;\n}\nsum;\n' );
            const point = ( line, condition, hits, message ) => new vscode.SourceBreakpoint( new vscode.Location( document.uri, new vscode.Position( line - 1, 0 ) ), true, condition, hits, message );

            // The first one moves from a blank line, and keeps its condition

            vscode.debug.addBreakpoints( [ point( 3, 'i == 2' ), point( 5, undefined, '3' ), point( 6, undefined, undefined, 'i is {i}, {sum * 2}' ) ] );
            await until( () => lines() === '4,5,6', 'the move' );

            const value = async () => ( await vscode.debug.activeDebugSession.customRequest( 'evaluate', { expression: 'i', frameId: ( await calls() )[ 0 ].id, context: 'watch' } ) ).result;

            assert.equal( await act( 'start' ), '(script) 4' );
            assert.equal( await value(), '2' );
            assert.equal( await act( 'continue' ), '(script) 5' );
            assert.equal( await value(), '3' );

            await vscode.commands.executeCommand( 'workbench.action.debug.continue' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );
            assert.equal( output( 'console' ), 'i is 1, 2\ni is 2, 6\ni is 3, 12\ni is 4, 20\nResult: 10\n' );
        } ),

        'a script that throws shows where': test( async () => {
            const { document } = await write( 'throws.xs', 'var x = 1;\nthrow new ArgumentException( "bad" );\n' );

            assert.equal( await act( 'start' ), '(script) 2' );
            await vscode.commands.executeCommand( 'workbench.action.debug.continue' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );

            assert.match( output( 'stderr' ), /ArgumentException: bad/ );
            assert.ok( output( 'stderr' ).includes( `${document.fileName}:2:1` ), output( 'stderr' ) );
        } ),

        'a script with a mistake does not run': test( async () => {
            await write( 'mistake.xs', 'var x = 1;\nx.Foo;\n' );

            void vscode.commands.executeCommand( 'workbench.action.debug.start' ); // it waits for the message to be closed
            const refused = await until( () => messages.find( message => message.type === 'response' && message.command === 'launch' ), 'the answer' );

            assert.equal( refused.success, false );
            assert.match( refused.message, /mistake\.xs:2:\d+: .*Foo/ );
            await vscode.commands.executeCommand( 'workbench.action.closeMessages' ).then( undefined, () => {} );
        } ),

        'a launch configuration sets the folder and the first stop': test( async () => {
            await write( 'configured.xs', 'System.IO.Path.GetFileName( System.IO.Directory.GetCurrentDirectory() );\n' );

            await vscode.debug.startDebugging( vscode.workspace.workspaceFolders[ 0 ], { type: 'xs', request: 'launch', name: 'test', program: 'configured.xs', cwd: '${workspaceFolder}', stopOnEntry: true } );
            await until( () => events( 'stopped' ).length, 'the entry' );
            assert.equal( events( 'stopped' )[ 0 ].body.reason, 'entry' );

            await until( () => vscode.debug.activeStackItem?.frameId !== undefined, 'the frame' );
            await vscode.commands.executeCommand( 'workbench.action.debug.continue' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );
            assert.equal( output( 'console' ), 'Result: workspace\n' );
        } ),

        'Run Without Debugging does not stop': test( async () => {
            const { document } = await write( 'run.xs', script );
            breakAt( document, 6 );

            await vscode.commands.executeCommand( 'workbench.action.debug.run' );
            await until( () => events( 'terminated' ).length, 'the end of the script' );
            assert.equal( events( 'stopped' ).length, 0 );
            assert.equal( output( 'console' ), 'Result: 20\n' );
        } ),

        'errors and completion work while a script is stopped': test( async () => {
            const { document } = await write( 'both.xs', script );
            breakAt( document, 6 );
            await act( 'start' );

            const other = await write( 'other.xs', 'var total = 1;\ntotal.Foo;\n' );
            const [ problem ] = await until( () => problems( other.document ).length && problems( other.document ), 'the error' );
            assert.match( problem.message, /Foo/ );
            assert.ok( ( await complete( other.document, new vscode.Position( 1, 2 ) ) ).includes( 'total' ) );
        } )
    };
};
