// A small reader of XS that knows nothing of the grammar. The tests compare the two, so that a
// mistake in one of them shows. It gives every character a kind.

const isStart = c => /[A-Za-z_$]/.test( c );
const isPart = c => /[A-Za-z0-9_$]/.test( c );
const number = /^(0[xX][0-9a-fA-F_]+|0[bB][01_]+|(\d[\d_]*)?(\.\d[\d_]*)?([eE][+-]?\d[\d_]*)?)[A-Za-z]*/;

export function classify( text ) {
    const kinds = new Array( text.length ).fill( 'space' );
    const words = [];
    let at = 0;

    const mark = ( kind, end ) => { while ( at < end ) kinds[at++] = kind; };

    readCode( () => false );
    return { kinds, words };

    function readCode( isEnd ) {
        let depth = 0;

        while ( at < text.length ) {
            const c = text[at];
            const rest = text.slice( at );

            if ( depth === 0 && isEnd( c ) )
                return;

            if ( /\s/.test( c ) ) { at++; continue; }

            if ( rest.startsWith( '//' ) ) { mark( 'comment', endOf( '\n', at ) ); continue; }
            if ( rest.startsWith( '/*' ) ) { mark( 'comment', endOf( '*/', at + 2 ) + 2 ); continue; }

            const raw = /^"{3,}/.exec( rest );

            if ( raw ) { mark( 'string', endOf( raw[0], at + raw[0].length ) + raw[0].length ); continue; }

            const opening = /^(\$@"|@\$"|\$"|@"|"|'|`)/.exec( rest );

            if ( opening ) { readText( opening[0] ); continue; }

            if ( rest.startsWith( '..' ) ) { mark( 'mark', at + 2 ); continue; } // 1..3 has no .3
            if ( /^\.?\d/.test( rest ) ) { mark( 'number', at + number.exec( rest )[0].length ); continue; }

            if ( isStart( c ) ) {
                const start = at;
                let end = at;
                while ( end < text.length && isPart( text[end] ) ) end++;
                mark( 'word', end );
                words.push( { start, text: text.slice( start, end ), isMember: isAfterDot( start ) } );
                continue;
            }

            if ( '([{'.includes( c ) ) depth++;
            if ( ')]}'.includes( c ) ) depth--;
            mark( 'mark', at + 1 );
        }
    }

    function readText( opening ) {
        const quote = opening.at( -1 );
        const isVerbatim = opening.includes( '@' );
        const hasHoles = opening.includes( '$' ) || quote === '`';

        mark( 'string', at + opening.length );

        while ( at < text.length ) {
            const c = text[at];
            const isDouble = text[at + 1] === c;

            if ( c === '\\' && !isVerbatim ) mark( 'string', at + 2 );
            else if ( c === quote && isVerbatim && isDouble ) mark( 'string', at + 2 );
            else if ( c === quote ) { mark( 'string', at + 1 ); return; }
            else if ( hasHoles && '{}'.includes( c ) && isDouble ) mark( 'string', at + 2 );
            else if ( hasHoles && c === '{' ) {
                mark( 'mark', at + 1 );
                readCode( next => next === '}' || next === ':' && text[at + 1] !== ':' && text[at - 1] !== ':' );
                if ( text[at] === ':' ) mark( 'format', endOf( '}', at ) );
                mark( 'mark', at + 1 );
            }
            else mark( 'string', at + 1 );
        }
    }

    // The dot of a comment does not count, and neither does the ".." of a list
    function isAfterDot( start ) {
        let i = start - 1;
        while ( i >= 0 && ( kinds[i] === 'space' || kinds[i] === 'comment' ) ) i--;
        return i >= 0 && text[i] === '.' && kinds[i] === 'mark' && text[i - 1] !== '.';
    }

    function endOf( part, from ) {
        const end = text.indexOf( part, from );
        return end < 0 ? text.length : end;
    }
}
