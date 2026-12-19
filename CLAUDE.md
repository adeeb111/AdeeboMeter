# AdeeboMeter - notes for Claude Code

A Windows network and PC monitor (C# WinForms, .NET Framework 4.8, custom GDI+ painting) plus its website (`docs/`,
GitHub Pages) and phone page. Owner: Adeeb Khan. Work on branch **dev-1.1.9** (work list: `PLAN-1.1.9.md`); `main` is the live website and release
source (1.1.8 is released, 6 Dec 2026). The old plans and handovers were removed from the repo after 1.1.8; read one with
`git show v1.1.8:PLAN-1.1.8.md`.

## Build and test
**On Windows (Adeeb's PC - the real thing):**
- `build_exe.cmd notest` - builds `AdeeboMeter.exe` with the csc.exe that ships in Windows. No install, no admin.
- `build_exe.cmd` - builds, then runs the self-test (`AdeeboMeter.exe --selftest`, writes `AdeeboMeter-selftest.txt`;
  exit code 0 = all pass). On Windows every check must pass - there is no allowed-failure list here.
- `AdeeboMeter.exe --view <page[:sub]>` opens one page directly (for looking at a change); `--view tour` walks every tool.
- Close the running AdeeboMeter first (the build does `taskkill`); don't build while a self-test runs.

**In a Linux container:**
- `timeout 560 bash session-tools/b48.sh /tmp/am48.exe` (Roslyn + Mono reference assemblies).
- `timeout 300 bash session-tools/runmono.sh /tmp/am48.exe` - the checks listed in
  `session-tools/mono-baseline.txt` always fail under Mono; only lines under `new:` are real failures. Mono can't show what Windows paints.

Language: **C# 5** - no `$"..."`, no `?.`, no `out var`, no `=>` properties. **A comment after code is always `/* ... */`,
never `//`** - code later added after a `//` silently becomes comment (it happened five times). `tools/ci_checks.py` fails
the build on any `//` after code - in C# and in the website's JavaScript (`docs/`, the workers, the playground sources;
needs `npm install acorn`); whole-line `//` comments are fine. Run `python3 tools/ci_checks.py` before committing.

Every new setting goes in `Cfg.Known`; every new tool needs a `knowledge/examples.txt` entry - the self-test checks both.

## Translations (French, Spanish, Arabic, Bengali, Chinese)
- App: `knowledge/lang-{fr,es,ar,bn,zh}.txt`, one `english<TAB>translation` line per text, keyed by the exact English
  string in `L.T("...")`. Change an English text -> replace its line in all five files. Keep each file's line endings.
- `python3 tools/langcheck.py <code>` lists what's missing in `lang-<code>-todo.txt` (delete it; never commit it). It only
  sees `L.T("literal")` - texts passed through arrays or variables need adding by hand.
- Tool output (result rows) stays English in every language - that's by design.
- Website: `docs/locale-messages.js`, keyed by the English `data-i18n` text in the page - change both together, then run
  `python3 tools/site_cache.py`: pages load only their language from `docs/locale/<code>.js` (via `docs/locale-load.js`),
  which it writes from locale-messages.js - never edit those files by hand.

## Website
- **Never run `tools/site.sh` or `tools/learnsite.py`** - they rewrite ~500-670 committed pages and undo Codex's work.
  `tools/site_cache.py` is safe. Edit pages directly; check them with `python3 -m http.server 8765` in `docs/`.
- Sources that generate pages: `tools/shell/*` -> `docs/shell.html`, `tools/lab/lab.src.html` -> `docs/lab.html`.
- Publishing = copying only the changed `docs/` files to main, and only when Adeeb says so. Never merge dev into main
  outside a release.
- Same design in every language; icons are 2D vector, never emoji; no GitHub mentions except legal/about text.

## How Adeeb works (follow these)
- **Design first.** For anything still being worked out: show a mockup or the idea, wait for his go. When explaining
  what was built, include a small diagram.
- **Push back** when something is wrong or there's a better way. Short, plain words - he's a network engineer.
- **One release for everything.** Don't build or share packages/zips unless he asks; test builds go as a zip.
- Don't regenerate README, docs or handovers unless asked. Put timeouts on long work. Don't change repo settings.
- Commit and push to dev-1.1.9 when a piece of work is done and tested. Never rewrite history or force-push.
- The app needs no admin rights anywhere. No Defender exclusions, no keylogger-like scanning, no SendInput replay.
- Corner widget: never takes clicks except in move mode, never steals focus, stays faded. No full-window redraws -
  invalidate only what changed. The app must stay light (the "penny" budget: ~0% CPU with the widget alone; memory target 64 MB, hard maximum 99 MB).
- **Never:** commit `secrets/hof.key` or `HALL-OF-FAME-SETUP.txt`, print the key, handle his passwords, tokens or API keys
  (he types them himself), mention his employer or its products, add tracking, use pop-up alerts in the product (one exception: Settings > AI assistants >
  Ask before acting > Pop-up - the approval card the user opts into; it stays off by default).

## Map of the code
- `src/Program.cs` - entry, `Cfg` (settings), version. `src/Monitor.cs` - the live sampler.
- `src/Ui/FullView*.cs` - the full window, one partial file per page (`Overview` = Home, `Toolbox`, `Guide` = What's
  wrong?, `Doctor`, `Settings`, `Shell` = Terminal, `NetLab` / `LabPage` = Network Lab...). `FullView.cs` has the nav
  (`Secs`, `tabNames`); `FullView.Nav.cs` the side bar.
- `src/Checks/` - checks and reports (`Investigate*.cs`, `IspReport.cs`). `src/WindowsDeep/` - PC internals (`PcReport.cs`).
- `src/Ui/Theme.cs`, `Kit.cs`, `Draw` helpers - colours, fonts, icons. `src/Lang.cs` - `L.T` translation lookup.
- `src/SelfTest.cs` - the self-test (add a check with every new parser or rule).
- `src/WindowsDeep/Storage.cs` + `src/Ui/FullView.Storage.cs` - My storage; `src/WindowsDeep/DriveCheck.cs` - the weekly drive check (scheduler, pacing, history) and `src/Ui/FullView.StorageCheck.cs` - what it shows; `src/Ui/FullView.Apps.cs` - My apps (reads the same kept scan). `src/Brain/Ask.cs` + `knowledge/ask.txt` -
  Ctrl+K questions. What's happened is the `changes` page id (History).
- Branch `integration/mindbot-ask` - the AdeeboAsk pilot on MindBot (WebView2 window, `--askbench`, `MINDBOT-BUGS.md`).
  Not merged into dev; MindBot's own code is never edited here.
- Tool result rows: `{lv, name, val, adv, ev[, act]}`; lv -1 = section header. `act`: `tool:id|prefill`, `run:id`,
  `guide:id`, `checkup`, `copy:`, `show:`, or a page id - `FixGo` in `FullView.Overview.cs` routes them.
