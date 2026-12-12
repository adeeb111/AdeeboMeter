# AdeeboAsk pilot: handover (12 Dec 2026)

Branch `integration/mindbot-ask` from dev-1.1.8 (9e401d1b). It is a pilot: not for a release, not merged, not pushed.

## What's built

```
 AdeeboMeter.exe (C#)                         AdeeboAsk window (WebView2, only while open)
 ┌─────────────────────────┐   messages only  ┌──────────────────────────────────────┐
 │ AskWindow  bridge       │◀────────────────▶│ page.js ── adeeboask.js (adapter)    │
 │  registry  (pages,      │  call/reply JSON │              │ host: appMap, askApp, │
 │   checks, Mcp.Tools,    │                  │              │ understand, env       │
 │   personas, moods)      │                  │              ▼                       │
 │  run -> Mcp.RunForAsk   │  lv 2/3: card +  │   ask/mindbot (pinned 8ec10b4)       │
 │  diagnose (TEMP)        │  one-time code   │   space 'adeebometer', autoStudy off │
 │  environment, line      │                  │   model off, no research             │
 └─────────────────────────┘                  └──────────────────────────────────────┘
   WebView2Host: no SDK DLL; it loads the installed runtime. Every request that isn't the page's own folder is refused and counted.
```

- `src/Ask/WebView2.cs`: a minimal WebView2 host. It loads EmbeddedBrowserWebView.dll from the installed runtime and calls COM through the vtables, so no SDK files are shipped.
  - The page is served from `ask\` next to the exe as `https://adeeboask.example/`.
  - No dialogs, DevTools, context menu or host objects.
- `src/Ask/AskWindow.cs`: the window (380x640, bottom-right) and the bridge.
  - Level 1 calls run at once.
  - Level 2 and 3 calls, and persona or mood changes, return a card with a one-time code; only Run in the window runs them.
  - Closing it disposes the view, and the handlers are freed 30 s later.
- `src/Mcp.cs`: adds `RunForAsk`, which skips the assistants' level and pop-up, because Ask asks in its own window.
- `src/Ask/AskBench.cs`: `AdeeboMeter.exe --askbench` measures and writes `AdeeboMeter-askbench.txt`. It covers:
  - RAM with the window closed and open, and the peak while answering;
  - close at 2, 10 and 30 s;
  - Network Lab for comparison;
  - latency per question, plus guided diagnosis with What's wrong? run once per kind;
  - a window-thread heartbeat for lag or hangs;
  - the count of refused requests.
- Entry points: tray menu "AdeeboAsk (pilot)", `--ask`, `--askbench`.
- `ask/questions.txt`: the 20 questions. `tools/ask_registry.py` and `tools/ask_pilot.mjs` run the same adapter in Node.

## Checked here (Linux)
- Roslyn build (C# 5, .NET 4.8 references) passes, and `tools/ci_checks.py` is clean.
- The page and MindBot run in headless Chrome with a fake bridge:
  - ready in about 0.4 s, with no request outside its folder;
  - the JS heap is 10 to 21 MB over the 20 questions, and answers take 1 to 480 ms (the first one loads packs).
- Results are in MINDBOT-BUGS.md.

## Not done: for the PC session
1. **Nothing has run on Windows yet.** The WebView2 COM slots follow WebView2.h's order and are untested on a real runtime. If the window stays blank, check `AdeeboMeter.log` lines starting `ask`.
2. Run the bench (close AdeeboMeter first):
   ```
   cd C:\Users\ahasa\AdeeboMeter
   build_exe.cmd notest
   AdeeboMeter.exe --askbench
   ```
   It takes about 4 to 8 minutes, then quits by itself. The 20-minute stop is built in. Read `AdeeboMeter-askbench.txt`.
   For the first question of each kind it answers Yes to What's wrong? itself, which sends test packets as the app normally does.
3. Judge the bench against the budget: AdeeboMeter.exe target 64 MB, hard maximum 99 MB. Closed should be back near the baseline, and no msedgewebview2 process should be left.
4. Self-test (`build_exe.cmd`) wasn't run with these changes. Mono can't load WebView2 anyway.
5. Before any merge:
   - `ask\` must ship with the exe, or be embedded;
   - the "about"/"help" strings are pilot text;
   - the tray item is English only on purpose.
