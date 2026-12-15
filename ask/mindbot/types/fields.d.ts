import { type FieldWords } from './domains/fields';
import type { Doc } from './find';
export { fieldAsked } from './domains/fields';
/** Whether a line holds the field: its label, and a value of its kind after the label. */
export declare function holdsField(line: string, f: FieldWords): boolean;
/** The line of a file that holds the field asked: the first one (a statement's later "Total" lines are its parts).
 *  A unit of many lines (a page) is read line by line; a page read as one run of text gives the label and what follows
 *  it, up to its value. */
export declare function fieldLine(d: Doc, f: FieldWords): {
    where: string;
    page?: number;
    text: string;
} | undefined;
export declare function columnCell(d: Doc, asked: string[]): {
    where: string;
    page?: number;
    text: string;
    cell: string;
    column: string;
} | undefined;
