# Ask pilot: handover (13 Dec 2026, MindBot main 31472da)

Branch `integration/mindbot-ask` from dev-1.1.8 (9e401d1b). A pilot: not for a release, not merged.
The window is called **Ask** (tray item "Ask (pilot)"). Code names (`AskWindow`, `ask/`, `adeeboask.js`) are unchanged.

## What's built

```
 AdeeboMeter.exe (C#)                       Ask window (WebView2, only while open)
 ┌─────────────────────────┐  messages only ┌────────────────────────────────────────────┐
 │ AskWindow  bridge       │◀──────────────▶│ ask/index.html  face · Chat|Memory         │
 │  registry (pages,       │ call/reply JSON│ ask/app.js (built, don't edit):            │
 │   checks, Mcp.Tools,    │                │   tools/ask/main.ts   host, Run cards,     │
 │   personas, moods)      │                │                       bench, app colours   │
 │  run -> Mcp.RunForAsk   │ lv 2/3: strip  │   MindBot site/chat-view, mind-view,       │
 │  diagnose (measure hook)│ in the window  │   mind-map (unchanged)                     │
 │  environment, line      │                │   ask/adeeboask.js    askBot: the host     │
 └─────────────────────────┘                │ ask/mindbot/  engine, build:lib            │
                                            └────────────────────────────────────────────┘
   MindBot pinned at main 31472da (ask/MINDBOT-PIN.txt). WebView2Host: no SDK DLL; every request
   outside ask/ is refused. One browser process (WebView2Host.LeanArgs); it closes after 3 min in the background.
```

- The screens are MindBot's own, so Memory shows and undoes what MindBot really keeps. MindBot's Academy
  is left out (Adeeb, 21 Dec 2026; `asAsk` in tools/ask/build.mjs), as is "From your files", and nothing is studied (autoStudy stays off). The Files button is left out: Ask reads no files.
