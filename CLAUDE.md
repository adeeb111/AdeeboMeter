# AdeeboMeter - notes for Claude Code

A Windows network and PC monitor (C# WinForms, .NET Framework 4.8, custom GDI+ painting) plus its website (`docs/`,
GitHub Pages) and phone page. Owner: Adeeb Khan. Work on branch **dev-2.1** (started 28 Dec 2026 from dev-2.0 and linux: the split below); `main` is the live website and release
source (2.0.0 is released, 26 Dec 2026). The Store package is x64 only and numbered 2.0.2.0, so the next release
must be 2.0.3 or higher (`store/pack.ps1`). Old plans are in git: `git show v1.1.8:PLAN-1.1.8.md`.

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
- **Ready but not for main yet (30 Dec): the Linux and Raspberry Pi page** - `linux.html` in six languages, `linux.css`, `img/linux-window.webp`, the `class="os"` line on the six home pages, its sitemap lines. It goes live the day the Linux beta can be
  downloaded, and its two download cards then get their real files. Publishing anything else from these files before: leave that line out.
- Same design in every language; icons are 2D vector, never emoji; no GitHub mentions except legal/about text.

## How to work
1. Do what he asked, all of it, in one go. When he says build, fix, finish or push, that is the go - don't ask again.
2. Build once and test once, at the end. Then commit and push to dev-2.1. GitHub builds and self-tests every push on Windows.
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

## The app stays light
About 0% CPU with the widget alone, memory target 64 MB, hard maximum 99 MB. Repaint only what changed, never the full window.
The corner widget takes no clicks except in move mode, never steals focus and stays faded.

## Map of the code
- **The split:** `src/Core/` + `src/Brain/Situation.cs` = the judging, one copy for every system (C# 5, no window, no system calls).
  `engine/` = the program without a window: history, answers, door, commands - Linux now, Mac later. `linux/` = only what is Linux's
  own (`Place`, `Sys`, `Service`, `Read/`, installer, tests) and the tools (`Tools/`: one copy for Buddy, the terminal and the window; each runs as a short program of its own). `src/Look/` = the drawing both windows share (theme, fonts, cards, icons, right-to-left).
  `desktop/` = the Linux window: `Gdi.cs` lets `src/Look` run unchanged on Linux, `Pages.cs` / `Tools.cs` = its pages, `words.txt` = its texts in five languages;
  its menu is the Windows app's (`Secs` in `Win.cs`). What the engine watches it only asks for; what belongs to the signed-in user (parts, programs, connections, apps, the security
  checkup, the log) it reads itself in `Here.cs`, shown by `More.cs`. `Term.cs` = the Terminal: the user's own shell (a real one, never an imitation), every tool in it as `am <tool>` (`tools/Am.cs`). `Deep.cs` = the longer looks (folder sizes, one app, dnf/pacman, camera, AI models), `Extra.cs` = guided checks, Replay, the provider's report, Privacy, World, Gaming, Streaming, Trading, AI, games; `Corner.cs` = the corner widget. `Learn.cs` = lessons and Network Lab, from the Windows app's own texts and drawings. `adeebometer-window --selftest`, `--shot FILE` for a picture of a page.
  `desktop/tools/` = the Windows app's own tools as a Linux program: the same `src/` files with `#if LINUX` where Windows was asked (answers in `Nix.cs`).
  A tool is shown on Linux only when it stands in `list.txt`: first run it with `AB_TRACE=1` (says every hidden call to Windows), check its answer is true, then
  add it and write `adeebometer-tools list > desktop/tools/names.txt`. Never part of the Pi's engine. The rest of `src/` = Windows. A judging rule is changed in the core only;
  compare `tools/replay/run.sh` before and after. `tools/ci_checks.py` rule 15 keeps the layers apart.
- The engine's depth (mostly for a Pi): `linux/Read/Vitals.cs` = the readings (`Vital.All`, add only at the end: the history counts on the order)
  and which program uses what; `engine/Habits.cs` = their history, what is usual here, and the questions; `linux/Read/Home.cs` = AI, ad blocker, backups, home devices. `linux/Read/Sensors.cs` + `engine/Senses.cs` = sensors (found by themselves, kept a year): on the pins' I2C only known addresses are asked, and nothing is written before the chip has proven what it is. What a machine doesn't have stays out of the answer.
  MindBuddy asks `status`, `health`, `device`, `outages`, `events_since`: add to those answers, never change or drop a field.
- **My Machines** (off by default, read only, home network only): `src/Core/Machines.cs` = pairing, the protected line, when to send; `src/Core/Report1.cs` = one report's form; `engine/Hub.cs` = the machine that collects (Linux or a Pi, the only thing that ever listens);
  `engine/MyReport.cs` / `src/WindowsDeep/MyMachine.cs` = what a machine says of itself; `src/Core/Together.cs` = comparing the machines (whose trouble was it, disk full in, who stands out); `src/Look/MachinesView.cs` = the three pages (Summary, Compare, Details), one painter for both windows. No request may ever change something on a machine.
- `src/Program.cs` - entry, `Cfg` (settings), version. `src/Monitor.cs` - the live sampler.
- `src/Ui/FullView*.cs` - the full window, one partial file per page (`Overview` = Home, `Toolbox`, `Guide` = What's
  wrong?, `Doctor`, `Settings`, `Shell` = Terminal, `NetLab` / `LabPage` = Network Lab...). `FullView.cs` has the nav
  (`Secs`, `tabNames`); `FullView.Nav.cs` the side bar.
- `src/Checks/` - checks and reports (`Investigate*.cs`, `IspReport.cs`). `src/WindowsDeep/` - PC internals (`PcReport.cs`).
- `src/Look/` (shared) and `src/Ui/Theme.cs`, `Kit.cs` (only Windows) - colours, fonts, icons. `src/Lang.cs` - `L.T` translation lookup.
- `src/SelfTest*.cs` - the self-test.
- `src/WindowsDeep/Storage.cs` + `src/Ui/FullView.Storage.cs` - My storage; `src/WindowsDeep/DriveCheck.cs` - the weekly drive check (scheduler, pacing, history) and `src/Ui/FullView.StorageCheck.cs` - what it shows; `src/Ui/FullView.Apps.cs` - My apps (reads the same kept scan). `src/Brain/Ask.cs` + `knowledge/ask.txt` -
  Ctrl+K questions. What's happened is the `changes` page id (History).
- Branch `integration/mindbot-ask` - the AdeeboAsk pilot on MindBot (WebView2 window, `MINDBOT-BUGS.md`).
  Not merged into dev; MindBot's own code is never edited here.
- Tool result rows: `{lv, name, val, adv, ev[, act]}`; lv -1 = section header. `act`: `tool:id|prefill`, `run:id`,
  `guide:id`, `checkup`, `copy:`, `show:`, or a page id - `FixGo` in `FullView.Overview.cs` routes them.
