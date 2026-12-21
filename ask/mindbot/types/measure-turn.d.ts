import type { Reply, Sources } from "./chat";
export declare function complains(text: string): Promise<boolean>;
export declare function measuredTurn(text: string, src: Sources, note: (s: string) => void, last?: boolean): Promise<Reply | null>;
