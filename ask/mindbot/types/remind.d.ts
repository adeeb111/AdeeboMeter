import { type Every } from './voice';
export type Reminder = {
    every: Every;
} | {
    none: string;
} | {
    again: string;
    at: string;
    what: string;
} | {
    when: string; /** what was said of when, and can't be kept so */
    not?: string;
};
/** What follows "remind me" (with a day or a time said before it, if one is), for a message that says just that; null for any other. */
export declare function remindSaid(text: string, now?: Date): string | null;
/** When a message asks to be reminded of this (`about`, words of it); null when nothing is left to be reminded of. */
export declare function reminderOf(text: string, about: string, now?: Date): Reminder | null;
/** The reminder as a correction of it leaves it: a day, a time or what it is about said anew stands in the place of the old one, the rest stays; null when the message is not about it. */
export declare function remindInstead(said: string, was: Every, now?: Date): Every | null;
