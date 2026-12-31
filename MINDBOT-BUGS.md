# MindBot bugs found by the Ask pilot

Ask is pinned to MindBot main **567380a** (30 Dec 2026), the small package without the reading model: B27-B46 and the slowness
list at the end were found on it. Before: **9614ea6** (21 Dec 2026), with B1-B26. MindBot's history was rewritten since, so the older
commit names below no longer exist there.
MindBot commit for B1-B11: **8ec10b4**. The pin moved to **3e65c9a** (branch `claude/neutral-examples`, 8ec10b4 plus
B12 and B13 below, no change to how it answers); B1-B11 are unchanged there (Windows bench, 12 Dec 2026).
See `ask/MINDBOT-PIN.txt`.
Found by running the pilot adapter (`ask/adeeboask.js`) with AdeeboMeter's registry in headless Chromium (the same
engine as WebView2) and in Node. Repro unless said otherwise:

```js
import * as mb from './ask/mindbot/index.js';
const bot = mb.createMindBot({ host: {}, space: 'repro', autoStudy: false });
const r = await bot.respond(Q, { docs: async () => [], attached: [], model: false });
```

Fixed in MindBot since: all of them, on MindBot branch `claude/ask-fixes` (each with its own tests; Ask is pinned to it):
- **B1, B5** in 601a32a: `Host.measure` (a problem or a what's-wrong question asks the app for its numbers; Ask now
  answers these through it, so the adapter's TEMP routes are gone) and the host's doing words / steps become a plan.
- **B2-B4, B10** in 2422be3: a problem said as a statement is never kept; told lessons show in Memory and "what did i
  tell you" and can be undone; a "no" is never dropped; no "keep that" offer with folders.
- **B6-B9** in 6a1847c: neutral greetings and empty states, `Host.name` (no app names in the core; SceneBrick's docs moved
  to its example host), memory advice by the real OS (none for an OS it doesn't know), `Host.languages` / `languages`.
- **B11, B14, B15** in 0c4bc01: router-or-provider and below-the-plan know-how; a missing store is "nothing kept", not a
  read failure; vector marks and reactions; `askedTwice` (ask in place) instead of `confirm()` - Ask uses it too.
- **B16, B17** (found on the Windows bench after the merges) in e831348, 9aabaaa, fcc7eec: see the table.
- **B18 to B22** (network and PC questions, 12 Dec) on branch `claude/ask-network`: see the table.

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
| B12 | `npm run build:lib` on Windows | esbuild: Could not resolve `\C:\…\src\index.ts`: `new URL('..', import.meta.url).pathname` is `/C:/…` on Windows. tests/package.test.ts fails the same way. | `fileURLToPath`. | **Fixed in 3e65c9a** |
| B13 | Repo text | An example sentence in src/frames.ts, src/lessons.ts and tests named a real company, and a test held a real work e-mail address; frames.d.ts carried it into `ask/mindbot`, and AdeeboMeter's ci_checks rule 8 failed. | Made-up names only. | **Fixed in 3e65c9a** (Corvane, someone@example.com) |
| B14 | MindBot's chat screen (site/chat-view.ts, reactions.ts) | Marks and reactions are emoji (👀, ✓, 👍…). | AdeeboMeter's rule: icons are 2D vector, never emoji. A host needs to give its own marks, or the screen uses vector ones. | Low (look) |
| B15 | MindBot's chat screen | Start over uses `confirm()`. WebView2 hosts with script dialogs off (Ask) get `false`, so it never forgets. | Ask in place, as Memory's Forget does. | Low: Ask wires its own Start over |
| B16 | "run a speed test", "switch to roast mood" (plan replies) | MindBot's chat screen showed "(a plan reply, which this page doesn't show yet)". | Show the app's steps; the app's buttons run them. Fixed in fcc7eec. | Medium |
| B17 | "zoom call quality is bad on wifi", "internet stops working when i connect to vpn", "people say my voice is choppy on teams", "i get high ping in fortnite at night" | Kept as "Got it: ..." or offered to keep: the problem readers missed bad quality, "stops working when I...", a complaint passed on, and high ping. | Measured, never kept. Fixed in e831348 and 9aabaaa. | Medium |
| B18 | "ip conflict detected", "my internt is slw", "ethernet says unidentified network" | Kept as facts: MindBot didn't know the words or the typo, and the app was asked only for problems MindBot recognised. | A statement nothing else took goes to the app's measure hook last, before anything is kept (lessons and orders never do). | Medium |
| B19 | "is 100 mbps enough for gaming", "should i use ethernet or wifi" | A question without "?" was offered to be kept. | Questions (should, shall, is ...) are never kept. | Medium |
| B20 | Anything MindBot didn't know | "I only know ... the files you add": AdeeboMeter takes no files. | With `actsOnFiles: false`: "I don't know that yet." | Low |
| B21 | 2.4 vs 5 GHz, enough speed, Ethernet or Wi-Fi, change DNS, restart vs reset the router, NAT type, router address; can't join Wi-Fi, VPN drops, IP conflict, unidentified network, printer unreachable, Teams freezing, no Wi-Fi, DNS not resolving, "speedtest shows 50 but i pay for 500" | No answer, or the measured lines with no advice. | net-know entries for each. | Medium |
| B22 | "my laptop gets hot when gaming" | Kept as a fact about the laptop: a trailing "when gaming" read as a rule. | A "when" ending something said of mine is when it happens; a problem is never kept as a fact. | Medium |
| B23 | 100 turns in one visit (Ask pilot on main 31472da) | The chat screen adds every turn to the page and never takes old ones off; only a reload draws one page (40). Browser memory 81 -> 106 MB over 100 turns while the JS heap stayed 9.5 MB; 62 MB after a reload of the same chat. | Keep about two pages on screen while at the bottom; older ones come back on scroll. Filed: adeeb111/MindBot#2 | Medium |
| B24 | "run a speed test", "talk like a pirate" (one-step plans) | "Speed test: here is what I'd do. 1. Speed test": the head and the only step say the same thing. | Skip the list, or a plain head, when the one step is the plan's name (text and html alike). Filed: adeeb111/MindBot#3 | Low |
| B25 | "why is my download speed way lower than what i pay for", "is it my router or my isp", "why is my laptop so slow after the update" (main 9614ea6, 21 Dec bench) | General advice from know-how, no measure call, though each is close to the host's `slow` or `pc` problem. (First filed with "my disk is full" too: that was this repo's doing - the same sentences under `pc` and `disk` in knowledge/ask.txt; with them only under `disk` it is measured.) | A rewording close to one of the host's problems asks the host to measure. Filed: adeeb111/MindBot#8 | Low |
| B26 | An offered check's "Approve" in the chat view (main 9614ea6) | With no `onOffer` / `onApprovePlan` given, nothing runs and the button says "Completed". (Ask now passes both, so it no longer shows there.) | No runner: no Approve box, or a disabled one; never "Completed" for something not run. Filed: adeeb111/MindBot#9 | Medium |

