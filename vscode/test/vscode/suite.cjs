// Runs inside VS Code

const assert = require( 'node:assert/strict' );
const { appendFileSync } = require( 'node:fs' );
const vscode = require( 'vscode' );

const trusted = process.env.XS_TRUST === 'true';
const sleep = time => new Promise( resolve => setTimeout( resolve, time ) );

async function open( content ) {
    const document = await vscode.workspace.openTextDocument( { language: 'xs', content } );
    const editor = await vscode.window.showTextDocument( document );
    return { document, editor };
}

async function look() {
    try {
        const pages = await ( await fetch( `http://127.0.0.1:${process.env.XS_PORT}/json` ) ).json();
        const page = pages.find( item => item.type === 'page' );
        const socket = new WebSocket( page.webSocketDebuggerUrl );
        await new Promise( ( resolve, reject ) => { socket.onopen = resolve; socket.onerror = () => reject( new Error( 'no socket' ) ); } );
        const answer = new Promise( resolve => socket.onmessage = message => resolve( message.data ) );
        const expression = `( () => { const path = []; for ( let e = document.activeElement; e; e = e.parentElement ) path.push( e.tagName + '.' + ( typeof e.className === 'string' ? e.className : '' ) + '#' + e.id ); return JSON.stringify( { focus: document.hasFocus(), path, label: document.activeElement?.getAttribute( 'aria-label' ), text: document.body.innerText.slice( 0, 2500 ) } ); } )()`;
        socket.send( JSON.stringify( { id: 1, method: 'Runtime.evaluate', params: { expression, returnByValue: true } } ) );
        return await answer;
    } catch ( problem ) {
        return String( problem?.stack ?? problem );
    }
}

async function until( find, what ) {
    for ( let i = 0; i < 150; i++ ) {
        const found = await find();
        if ( found )
            return found;
        await sleep( 100 );
    }

    throw new Error( `Waited too long for ${what}` );
}

async function complete( document, position ) {
    const list = await vscode.commands.executeCommand( 'vscode.executeCompletionItemProvider', document.uri, position );
    return list.items.filter( item => item.kind !== vscode.CompletionItemKind.Text && item.kind !== vscode.CompletionItemKind.Snippet )
        .map( item => item.label.label ?? item.label );
}

const problems = document => vscode.languages.getDiagnostics( document.uri );
const tools = { until, problems, complete };

