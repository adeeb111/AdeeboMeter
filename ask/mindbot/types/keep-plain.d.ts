import type { Reply } from './chat-types';
/** Keeps a plain sentence about you, or null when it isn't one to keep. */
export declare function keepPlain(text: string): Promise<Reply | null>;