Adapter fixes in this repo (not MindBot): "yes", "run it", "ok do that" after an offer bring up its Run card; "what is my ip", "my router's ip", "which dns", "wifi link speed / signal / name" are read live from the sampler (bridge call `netfacts`; the public address is never looked up from the chat).
| — | Windows test run (`npx vitest run`): 982 pass, the same 7 tests in 8 files fail at 3e65c9a and at 8ec10b4 | cpu-budget, examiner-seal, folder-index, general-plain-node, node-reread-changed, restraint, restraint-review, v2-runtime: symlinks (EPERM without admin or Developer Mode), SIGKILL (Windows has none), a CPU budget timed on another machine. | Skip or adapt those on Windows. | Low: environment, not MindBot |

## The 20 questions, MindBot alone (no TEMP)

Scored on the real reply, in headless Chromium:
- **Right: 6.** Slow internet, buffering (general but right), slow PC, slow after update, what's using memory (with the host's figures), fan loud and hot.
- **Wrong: 12.** Kept as a fact or misread (B2, B4, B10).
- **Couldn't: 2.** B11.

With the TEMP route (AdeeboMeter's existing `Ask.Understand`), 18 of 20 are recognised. Only "my disk is full" and
"packet loss in games" fall below its bar (checked under Mono). Whether those answers are right depends on the live
numbers, so they are scored by the Windows bench.

## 30 Dec 2026: MindBot 567380a in Ask

72 questions in the real Ask window (old and new MindBot), plus 269 in Node with MindBot alone. **New** = the old version did not
do it. "Alone" = AdeeboMeter answers first in Ask, so people there normally don't see it. No crash, no stuck question, no blocked request.

### In MindBot (fix there, then move the pin)

| # | Question | What it does | What it should do | Severity |
|---|---|---|---|---|
| B27 | "i am so stressed about money", "my back hurts", "i hate my boss", "good ping for gaming" | **New.** Kept in Memory without being asked, with no undo. | Keep only what the person asks to keep, or say it was kept, with Undo. | High (privacy) |
| B28 | "my internt is slw", "pc is freezin", "battery drains fast" | **New.** The problem is also kept as a fact. | A problem is never kept. | High |
| B29 | "my name is Sam" | **New.** Kept twice: "Calls you Sam" and "my name is Sam". | Once. | Low |
| B30 | "interent not working", "router not working", "printer not working", "netflix not loading" (alone) | **New.** "OK, changed: ... not working." Nothing was changed. | Take it as a problem. | High in other apps |
| B31 | "what is throttling", "what is a driver" (alone) | **New.** Suffocating someone; a person who drives a car. | The PC meaning. | Medium |
| B32 | "what is fiber" | Yarn (old too). **New:** its name and source line are gone. | Fibre internet, with the source. | Medium |
| B33 | "what did i tell you" (alone) | **New.** Leaves out "Mia lives in Toronto" after keeping it. | List all that is kept. | Medium |
| B34 | "who is my wife", "who is my isp", the speed of light, the telephone (alone) | **New.** Clumsy: "You haven't told me your wife yet", "Your isp is Bell", "A speed of light is about...", "...Bell and who got the patent." | Plain sentences. | Low |
| B35 | "laptop wont wake up" (alone; in Ask too before its checks list has loaded) | Medical advice: call 911. Old too. | A PC problem. | High |
| B36 | "download is 5 mbps" | "Got it: Download is 5 mbps.", and kept. Old too. | A speed problem. | Medium |
| B37 | "hi my wifi isnt workng" (alone) | A quote from Epictetus. Old too. | A problem. | Medium |
| B38 | "wifi down", "no sound", "vpn slow", "why do i lag", updating drivers, wpa3, mesh, dsl, upnp, 5g (alone) | No answer. Old too. | A short answer. | Medium |
| B39 | "convert 5 miles to km"; "bye"; "yes" with nothing waiting (alone) | "8.04672" with no unit; "Night. See you tomorrow."; "Sure. What next?" Old too. | "5 miles is 8.05 km"; "Bye."; ask what the yes is for. | Low |

### In AdeeboMeter's own answers (fix here: `src/Ask/AskDo.cs`, `src/Ask/AskWindow.cs`, `ask/adeeboask.js`)

All of these were there with the old MindBot too.

| # | Question | What it does | What it should do | Severity |
|---|---|---|---|---|
| B40 **Fixed 30 Dec**: left to MindBot | "my name is Sam", "i feel sad", "who is my isp" | Router, DNS and processor numbers. | Leave these to MindBot, which answers them. | High |
| B41 **Fixed 30 Dec**: left to MindBot, which lists what it was told | "what did i tell you" | Explains how to make a Flow. | What Memory holds. | High |
| B42 **Fixed 30 Dec**: left to MindBot; "explain more" stays on the last answer | "what is the capital of canada"; "explain more" | Opens World outages; opens Lessons. | Ottawa; more about the last answer. | Medium |
| B43 **Fixed 30 Dec**: the app says it itself | "what does the network lab do"; "what is wifi 6"; "good ping for gaming" | A list of used networks; today's drops; the processor's state. | Say what it is; give the number. | Medium |
| B44 **Fixed 30 Dec**: steps for Wi-Fi and for the line | "how do i fix my wifi", "how can i make my wifi faster" | "I can't speed things up by myself ... ask what is using my cpu". | Wi-Fi steps. | Medium |
| B45 **Fixed 30 Dec**: says the list is still loading | "printer not working" before the checks list has loaded | Internet numbers and an offer to watch for dropouts. | The printer answer, as when the list is loaded. | Low |
| B46 **Fixed 30 Dec**: the meaning at once; "is my cpu throttling" reads only the processor | "what is throttling" | 4.6 to 23.7 s: it reads all the hardware first. | The meaning at once, the reading after. | Medium |

### Slowness

The PC was busy with other work, so single times jump around: compare the columns, not the milliseconds.

| Real Ask window | Old MindBot | New, as first built | New, after the page fix |
|---|---|---|---|
| Page file | 2.8 MB | 6.2 MB | 0.11 MB |
| Page ready, reopened | 0.16-0.57 s | 0.54-1.42 s | 0.24-0.34 s |
| Typical answer (72 questions, one run each) | 49 ms | 89 ms | 53 ms |
| Slowest 1 in 10 | 344 ms | 589 ms | 186 ms |
| First question of a visit | 1.8-4.3 s | 2.3-10.7 s | 2.3-3.5 s |
| Browser memory, just opened | 68-72 MB | 79-86 MB | 69-73 MB |
| Browser memory, after 76 questions | 120 MB | 148 MB | 140 MB |

- **S1, fixed here.** The page held a second full copy of MindBot (its Do mode for apps with a shell, which Ask doesn't have).
  `tools/ask/build.mjs` leaves it out and stops the build if it comes back.
- **S2, open, MindBot.** The first question takes seconds, while its word lists load; right after an install even "hi" took 7 s. One step held the page 2.5 s in Node.
- **S3, open, MindBot.** Alone in Node a typical answer takes 110-150 ms, before 41-74 ms, and it uses 50-75 MB more memory.
- **S4, open, MindBot.** Memory still grows with the chat (B23): about 67 MB over 76 questions.
- **S5, open, MindBot or the adapter.** One problem question asks AdeeboMeter for its numbers 2 to 4 times. Old too.

### Fixed on the way

- The chosen voice's name wrapped into five lines beside the logo. Ask no longer shows it.
