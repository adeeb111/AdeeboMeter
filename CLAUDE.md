# AdeeboMeter - notes for Claude Code

A Windows network and PC monitor (C# WinForms, .NET Framework 4.8, custom GDI+ painting) plus its website (`docs/`,
GitHub Pages) and phone page. Owner: Adeeb Khan. Work on branch **dev-1.1.9** (work list: `PLAN-1.1.9.md`); `main` is the live website and release
source (1.1.8 is released, 6 Dec 2026). Old plans are in git: `git show v1.1.8:PLAN-1.1.8.md`.

## Build and test
**On Windows (Adeeb's PC - the real thing):**
- `build_exe.cmd notest` - builds `AdeeboMeter.exe` with the csc.exe that ships in Windows. Use this while working.
- `build_exe.cmd` - builds and runs the self-test (writes `AdeeboMeter-selftest.txt`, exit code 0 = all pass). Once, at the end.
- `AdeeboMeter.exe --view <page[:sub]>` opens one page directly (for looking at a change); `--view tour` walks every tool.
- Close the running AdeeboMeter first (the build does `taskkill`); don't build while a self-test runs.

**In a Linux container:**
- `timeout 560 bash session-tools/b48.sh /tmp/am48.exe` (Roslyn + Mono reference assemblies).
- `timeout 300 bash session-tools/runmono.sh /tmp/am48.exe` - the checks listed in
  `session-tools/mono-baseline.txt` always fail under Mono; only lines under `new:` are real failures. Mono can't show what Windows paints.

Language: **C# 5** - no `$"..."`, no `?.`, no `out var`, no `=>` properties. **A comment after code is always `/* ... */`,
never `//`** - code later added after a `//` silently becomes comment (it happened five times). `tools/ci_checks.py` fails
the build on any `//` after code - in C# and in the website's JavaScript (`docs/`, the workers, the playground sources;
needs `npm install acorn`); whole-line `//` comments are fine. Run it once before committing.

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
- Publishing = copying only the changed `docs/` files to main, when Adeeb says so. Dev is merged into main only at a release.
- Same design in every language; icons are 2D vector, never emoji; no GitHub mentions except legal/about text.

## How to work
1. Do what he asked, all of it, in one go. When he says build, fix, finish or push, that is the go - don't ask again.
2. Build once and test once, at the end. Then commit and push to dev-1.1.9. GitHub builds and self-tests every push on Windows.
3. A test fails because of your change: fix it and run it again. It failed before your change, or it's timing or memory noise:
   say so in one line and move on.
4. Say what changed, in short plain words, with a small diagram when something new was built. Stop there.

Not unless he asks: bug hunts, reviews of finished work, extra test rounds, handover or test-result files, README or docs
rewrites, builds or zips to share. Ask one question only when a wrong guess would lose data or cost a day; otherwise pick the
sensible option and say which. A brand new page gets one mockup first. If he's wrong, say so once, with the reason.

## Never
- Commit `secrets/hof.key` or `HALL-OF-FAME-SETUP.txt`, print the key, or handle his passwords, tokens or API keys.
- Force-push, rewrite history, change repo settings, or touch `main`, releases or the website unless he says publish.
- In the product: admin rights, tracking, Defender exclusions, watching the keyboard, SendInput replay, his employer or its
  products, pop-up alerts (one exception: the assistants' approval card, off by default).
- An AI assistant acting without the person's yes. Decided 20 December 2026: "Ask before acting: Don't ask" is gone; every acting
  tool asks each time (In the window or Pop-up), and an old saved "Don't ask" reads as In the window.
- Ask running a check without AdeeboMeter's own strip, past the allowance. Security hunt 13 December 2026: the yes is asked by
  AdeeboMeter (`AskWindow.Run`), never by the page. Decided 20 December 2026: a check that only sends test traffic (level 2:
  What's wrong?, pings, DNS, traceroute, speed test, checkups) runs on a press 2 times an hour; from the 3rd run in the hour it
  asks first, with a warning. One count in C#, the shell's (`AppTools.TrafficUsed`): Ask's press runs as its shell line (`AppTools.ShellLineFor`), so Ask, agents and the Terminal share it and the page can't reset it. What changes something (level
  3: flush DNS, quick fixes, pin, settings) asks every time. AI agents are unchanged: the level the door says.
  Decided 21 December 2026: one door for agents, AppDoor (local and remote), and one yes, AppDoor's card. An agent's
  `am note_incident`, `am mark_timeline` and `am snapshot` need no yes: they only add a labelled note or snapshot to
  AdeeboMeter's own history and never change the PC (`changes: app_note`, AppDoor P1 with approval none).
  Decided 21 December 2026: agents' test traffic may go to any public internet address (AppDoor destination `public`); the
  person's own network is refused unless allowed by name: private, loopback, link-local, CGNAT, cloud metadata,
  multicast, broadcast, unspecified, and any name that resolves to one of those (every address checked). investigate
  hands its traffic lines back to appdoor_shell, so they meet the same rule.

## The app stays light
About 0% CPU with the widget alone, memory target 64 MB, hard maximum 99 MB. Repaint only what changed, never the full window.
The corner widget takes no clicks except in move mode, never steals focus and stays faded.

## Map of the code
- `src/Program.cs` - entry, `Cfg` (settings), version. `src/Monitor.cs` - the live sampler.
- `src/Ui/FullView*.cs` - the full window, one partial file per page (`Overview` = Home, `Toolbox`, `Guide` = What's
  wrong?, `Doctor`, `Settings`, `Shell` = Terminal, `NetLab` / `LabPage` = Network Lab...). `FullView.cs` has the nav
  (`Secs`, `tabNames`); `FullView.Nav.cs` the side bar.
- `src/Checks/` - checks and reports (`Investigate*.cs`, `IspReport.cs`). `src/WindowsDeep/` - PC internals (`PcReport.cs`).
- `src/Ui/Theme.cs`, `Kit.cs`, `Draw` helpers - colours, fonts, icons. `src/Lang.cs` - `L.T` translation lookup.
- `src/SelfTest*.cs` - the self-test.
- `src/WindowsDeep/Storage.cs` + `src/Ui/FullView.Storage.cs` - My storage; `src/WindowsDeep/DriveCheck.cs` - the weekly drive check (scheduler, pacing, history) and `src/Ui/FullView.StorageCheck.cs` - what it shows; `src/Ui/FullView.Apps.cs` - My apps (reads the same kept scan). `src/Brain/Ask.cs` + `knowledge/ask.txt` -
  Ctrl+K questions. What's happened is the `changes` page id (History).
- Branch `integration/mindbot-ask` - the AdeeboAsk pilot on MindBot (WebView2 window, `--askbench`, `MINDBOT-BUGS.md`).
  Not merged into dev; MindBot's own code is never edited here.
- Tool result rows: `{lv, name, val, adv, ev[, act]}`; lv -1 = section header. `act`: `tool:id|prefill`, `run:id`,
  `guide:id`, `checkup`, `copy:`, `show:`, or a page id - `FixGo` in `FullView.Overview.cs` routes them.
