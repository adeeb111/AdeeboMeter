import type { Clause } from '../mind/event';
/** Whether a message states something (and asks and orders nothing). One read as an order by its form states only what somebody
 *  named does ("Mark drives a van"): in "extract pages 2-5" the doing word looks like a thing that pages. */
export declare function states(text: string): Promise<boolean>;
/** Whether a message tells of somebody, by name or by who they are ("my wife is a doctor"): that is no news of a machine or a line. */
export declare function ofSomebody(text: string): Promise<boolean>;
/** Whether a message only orders something: nobody is told of in it, so nothing of it is kept as told. */
export declare function ordered(text: string): Promise<boolean>;
/** Whether a message tells something: it asks and orders nothing, and is no problem to be helped with. The one gate of every reader that keeps what it is told. */
export declare function tells(text: string): Promise<boolean>;
/** The same, of a whole message: it lasts whatever day it was done ("we sold the boat yesterday"). */
export declare function changesWhatIs(text: string): Promise<boolean>;
/** Whether the person says it holds for this talk only ("for this conversation only, my nickname is Bee"): "remember" the other way round. The words are read (pieces.ts ready). */
export declare const onlyHere: (cs: readonly Clause[]) => boolean;
/** Who is named in what is told, by the parts reader; what "she" stands for counts; '' where somebody may be named and it is not sure who: a "she" whose name only the talk knows, "runa". */
export declare const whoNamed: (cs: readonly Pick<Clause, 'pieces' | 'said'>[]) => string | undefined;
/** Whether a message says only how things are just now ("my knees feel stiff", "battery drains fast"): it helps this talk, and no reader keeps it for good.
 *  A rule and what is asked to be remembered are more than that. */
export declare function passing(text: string, talked?: boolean): Promise<boolean>;
/** Whether what is told is of somebody named, of the person or what is theirs, or of the one thing meant ("the tenant"), and not only how that is just now. */
export declare function lastingFact(text: string, talked?: boolean): Promise<boolean>;
/** Whether what is told is somebody's view or word ("Orla is convinced that the pump is broken"): trouble in it is theirs, no problem to be helped with. */
export declare function viewed(text: string): Promise<boolean>;
/** Whether every part of a sentence is an order: nobody is named before what is to be done. `cs`: its parts, already read. */
export declare const orders: (cs: Clause[], text: string) => boolean;
