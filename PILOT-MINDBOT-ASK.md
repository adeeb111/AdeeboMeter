# Ask pilot: handover (12 Dec 2026, after the Windows sessions)

Branch `integration/mindbot-ask` from dev-1.1.8 (9e401d1b). A pilot: not for a release, not merged.
The window is called **Ask** (tray item "Ask (pilot)"). Code names (`AskWindow`, `ask/`, `adeeboask.js`) are unchanged.

## What's built

```
 AdeeboMeter.exe (C#)                       Ask window (WebView2, only while open)
 ┌─────────────────────────┐  messages only ┌────────────────────────────────────────────┐
 │ AskWindow  bridge       │◀──────────────▶│ ask/index.html  face · Chat|Memory|Academy │
 │  registry (pages,       │ call/reply JSON│ ask/app.js (built, don't edit):            │
 │   checks, Mcp.Tools,    │                │   tools/ask/main.ts   host, Run cards,     │
 │   personas, moods)      │                │                       bench, app colours   │
 │  run -> Mcp.RunForAsk   │ lv 2/3: card + │   MindBot site/chat-view, mind-view,       │
 │  diagnose (measure hook)│ one-time code  │   mind-map (unchanged)                     │
 │  environment, line      │                │   ask/adeeboask.js    askBot: the host     │
 └─────────────────────────┘                │ ask/mindbot/  engine, build:lib            │
                                            └────────────────────────────────────────────┘
   MindBot pinned at branch claude/ask-network 061a951 (main 1bd8187 plus the network fixes; ask/MINDBOT-PIN.txt). WebView2Host: no SDK DLL; every request
   outside ask/ is refused. One browser process (WebView2Host.LeanArgs); it closes after 3 min in the background.
```

- The screens are MindBot's own, so Memory shows and undoes what MindBot really keeps, and Academy studies only when
  "Study a little now" is pressed (autoStudy stays off). The Files button is left out: Ask reads no files.
- "System" theme = AdeeboMeter's colours; MindBot's Paper, Midnight and Porcelain are still in the picker.
- Start over asks in place (MindBot's `askedTwice`); a level 2/3 call shows a Run / Not now card in the chat.
- A problem ("my wifi keeps dropping") goes through MindBot's `measure` hook to AdeeboMeter's own reader
  (`Ask.Understand`, knowledge/ask.txt) and its live numbers; the check to run comes back as the offer. No TEMP code is left.
- Resting: 3 minutes with another window active (or minimized) and the browser closes (0 MB); coming back wakes it in
  under half a second and the chat is all there. Never while a call is being answered or a Run card waits.
- To rebuild the page or move the pin: clean MindBot checkout at the commit you want, `npm install` there, then
  `node tools/ask/build.mjs C:\Users\ahasa\MindBot`. It writes ask/mindbot, ask/app.js, ask/mindbot.css and the pin.
  `node tools/ask/build.mjs --check` checks ask/mindbot against the pin (Git Bash's sha256sum can't: it writes
  " *./path"). .gitattributes keeps those built files byte for byte, so the check holds on every checkout.
- `AdeeboMeter.exe --askbench` (about 100 s): RAM, latency for 29 questions, What's wrong? once per kind, then each tab
  opened and pictured (`AdeeboMeter-askbench-chat.png`, `-mind.png`, `-academy.png`), quiet after answering, rest and
  wake (`-woke.png`), close, Network Lab, heartbeat. Browser memory is split by process type. `AM_ASK_ARGS` overrides
  the browser arguments, for comparing.

## Windows results (this PC, 12 Dec 2026)

| Browser processes (private) | First bench | Now (lean arguments) |
|---|---|---|
| Ask open, idle | 6, 133-135 MB | 2, 50-57 MB |
| Peak (answering, tabs) | 196-225 MB | 85-94 MB |
| Quiet 8 s after answering | - | 77-85 MB (working set 70-78) |
| Resting (3 min in the background) | - | 0 |
| Closed | 0 within 2 s | 0 within 2 s |

AdeeboMeter.exe itself: widget 37 MB, Ask open 41-48 MB, closed +30 s 45 MB. Network Lab (Edge) for comparison: 8
processes, 202-330 MB.
- Lean arguments: one browser process (`--single-process`, GPU, network and storage inside it), software drawing, V8
  `--lite-mode --optimize-for-size`, and the runtime's low-memory target. The page's own JS heap is 10-12 MB; the rest is
  Chromium (layout, fonts, allocator) and doesn't go lower with flags (`--jitless`, a capped heap, purging: tried, no
  change). Single-process is a mode Chromium doesn't support officially: a crash takes the whole Ask browser (Ask shows
  why; AdeeboMeter itself is unaffected).

