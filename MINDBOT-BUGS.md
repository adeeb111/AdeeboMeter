# MindBot bugs found by the AdeeboAsk pilot

MindBot commit for every entry: **8ec10b4** (package in `ask/mindbot`, see `ask/MINDBOT-PIN.txt`).
Found by running the pilot adapter (`ask/adeeboask.js`) with AdeeboMeter's registry in headless Chromium (the same
engine as WebView2) and in Node. Repro unless said otherwise:

```js
import * as mb from './ask/mindbot/index.js';
const bot = mb.createMindBot({ host: {}, space: 'repro', autoStudy: false });
const r = await bot.respond(Q, { docs: async () => [], attached: [], model: false });
```

None of these were fixed in MindBot. The adapter works around B1 and B2 only, each marked TEMP.

| # | Question | What it did | What it should do | Severity |
|---|---|---|---|---|
| B1 | "my internet is really slow today" (any "what's wrong") | Gives general advice from know-how. No hook lets it ask the host for a measurement mid-turn: `askApp` runs only when `aboutApp` matches a feature name **and** `asksApp` likes the wording. | A host hook such as `measure(question) -> facts`, or a `check` reply kind the app runs (with the user's OK) and feeds back into the same turn. | High: guided diagnosis can't happen without it. **TEMP** in the adapter. |
| B2 | "teams calls keep freezing", "websites take forever to load", "game lag in valorant" | `say: "Got it: Teams calls keep freezing."` The problem is kept as a fact. | A problem said as a statement is a request for help, not something to remember. Keep only on "remember …" or a clear fact about the person. | High: 12 of 20 real questions hit this. **TEMP** in the adapter. |
| B3 | After B2: "what did i tell you" and `bot.mind()` | "Nothing yet…", and `mind().facts` is `[]`, yet "what do you know about teams calls" answers "You told me Teams calls keep freezing." The reply has no `undo`. | Everything kept shows in `mind()`, can be undone with `undo(reply)` and forgotten with `change()`. | High (privacy): kept and invisible, and it can't be taken back. |
| B4 | "no internet but wifi says connected" | "Got it: Internet but wifi says connected." The "no" is dropped, so it keeps the opposite meaning. | Never drop a negation. Combined with B2, the kept fact is false. | High |
| B5 | "run a speed test", "talk like a pirate", "switch to roast mood" | Never becomes `act`: `DOING_VERBS` (find.ts) holds PDF verbs only (merge, compress, rotate…). The host's `understand`/`propose` steps are ignored. | The verbs come from the host, or any host step with a doing word (run, test, check, switch, talk, set) is `act`. | Medium: no app but PDFBrick can plan. |
| B6 | "hi", "what did i tell you", other greetings and empty states | "Hi. What can I find for you?", "…the words to use when a file is done." | Host-neutral wording, or `host.about` / `host.help`. | Medium |
| B7 | Host boundary | Core still carries other apps: `pdfbrick` in chat.ts regexes (`toolsFor`, `aboutMe` "ask pdfbrick"), `scenebrickDocs` in node.ts, PDF verbs (B5). | CLAUDE.md: app code only through `Host`. | Medium |
| B8 | "what's using all my memory" with no `host.environment` | "I can't see other programs from inside this app. On Linux, run: ps aux …" on a Windows host. | Use the OS it runs on, or say it can't see programs without Linux advice. With `environment` given it answers well. | Low |
| B9 | "mi internet esta lento" (Spanish, Latin letters) | "Got it: Mi internet esta lento." (B2) | An app must be able to say "English only" (option `languages: ['en']`), and MindBot says it plainly. The adapter catches only non-Latin scripts. | Medium |
| B10 | "my wifi keeps dropping", "my disk is full" | "Okay. If you want me to keep that, say "remember …"." with `addFolders: true` | Help with the problem; never offer folders for it. | Medium |
| B11 | "is it my router or my isp", "why is my download speed way lower than what i pay for" | `none`, or (Node with `sqliteStorage`) "I can't read what I keep right now…" (`readFailed()` true with an empty, new store). | Answer from know-how (router vs ISP: wired test, gateway ping). A new, empty store isn't a read failure. | Medium; the read-failure part: check it in WebView2 |

## The 20 questions, MindBot alone (no TEMP)

Scored on the real reply, in headless Chromium:
- **Right: 6.** Slow internet, buffering (general but right), slow PC, slow after update, what's using memory (with the host's figures), fan loud and hot.
- **Wrong: 12.** Kept as a fact or misread (B2, B4, B10).
- **Couldn't: 2.** B11.

With the TEMP route (AdeeboMeter's existing `Ask.Understand`), 18 of 20 are recognised. Only "my disk is full" and
"packet loss in games" fall below its bar (checked under Mono). Whether those answers are right depends on the live
numbers, so they are scored by the Windows bench.
