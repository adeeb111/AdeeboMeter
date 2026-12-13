# Ask pilot: handover (12 Dec 2026, after the first Windows session)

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
 │  diagnose (TEMP)        │ one-time code  │   mind-map (unchanged)                     │
 │  environment, line      │                │   ask/adeeboask.js    askBot (TEMP routes) │
 └─────────────────────────┘                │ ask/mindbot/  engine, build:lib            │
                                            └────────────────────────────────────────────┘
   MindBot pinned at 3e65c9a (ask/MINDBOT-PIN.txt). WebView2Host: no SDK DLL; every request outside ask/ is refused.
```

- The screens are MindBot's own, so Memory shows and undoes what MindBot really keeps, and Academy studies only when
  "Study a little now" is pressed (autoStudy stays off). The Files button is left out: Ask reads no files.
- "System" theme = AdeeboMeter's colours; MindBot's Paper, Midnight and Porcelain are still in the picker.
- Start over asks in place (the window has no `confirm()`); a level 2/3 call shows a Run / Not now card in the chat.
- To rebuild the page or move the pin: clean MindBot checkout at the commit you want, `npm install` there, then
  `node tools/ask/build.mjs C:\Users\ahasa\MindBot`. It writes ask/mindbot, ask/app.js, ask/mindbot.css and the pin.
  `node tools/ask/build.mjs --check` checks ask/mindbot against the pin (Git Bash's sha256sum can't: it writes
  " *./path"). .gitattributes keeps those built files byte for byte, so the check holds on every checkout.
- `AdeeboMeter.exe --askbench` (about 100 s): RAM, latency for 29 questions, What's wrong? once per kind, then each tab
  opened and pictured (`AdeeboMeter-askbench-chat.png`, `-mind.png`, `-academy.png`), close, Network Lab, heartbeat.

## Windows results (this PC, 12 Dec 2026, CPU otherwise idle)

| | AdeeboMeter.exe private | Browser processes |
|---|---|---|
| Widget only | 37 MB | 0 |
| Ask open, idle | 41 MB | 6, 135 MB |
| Peak (answering, tabs) | 48 MB | 225 MB |
| Closed, +30 s | 45 MB (+7.9) | 0 (all gone within 2 s) |
| Network Lab, for comparison | 45 MB | 8, 202 MB |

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

## Open
1. MindBot's answers: MINDBOT-BUGS.md B1-B11 are all still there (B3 now plain to see: Memory shows nothing after
   "Got it: Teams calls keep freezing"). B14: MindBot's chat marks and reactions are emoji.
2. The first open after an install or update still waits about 0.6 s for the checks list. To remove it: a static
   catalog in FullView.Toolbox that needs no view (it is closures on the view today), or write ask-checks.json at install.
3. Under full CPU load (another program at 100%) the earlier bench saw a 4.7 s wait, but that run still had the bench's
   own WMI lag on the window thread. Not measured again since: run the bench once with the CPU busy.
4. MindBot fix 3e65c9a is on MindBot branch `claude/neutral-examples`, local only: push it, and move PDFBrick's pin too.
5. Before any merge: `ask\` must ship with the exe; the about/help strings are pilot text; the tray item is English only.