- "System" theme = AdeeboMeter's colours; MindBot's Paper, Midnight and Porcelain are still in the picker.
- Start over asks in place (MindBot's `askedTwice`). A level 2/3 call is asked by AdeeboMeter itself, on a strip at the
  bottom of the window (Run / Not now; Run works after 1 s, Esc or 60 s is Not now). The page can't answer for you.
- A problem ("my wifi keeps dropping") goes through MindBot's `measure` hook to AdeeboMeter's own reader
  (`Ask.Understand`, knowledge/ask.txt) and its live numbers; the check to run comes back as the offer. No TEMP code is left.
- Resting: 3 minutes with another window active (or minimized) and the browser closes (0 MB); coming back wakes it in
  under half a second and the chat is all there. Never while a call is being answered or a Run card waits.
- To rebuild the page or move the pin: clean MindBot checkout at the commit you want, `npm install` there, then
  `node tools/ask/build.mjs C:\Users\ahasa\MindBot`. It writes ask/mindbot, ask/app.js, ask/mindbot.css and the pin.
  `--page` before the path rebuilds only app.js and mindbot.css, from the pinned commit.
  `node tools/ask/build.mjs --check` checks ask/mindbot against the pin (Git Bash's sha256sum can't: it writes
  " *./path"). .gitattributes keeps those built files byte for byte, so the check holds on every checkout.
- `AdeeboMeter.exe --askbench` (about 100 s): RAM, latency for 29 questions, What's wrong? once per kind, then each tab
  opened and pictured (`AdeeboMeter-askbench-chat.png`, `-mind.png`), quiet after answering, rest and
  wake (`-woke.png`), close, Network Lab, heartbeat. Browser memory is split by process type. `AM_ASK_ARGS` overrides
  the browser arguments, for comparing.

## 13 Dec 2026: MindBot main 31472da (three bench runs, this PC)

| | 12 Dec (061a951) | 13 Dec (31472da) | 21 Dec (9614ea6, two runs) |
|---|---|---|---|
| Browser, Ask open and idle | 50-57 MB | 58-68 MB | 62 MB |
| Browser, peak answering 33 questions | 85-94 MB | 82-86 MB | 106-118 MB |
| Browser, after 100 more turns | - | 104-106 MB (B23: the chat never takes old turns off the page) | 127-136 MB (B23 still: +34 MB a 100 turns) |
| Browser, resting / closed | 0 / 0 | 0 / 0 | 0 / 0 (once 2 processes left at +2 s, gone by +10 s) |
| AdeeboMeter.exe: widget / peak / closed +30 s | 37 / 48 / 45 MB | 42 / 62-68 / 51-57 MB | 55-56 / 62 / 59 MB |
| CPU, widget alone (of one core) | - | 3-5% | 3-4% |
| CPU, Ask open and quiet: app / browser | - | 2-4% / 1-5% | 2-3% / 1-3% |
| CPU, minimized before resting: browser | - | 0.2-0.3% | 0.6-0.8% |
| Answers (median of 100 turns) | 10-100 ms | 34-36 ms | 56-58 ms |
| Window thread, longest wait while answering | 75 ms | 206 ms (a check finishing) | 68-92 ms; opening Ask 482-933 ms |

- New in 31472da and used here: `notPrivate` (IP, MAC and host names are shown, it's a network app), `words.own`,
  `onHang` (MindBot holding the page 3 s or more is written to AdeeboMeter's log), `actsOnFiles: false`.
- The page is 797 files (MindBot loads its parts lazily). An exe with no ask folder beside it unpacks them once per
  build: 6-9 s at start, off the window thread. The first open of a new build still makes the checks list (about 1 s on
  the window thread, Open item 2); later opens read it from disk.
- The CPU readings were taken with Windows Defender scanning the fresh build (the PC at 93-100%), so they are high.

Fixed here on 13 Dec:
- The chat was lost after resting: 31472da makes the chat screen follow `keepConversation: false`. The page now keeps
  the chat through a rest (the window reopens it with `#wake`) and starts empty in a new window. Bench: 139 turns kept.
- A busy PC got the "thy provider doth dawdle" voice line. The line now follows the cause the answer found
  (`AskWindow.VoiceKey`, with a self-test check); it is the reply's lead, so a title no longer runs into the next line.
- Header: the AdeeboMeter logo, so MindBot's face sits on it as a badge (below 720 px it floated over the Chat tab).
  Scroll bars follow the page's colours; a dark app theme sets `color-scheme: dark`.
- The approval strip uses the app's pill buttons and plain weights.
- Bench: CPU per phase, 100 more turns, a picture of a measured answer and of the strip; pictures no longer stall the
  window thread.

## 21 Dec 2026: MindBot main 9614ea6, dev-1.1.9 merged in (two bench runs, this PC)

Numbers in the table above. Run 2 started with an empty Ask profile (the old one set aside and put back after).
- Worse than 13 Dec: the browser at its peak (+20-30 MB), B23's growth, the median answer (56-58 ms, was 34-36) and
  opening Ask, which holds the window thread up to 0.5-0.9 s (the first open of a new profile is the slow one). The app
  itself stays at 55-62 MB.
- Fixed here (AdeeboMeter's side): the Memory map drew black circles and unreadable names - MindBot's screens' styles
  moved into its SDK (31449b9) and tools/ask/build.mjs copied site/style.css without them; it now adds them the way
  MindBot's own site build does. An offered check showed two buttons - MindBot's new Approve box and this page's own
  chip - and MindBot's said "Completed" without running anything (no runner given): its Approve now runs the check
  through the window's Run / Not now, the page's chip only in Chat mode. The voice line said "PC's maxed out" over
  CPU 49% and memory 70% (a disk finding made the level amber): the busy line now needs the CPU or memory figure itself.
- The 20 questions: 16 measured, 4 by MindBot alone. Measured ones were right for this PC (all fine; once the compiler
  had the CPU at 100%, the PC answers named VBCSCompiler). By MindBot alone: download below the plan, router or ISP,
  slow after the update and the VPN got sound general advice without the live numbers (B25, low). "my disk is full"
  was answered alone too until the branch's disk sentences were taken out of `pc` (dev has a `disk` problem with them:
  given both, MindBot measured neither); now "C: has 32 GB left · C: used: 92%".
- B24 looks fixed: "run a speed test" says "Here is what I'd do: Speed test." B23 is still open.
- Remember, "what did i tell you", "forget that" (asks yes or no): right, with nothing else kept. Rest and wake: 139
  turns kept, ready in 1.0-1.1 s. Closed: no browser left.
- Not covered by the bench, left for hands: Run working only after 1 s and Esc as Not now on the strip, Ctrl+K opening
  in Ask (self-tested: Ask.Problems / Ask.Given), the Memory tab's undo.
- On/off (21 Dec, Adeeb): Settings > General > Ask (pilot), on by default (`ask=1`; first asked off, then on). Off: no tray item, no window or
  browser, and a problem typed in Ctrl+K gets the quick answer from the live numbers (dev's); turned off while open, Ask
  closes. `--ask` and `--askbench` still open it (asked for by name).

## 21 Dec 2026 (later): Ask knows the app - flows, the new pages, connecting an assistant

- A "why" answer offers the flow that catches it next time, as a second chip under the check: game lag -> Lag spike,
  dropouts -> Why did it drop?, calls -> Call trouble, graphics memory -> Graphics memory full, disk -> Storage guard,
  slow internet -> Weekly ISP report, VPN -> VPN before and after (`AskTopics.NextOffer`, via Diagnose's `next`). Pressed,
  AdeeboMeter's own strip asks (it changes something); Run sets it up ON (`Flows.UseReady`, as "Use it" does) and says when
  it runs and where its runs are (Toolbox › My checks › Outputs, a line in History). Already there: said, never a second.
- App questions ("=? id" sections in knowledge/ask.txt; not problems, so MindBot never gets them as one): make / list / run
  a flow, what flows found; GPU, Hardware, Why is my AI model slow?, My Security, My Apps, AI & Agents; connecting Claude,
  ChatGPT, Codex and other MCP apps - only what AdeeboMeter supports (`AdeeboMeter.exe --mcp`, the setup Settings copies,
  now `Mcp.SetupJson`), the levels, and plainly that ChatGPT can't start a program on the PC. The page asks the bridge
  (`askapp`) before MindBot when a question has an app word; chips: `open:<page>`, `flow_ready:<id>`, `copy_mcp_setup`,
  `flow_run`, `gpu_now`, `hardware_now`, `agents`, `run_check aiwhy`.
- Bench: 8 more questions (flows, GPU, AI model, connect Claude / ChatGPT); the report lists each answer's chips.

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

