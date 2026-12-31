import { type HostProblem, type Offer } from "./host";
import type { Reply, Sources } from "./chat";
/** An offer as the app gave it, kept only when it has a call and a label; what it may say of itself (opens, reads, note) is kept */
export declare const validOffer: (x: unknown) => Offer | null;
/** What is known of a problem: of the app's own, by its name and examples, when it is known to be that one, else of the words it was told in. "" for none. */
export declare function adviceFor(text: string, prob: HostProblem | undefined, src: Sources): Promise<string>;
/** True when a message complains of what the app measures: in words of trouble, or surely one of the app's own problems. It is then about how that is now,
 *  whatever a file says with the same words ("Press it when the PC is slow"). */
export declare function complains(text: string): Promise<boolean>;
/** Words of trouble, or surely one of the app's own problems: whatever else it is, nothing told to be kept. */
export declare const ofTrouble: (text: string) => Promise<boolean>;
export declare function measuredTurn(text: string, src: Sources, note: (s: string) => void, last?: boolean): Promise<Reply | null>;