- Ready in 1.3 s. Answers 10-100 ms (the first about 1 s). 0 requests refused (none were made).
- Window thread (heartbeat every 50 ms, per phase in the report): **no wait over 100 ms** anywhere - longest 75 ms
  while opening. Only the first open after an install or update waits about 0.6 s once (see the checks list below).
- The +7.9 MB after closing is mostly the hidden Toolbox view the checks list makes; AppCtx lets it go after 3 quiet
  minutes (the bench stops at 30 s). With the list on disk it isn't made at all.

## Fixed in the Windows session
- WebView2: `add_ProcessFailed` was registered on slot 24 (remove_PermissionRequested) and Dispose then called slot 25
  with a token where a handler goes: closing could crash. Now 25.
- Opening froze the window 320-600 ms: the checks list (`Mcp.CheckList`) makes the hidden Toolbox `FullView` on the
  window thread (about 360 ms) and reads it (about 75 ms). Now the page asks for it after it is ready, and the list is
  kept in `ask-checks.json` (DataDir) under this exe's version and time stamp - cache first; a new build reads it once.
- The bench caused its own lag: its RAM readings (a WMI query, 100-200 ms) ran on the window thread. Now off it, so the
  heartbeat shows only what Ask costs.
- "What's wrong?" in about 100 ms is right, not a skip: it uses the monitor's pings when they are under 20 s old and
  measures again only when they are older or failing (5 s when the CPU was saturated). The cards now say "up to 30 s".
- TEMP answers said "(usually usual 4)"; the window and tray item are now called Ask.
- MindBot 3e65c9a: B12 (build:lib on Windows) and B13 (a real company and a work address in examples and tests).

- MindBot B1-B17 all fixed in MindBot (MINDBOT-BUGS.md); Ask uses the new hooks. The Memory tab showed the Windows 8
  compatibility version (6.2.9200); it shows the real one now. "my disk is full" answers with the drive's free space.

## Open
1. Done: MindBot main (1bd8187) has all the fixes, with a second session's pilot fixes; Ask is pinned to it. Bench on it
   from an empty data folder: 28 of 29 answered (the 29th is gibberish, correctly not understood), peak 80 MB, resting 0.
2. The first open of a new build still makes the hidden Toolbox view once (about 0.4-0.9 s on the app's thread, after
   the Ask window is already up; the page itself keeps working). Every later open reads ask-checks.json (4 ms).
   Removing it needs the Toolbox catalog without a view - a refactor shared with the phone and the assistants.
3. Done: with the CPU at 71% from other work, the longest window-thread wait was 120 ms (1 over 100 ms, none over 250).
4. PDFBrick's trial is still on MindBot 8ec10b4; the host additions are optional, so moving it changes nothing there
   unless it sets them (docs/SDK.md lists PDFBrick's own words).
5. Done: `ask\` ships inside the exe (build_exe.cmd -> tools/ask/pack.ps1 -> AdeeboMeter.ask.zip, 1.2 MB; the exe is now
   9.6 MB). An exe with no ask folder beside it unpacks it once per build to DataDir\ask-page\<stamp> (about 1 s, off the
   window thread); a repo build uses ask\ directly. Tested: the exe alone in an empty folder runs the whole bench.
   Still before a merge: the about/help strings are pilot text; the tray item is English only.
6. Network and PC questions (12 Dec): bugs B18-B22 fixed on MindBot branch `claude/ask-network` (061a951), which Ask is
   pinned to; it needs merging into MindBot main, then a re-pin there. Here: "yes" / "run it" after an offer brings up
   its Run card, and "what is my ip / router / dns / link speed / signal" is read live (bridge `netfacts`).

