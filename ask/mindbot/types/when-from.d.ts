import { type Span } from './when';
/** True when a file is from that time: what it covers or when it was issued, in its first pages, falls in it (when it is due, for a question about that), or (with no date written) it
 *  last changed then. */
export declare function fromThen(span: Span, d: {
    name?: string;
    modified?: number;
    units: {
        text: string;
        where?: string;
    }[];
}, /** the time asked is when it is due */ byDue?: boolean): boolean;
