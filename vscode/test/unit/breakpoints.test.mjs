import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createRequire } from 'node:module';

const { plan } = createRequire( import.meta.url )( '../../out/breakpoint-plan.js' );

// Lines count from 0 here, and from 1 in the messages

test( 'a breakpoint on a statement stays', () => {
    assert.deepEqual( plan( [ 3 ], [ 3 ], [] ), [ undefined ] );
} );

test( 'one on another line moves to the next statement', () => {
    assert.deepEqual( plan( [ 1 ], [ 3 ], [] ), [ { line: 3, message: 'Breakpoint moved to line 4, because no statement starts on line 2.' } ] );
} );

test( 'one without a statement below goes away', () => {
    assert.deepEqual( plan( [ 8 ], [ null ], [] ), [ { message: 'Breakpoint removed, because no statement starts on line 9 or below.' } ] );
} );

test( 'one goes away when the next statement has a breakpoint', () => {
    assert.deepEqual( plan( [ 1 ], [ 3 ], [ 3 ] ), [ { message: 'Breakpoint removed, because the next statement, on line 4, already has one.' } ] );
} );

test( 'of two that move to one statement, the second goes away', () => {
    const [ first, second ] = plan( [ 1, 2 ], [ 3, 3 ], [] );
    assert.equal( first.line, 3 );
    assert.equal( second.line, undefined );
} );

test( 'one that is added on the statement itself counts for the others', () => {
    const [ first, second ] = plan( [ 1, 3 ], [ 3, 3 ], [] );
    assert.equal( first.line, undefined );
    assert.equal( second, undefined );
} );