const tests = {
    'a file that ends in .xs is an XS file': async () => {
        const uri = vscode.Uri.joinPath( vscode.workspace.workspaceFolders[ 0 ].uri, 'a.xs' );
        await vscode.workspace.fs.writeFile( uri, Buffer.from( 'var x = 1;' ) );
        assert.equal( ( await vscode.workspace.openTextDocument( uri ) ).languageId, 'xs' );
    },

    'snippets are there': async () => {
        const { document } = await open( '' );

        // A window that has just started reads the snippets a moment later

        await until( async () => {
            const list = await vscode.commands.executeCommand( 'vscode.executeCompletionItemProvider', document.uri, new vscode.Position( 0, 0 ) );
            return list.items.some( item => item.kind === vscode.CompletionItemKind.Snippet );
        }, 'the snippets' );
    },

    ...( trusted ? {
        'an error shows up, and goes away when it is fixed': async () => {
            const { document, editor } = await open( 'var x = 1;\nx.Foo;\n' );
            const [ problem ] = await until( () => problems( document ).length && problems( document ), 'the error' );

            assert.match( problem.message, /Foo/ );
            assert.equal( document.getText( problem.range ), 'Foo' );
            assert.equal( problem.source, 'xs' );

            await editor.edit( edit => edit.replace( problem.range, 'ToString()' ) );
            await until( () => problems( document ).length === 0, 'the error to go' );
        },

        'a script is formatted on request, and not when it is saved': async () => {
            const uri = vscode.Uri.joinPath( vscode.workspace.workspaceFolders[ 0 ].uri, 'format.xs' );
            await vscode.workspace.fs.writeFile( uri, Buffer.from( 'if ( true )\n{\n1;  \n}\n' ) );

            const document = await vscode.workspace.openTextDocument( uri );
            const editor = await vscode.window.showTextDocument( document );
            await editor.edit( edit => edit.insert( new vscode.Position( 4, 0 ), '2;\n' ) );
            await document.save();
            assert.equal( document.getText(), 'if ( true )\n{\n1;  \n}\n2;\n' );

            try {
            await until( async () => {
                await vscode.commands.executeCommand( 'workbench.action.focusActiveEditorGroup' );
                await vscode.commands.executeCommand( 'editor.action.formatDocument' );
                return document.getText() === 'if ( true )\n{\n    1;\n}\n2;\n';
            }, 'the new text' );
            } catch ( error ) {
                const tried = {};
                const attempt = async ( name, ...commands ) => {
                    try {
                        for ( const command of commands )
                            await vscode.commands.executeCommand( ...command );
                        await sleep( 500 );
                        tried[ name ] = document.getText();
                    } catch ( problem ) {
                        tried[ name ] = String( problem );
                    }
                };
                const all = () => vscode.workspace.textDocuments.map( item => [ item.uri.toString().slice( -20 ), item.getText().slice( 0, 60 ) ] );
                tried.before = all();
                await attempt( 'typed', [ 'type', { text: 'Z' } ] );
                tried.after = all();
                await attempt( 'undone', [ 'undo' ] );
                await attempt( 'otherTab', [ 'workbench.action.nextEditor' ] );
                await attempt( 'backAndFormat', [ 'workbench.action.nextEditor' ], [ 'editor.action.formatDocument' ] );
                tried.activeThen = vscode.window.activeTextEditor?.document.uri.toString().slice( -20 );
                await attempt( 'closed', [ 'workbench.action.closeAllEditors' ] );
                await vscode.window.showTextDocument( document );
                await attempt( 'reopenedAndFormat', [ 'editor.action.formatDocument' ] );
                tried.end = all();
                console.log( JSON.stringify( tried ) );
                error.message += ' WINDOW ' + await look();
                error.message += ' TRIED ' + JSON.stringify( tried ) + ' FOCUSED ' + vscode.window.state.focused;
                const edits = await vscode.commands.executeCommand( 'vscode.executeFormatDocumentProvider', document.uri, { tabSize: 4, insertSpaces: true } );
                throw new Error( `${error.message}: ${JSON.stringify( { text: document.getText(), active: vscode.window.activeTextEditor?.document.uri.toString(), options: vscode.window.activeTextEditor?.options, tab: vscode.window.tabGroups.activeTabGroup.activeTab?.label, tabs: vscode.window.tabGroups.all.flatMap( group => group.tabs.map( tab => tab.label ) ), language: document.languageId, edits } )}` );
            }
        },

        'a hover shows the type of a name': async () => {
            const { document } = await open( 'var names = new List<string>();\nnames;\n' );

            const [ hover ] = await until( async () => {
                const found = await vscode.commands.executeCommand( 'vscode.executeHoverProvider', document.uri, new vscode.Position( 1, 2 ) );
                return found.length && found;
            }, 'the hover' );

            assert.match( hover.contents.map( item => item.value ).join(), /List<string> names/ );
            assert.equal( document.getText( hover.range ), 'names' );
        },

        'a name goes to its declaration, and a name of .NET goes nowhere': async () => {
            const { document } = await open( 'var x = 1;\n{ var x = 2; x; }\nx + Math.PI;\n' );
            const find = ( line, character ) => vscode.commands.executeCommand( 'vscode.executeDefinitionProvider', document.uri, new vscode.Position( line, character ) );

            const [ inner ] = await until( async () => {
                const found = await find( 1, 13 );
                return found.length && found;
            }, 'the declaration' );

            const start = place => ( place.range ?? place.targetRange ).start;
            assert.deepEqual( [ start( inner ).line, start( inner ).character ], [ 1, 6 ] );
            assert.equal( start( ( await find( 2, 0 ) )[ 0 ] ).line, 0 );
            assert.equal( ( await find( 2, 10 ) ).length, 0 );
        },

        'a rename changes each use, or says why it cannot': async () => {
            const { document } = await open( 'var x = 1;\nvar z = 2;\n`{x} x`;\n' );
            const rename = name => vscode.commands.executeCommand( 'vscode.executeDocumentRenameProvider', document.uri, new vscode.Position( 0, 4 ), name );

            const edit = await until( () => rename( 'total' ), 'the changes' );
            assert.ok( await vscode.workspace.applyEdit( edit ) );
            assert.equal( document.getText().replace( /\r/g, '' ), 'var total = 1;\nvar z = 2;\n`{total} x`;\n' );

            await assert.rejects( async () => await rename( 'z' ), /already has the name 'z' in line 2/ );
            assert.match( document.getText(), /var total = 1;/ );
        },

        'a dot offers the members': async () => {
            const { document, editor } = await open( 'var list = new List<int>();\n' );

            // The "type" command needs the keyboard focus, which another window can have
            await editor.edit( edit => edit.insert( new vscode.Position( 1, 0 ), 'list.' ) );

            const names = await complete( document, new vscode.Position( 1, 5 ) );
            assert.ok( names.includes( 'Add' ) && names.includes( 'Count' ) && names.includes( 'Select' ), names.slice( 0, 20 ).join() );
            assert.ok( !names.includes( 'list' ) );
        },

        'variables are offered': async () => {
            const { document } = await open( 'var total = 1;\nto' );
            assert.ok( ( await complete( document, new vscode.Position( 1, 2 ) ) ).includes( 'total' ) );
        },

        'new syntax has no errors': async () => {
            const { document, editor } = await open( [
                'nope;',
                'var person = ( name: "Ada", age: 36 );',
                'var ( name, age ) = person;',
                'int Total( int price, int count = 1 ) => price * count;',
                'var all = [1, 2, Total( count: 2, price: 3 )];',
                'var order = new { Id = 7, name } with { Id = all[^1] };',
                'lock ( order ) { checked { age += all[0..2].Count + sizeof( int ); } }',
                'name!.Length + person.age >>> 1;'
            ].join( '\n' ) );

            await until( () => problems( document ).length, 'the error' );
            await editor.edit( edit => edit.delete( new vscode.Range( 0, 0, 0, 5 ) ) );
            await until( () => problems( document ).length === 0, `no errors, and not ${problems( document ).map( problem => problem.message )}` );
        },

        'the names of a tuple, an object and the arguments are offered': async () => {
            const { document } = await open( [
                'var person = ( name: "Ada", age: 36 );',
                'person.age;',
                'var order = new { Id = 7 };',
                'var next = order with { ',
                '};',
                'Total( cou',
                'int Total( int price, int count = 1 ) => price * count;'
            ].join( '\n' ) );

            assert.ok( ( await complete( document, new vscode.Position( 1, 7 ) ) ).includes( 'age' ) );
            assert.ok( ( await complete( document, new vscode.Position( 3, 24 ) ) ).includes( 'Id =' ) );

            const list = await vscode.commands.executeCommand( 'vscode.executeCompletionItemProvider', document.uri, new vscode.Position( 5, 10 ) );
            const item = list.items.find( item => item.label === 'count:' );

            assert.equal( item?.insertText, 'count: ' );
            assert.equal( item.detail, 'int count = 1' );
        },

        'only the word at the end of a range is replaced': async () => {
            const { document } = await open( 'var last = 1;\nvar all = [1];\nall[0..la];' );
            const range = document.getWordRangeAtPosition( new vscode.Position( 2, 9 ) );

            assert.equal( document.getText( range ), 'la' );
            assert.ok( ( await complete( document, new vscode.Position( 2, 9 ) ) ).includes( 'last' ) );
        },

        'the server can be restarted': async () => {
            const { document } = await open( 'var x = ;' );
            await until( () => problems( document ).length, 'the error' );
            await vscode.commands.executeCommand( 'xs.restartServer' );
            await until( () => problems( document ).length, 'the error after the restart' );
        },

        ...require( './debug.cjs' ).create( tools )
    } : {
        'a folder that is not trusted leaves breakpoints alone': async () => {
            const { document } = await open( 'var x = 1;\n\nx;\n' );
            vscode.debug.addBreakpoints( [ new vscode.SourceBreakpoint( new vscode.Location( document.uri, new vscode.Position( 1, 0 ) ) ) ] );
            await sleep( 1500 );
            assert.deepEqual( vscode.debug.breakpoints.map( point => point.location.range.start.line ), [ 1 ] );
            vscode.debug.removeBreakpoints( vscode.debug.breakpoints );
        },

        'a folder that is not trusted gets no server': async () => {
            assert.equal( vscode.workspace.isTrusted, false );

            const { document } = await open( 'var total = 1;\nvar x = ;\n' );
            await vscode.extensions.getExtension( 'stillpoint-software.hyperbee-xs' ).activate();
            await vscode.commands.executeCommand( 'xs.restartServer' );
            await sleep( 3000 );

            assert.equal( problems( document ).length, 0 );
            assert.ok( !( await complete( document, new vscode.Position( 2, 0 ) ) ).includes( 'total' ) );
        },

        'a folder that is not trusted gets no debugging': async () => {
            const uri = vscode.Uri.joinPath( vscode.workspace.workspaceFolders[ 0 ].uri, 'never.xs' );
            const proof = vscode.Uri.joinPath( vscode.workspace.workspaceFolders[ 0 ].uri, 'ran.txt' );

            await vscode.workspace.fs.writeFile( uri, Buffer.from( `System.IO.File.WriteAllText( @"${proof.fsPath}", "it ran" );`.replace( '@"', '"' ).replace( /\\/g, '/' ) ) );
            await vscode.window.showTextDocument( await vscode.workspace.openTextDocument( uri ) );

            const sessions = [];
            vscode.debug.onDidStartDebugSession( session => sessions.push( session ) );

            // VS Code asks whether to trust the folder, and nobody answers

            void vscode.commands.executeCommand( 'workbench.action.debug.start' ).then( undefined, () => {} );
            void vscode.commands.executeCommand( 'workbench.action.debug.run' ).then( undefined, () => {} );
            await sleep( 6000 );

            assert.equal( sessions.length, 0 );
            assert.equal( vscode.debug.activeDebugSession, undefined );
            await assert.rejects( async () => vscode.workspace.fs.stat( proof ) );
        }
    } )
};

// VS Code writes to the console as well
const log = text => appendFileSync( process.env.XS_RESULTS, `${text}\n` );

exports.run = async () => {
    let failed = 0;

    for ( const [ name, test ] of Object.entries( tests ) ) {
        try {
            await test();
            log( `ok ${trusted ? 'trusted' : 'not trusted'}: ${name}` );
        } catch ( error ) {
            failed++;
            log( `not ok ${trusted ? 'trusted' : 'not trusted'}: ${name}\n  ${error.stack.replace( /\n/g, '\n  ' )}` );
        }
    }

    if ( failed )
        throw new Error( `${failed} failed` );
};
