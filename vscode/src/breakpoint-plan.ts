/** What happens to a breakpoint that was added: it moves to a line, or goes away when there is none. */
export interface Change {
    line?: number;
    message: string;
}

/**
 * Decides what happens to breakpoints that were added. Lines count from 0.
 * @param added The lines of the breakpoints.
 * @param places For each of them the line where it belongs, or null when no statement starts there or below.
 * @param others The lines of the breakpoints that were there before.
 * @returns For each of them the change, or undefined when it stays.
 */
export function plan( added: readonly number[], places: readonly ( number | null )[], others: readonly number[] ): ( Change | undefined )[] {
    const taken = new Set( [ ...others, ...added.filter( ( line, i ) => places[ i ] === line ) ] );

    return added.map( ( line, i ) => {
        const place = places[ i ];

        if ( place === line )
            return undefined;

        if ( place === null )
            return { message: `Breakpoint removed, because no statement starts on line ${line + 1} or below.` };

        if ( taken.has( place ) )
            return { message: `Breakpoint removed, because the next statement, on line ${place + 1}, already has one.` };

        taken.add( place );
        return { line: place, message: `Breakpoint moved to line ${place + 1}, because no statement starts on line ${line + 1}.` };
    } );
}
